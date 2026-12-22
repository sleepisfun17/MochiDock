using System.Diagnostics;
using MochiDock.Core;
using MochiDock.Helpers;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>One new message as read from the server: envelope and a short preview only.</summary>
public sealed record ImapMessage(uint Uid, string From, string Subject, DateTime Received, string Preview);

/// <summary>
/// The server refused the user name or password. Not retried, because retrying could lock the account, unless the same password
/// already worked in this session: servers also refuse logins for a while when they are busy.
/// </summary>
public sealed class ImapAuthException : Exception
{
    public ImapAuthException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>An open, read-only view of one INBOX. Only <see cref="MarkSeenAsync"/> ever writes, and only when the user allowed it.</summary>
public interface IImapSession : IAsyncDisposable
{
    uint UidValidity => 0;
    Task<uint> GetLatestUidAsync(CancellationToken ct);
    Task<IReadOnlyList<ImapMessage>> FetchAfterAsync(uint baseline, CancellationToken ct);
    /// <summary>Returns when the mailbox changed or <paramref name="max"/> passed, whichever is first.</summary>
    Task WaitForChangeAsync(TimeSpan max, CancellationToken ct);
    Task MarkSeenAsync(uint uid, CancellationToken ct);
}

public interface IImapSessionFactory
{
    Task<IImapSession> ConnectAsync(ImapAccount account, string password, CancellationToken ct);
}

/// <summary>
/// Notifies about new mail in any IMAP mailbox (Gmail, Yahoo, iCloud, ...), signed in with an app password kept in
/// <see cref="MailCredentialStore"/>. Only mail that arrives after MochiDock connected is announced. One cancellable loop per account.
/// </summary>
public sealed class ImapMailService : IMailService
{
    private readonly IImapSessionFactory _factory;
    private readonly MailCredentialStore _credentials;
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _status = new(StringComparer.OrdinalIgnoreCase);
    private List<ImapAccount> _accounts = new();
    private CancellationTokenSource? _cts;
    private readonly List<Task> _loops = new();

    public ImapMailService(IImapSessionFactory factory, MailCredentialStore credentials)
    {
        _factory = factory;
        _credentials = credentials;
    }

    public string ServiceName => "Webmail";
    public bool IsAvailable { get { lock (_gate) return _accounts.Count > 0; } }
    public bool FilterAds { get; set; }
    internal static readonly TimeSpan[] RefusalRetryDelays = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(60)];
    public TimeSpan WaitInterval { get; set; } = TimeSpan.FromMinutes(5);
    public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = (t, ct) => Task.Delay(t, ct);

    public event Action<EmailNotification>? EmailReceived;
    public event Action? StatusChanged;

    /// <summary>Completes when every account loop has ended (after <see cref="Stop"/>, a rejected login or a missing password). For tests.</summary>
    public Task WhenLoopsEnded() { Task[] all; lock (_gate) all = _loops.ToArray(); return Task.WhenAll(all); }

    public string StatusOf(string address)
    {
        lock (_gate) return _status.TryGetValue(address.Trim(), out var s) ? s : "";
    }

    private void SetStatus(string address, string status, CancellationToken ct)
    {
        // A loop from a stopped/restarted generation must not write into the new generation's status map.
        lock (_gate)
        {
            if (ct.IsCancellationRequested) return;
            _status[address] = status;
        }
        StatusChanged?.Invoke();
    }

    /// <summary>Replaces the account list; a running service restarts so removed accounts stop and new ones start.</summary>
    public void Configure(IEnumerable<ImapAccount>? accounts)
    {
        bool running;
        lock (_gate)
        {
            _accounts = (accounts ?? Enumerable.Empty<ImapAccount>())
                .Where(a => a != null && !string.IsNullOrWhiteSpace(a.Address) && !string.IsNullOrWhiteSpace(a.Host))
                .Select(a => new ImapAccount { Address = a.Address.Trim(), Host = a.Host.Trim(), Port = a.Port, MarkAsRead = a.MarkAsRead })
                .ToList();
            running = _cts != null;
        }
        if (running) { Stop(); Start(); }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _status.Clear();
            _loops.Clear();
            foreach (var account in _accounts)
            {
                var token = _cts.Token;
                var a = account;
                _loops.Add(Task.Run(() => RunAsync(a, token)));
            }
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Task[] loops;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
            loops = _loops.ToArray();
        }
        if (cts is null) return;
        try { cts.Cancel(); } catch (Exception ex) { AppLog.Warn("Mail", ex); }
        _ = Task.WhenAll(loops).ContinueWith(_ => { try { cts.Dispose(); } catch { } }, TaskScheduler.Default);
    }

    /// <summary>Test connection for the settings page: "" when the sign-in worked, otherwise a short reason.</summary>
    public async Task<string> TestAsync(ImapAccount account, string password, CancellationToken ct)
    {
        try
        {
            await using var session = await _factory.ConnectAsync(account, password, ct).ConfigureAwait(false);
            await session.GetLatestUidAsync(ct).ConfigureAwait(false);
            return "";
        }
        catch (ImapAuthException) { return "Login rejected. Use an app password, not your normal password."; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { AppLog.Warn("Mail", ex); return "Could not reach the server. Check the server name and your connection."; }
    }

    private async Task RunAsync(ImapAccount account, CancellationToken ct)
    {
        int failures = 0, refusals = 0;
        uint? last = null;
        uint uidValidity = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!_credentials.TryLoad(account.Address, out var password, out bool loadFailed))
                {
                    if (!loadFailed) { SetStatus(account.Address, "No password saved.", ct); return; }
                    // Transient file lock / DPAPI hiccup: retry with the normal backoff instead of giving up.
                    failures++;
                    SetStatus(account.Address, "Cannot read the saved password. Retrying.", ct);
                    await Delay(TimeSpan.FromSeconds(Math.Min(60, 5 * failures)), ct).ConfigureAwait(false);
                    continue;
                }
                if (string.IsNullOrEmpty(password)) { SetStatus(account.Address, "No password saved.", ct); return; }

                await using var session = await _factory.ConnectAsync(account, password, ct).ConfigureAwait(false);
                uint currentValidity = session.UidValidity;
                bool resetBaseline = last is null || (currentValidity != 0 && uidValidity != 0 && currentValidity != uidValidity);
                if (resetBaseline)
                {
                    last = await session.GetLatestUidAsync(ct).ConfigureAwait(false);
                }
                uidValidity = currentValidity;
                SetStatus(account.Address, "Connected", ct);
                failures = refusals = 0;

                bool checkImmediately = !resetBaseline;
                while (!ct.IsCancellationRequested)
                {
                    if (!checkImmediately)
                        await session.WaitForChangeAsync(WaitInterval, ct).ConfigureAwait(false);
                    checkImmediately = false;
                    var fresh = await session.FetchAfterAsync(last!.Value, ct).ConfigureAwait(false);
                    foreach (var message in fresh.OrderBy(m => m.Uid))
                    {
                        if (ct.IsCancellationRequested) return;
                        if (message.Uid <= last.Value) continue;
                        last = message.Uid;
                        Announce(account, message);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (ImapAuthException)
            {
                // "last" is set once a connection worked. A few widely spaced tries, then give up like a wrong password.
                if (last is null || refusals >= RefusalRetryDelays.Length)
                {
                    SetStatus(account.Address, "Login rejected.", ct);
                    return;
                }
                AppLog.Warn("Mail", "A login that worked before was refused; trying again later.");
                SetStatus(account.Address, "Login refused. Trying again later.", ct);
                try { await Delay(RefusalRetryDelays[refusals++], ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                continue;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Mail", ex);
                failures++;
                SetStatus(account.Address, "Cannot reach the server. Retrying.", ct);
            }

            try { await Delay(TimeSpan.FromSeconds(Math.Min(60, 5 * Math.Max(1, failures))), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void Announce(ImapAccount account, ImapMessage message)
    {
        if (FilterAds && MailAdFilter.IsAdvertisement(message.From, message.Subject, message.Preview))
        {
            AppLog.Info("Mail", "Skipped as advertisement.");
            return;
        }
        string subject = string.IsNullOrWhiteSpace(message.Subject) ? "(No Subject)" : message.Subject;
        EmailReceived?.Invoke(new EmailNotification
        {
            MessageId = $"{account.Address}|{message.Uid}",
            Sender = message.From,
            Subject = subject,
            BodyPreview = CleanPreview(message.Preview),
            FolderName = ImapAccountPolicy.PresetFor(account.Host)?.Name ?? account.Address,
            AccountEmail = account.Address,
            ClientSource = ServiceName,
            ReceivedTime = message.Received,
            ExtractedVerificationCode = CodeDetectionHelper.ExtractVerificationCode(subject, message.Preview, message.Received)
        });
    }

    private static string CleanPreview(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "(No content)";
        var clean = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        return clean.Length > 90 ? clean[..90] + "..." : clean;
    }

    private ImapAccount? Find(string address)
    {
        lock (_gate) return _accounts.FirstOrDefault(a => ImapAccountPolicy.SameAccount(a, address));
    }

    public void OpenEmail(EmailNotification email)
    {
        var account = Find(email.AccountEmail);
        string? url = account == null ? null : ImapAccountPolicy.WebmailUrl(account);
        if (url == null) return;
        ShellLauncher.OpenUri(url);
    }

    // Only accounts with "Mark as read on the server" turned on; the others are read only.
    public bool CanMarkAsRead(EmailNotification email) => Find(email.AccountEmail) is { MarkAsRead: true };

    public void MarkAsRead(EmailNotification email)
    {
        var account = Find(email.AccountEmail);
        if (account is not { MarkAsRead: true }) return;
        int split = email.MessageId.LastIndexOf('|');
        if (split < 0 || !uint.TryParse(email.MessageId[(split + 1)..], out uint uid)) return;
        string? password = _credentials.Load(account.Address);
        if (string.IsNullOrEmpty(password)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await using var session = await _factory.ConnectAsync(account, password, cts.Token).ConfigureAwait(false);
                await session.MarkSeenAsync(uid, cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) { AppLog.Warn("Mail", ex); }
        });
    }
}
