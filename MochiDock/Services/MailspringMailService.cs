using System.Diagnostics;
using System.IO;
using System.Text.Json;
using MochiDock.Models;
using Microsoft.Data.Sqlite;

namespace MochiDock.Services;

public class MailspringMailService : IMailService
{
    public string ServiceName => "Mailspring";
    public bool IsAvailable => File.Exists(_dbPath);

    public event Action<EmailNotification>? EmailReceived;

    private readonly string _dbPath;
    private readonly string _configPath;
    private readonly Dictionary<string, string> _accountMap = new(); // accountId -> emailAddress
    private readonly HashSet<string> _seenIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _seenOrder = new();
    private const int MaxSeenIds = 512;
    private readonly object _lifecycleGate = new();
    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    // Newest mail already seen, per account: an account that syncs late is not measured against another's newer mail.
    private readonly Dictionary<string, (long Date, string Id)> _lastSeen = new(StringComparer.Ordinal);
    private long _baselineDate; // for an account with no mail at startup, or added later
    private bool _initialized;
    private (DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) _lastDbSig;
    private (DateTime WriteUtc, long Length) _configSig;
    private List<string> _accountIds = new();

    public MailspringMailService()
        : this(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mailspring", "edgehill.db"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mailspring", "config.json"))
    {
    }

    public MailspringMailService(string dbPath, string configPath)
    {
        _dbPath = dbPath;
        _configPath = configPath;
    }

    public void Start()
    {
        if (!IsAvailable) return;
        lock (_lifecycleGate)
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _pollTask = Task.Run(() => PollLoopAsync(token), token);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_lifecycleGate)
        {
            cts = _cts;
            _cts = null;
            _pollTask = null;
        }
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        try
        {
            LoadAccountsFromConfig();
            InitLastMaxDate();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                PollOnce();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("Mailspring", ex); }
    }

    /// <summary>Runs one poll cycle synchronously (also usable by tests against a temporary SQLite database).</summary>
    public void PollOnce()
    {
        if (!_initialized)
        {
            LoadAccountsFromConfig();
            InitLastMaxDate();
            return;
        }
        var sig = GetDbSignature(_dbPath);
        bool accountsChanged = GetConfigSignature() != _configSig;
        if (sig.DbTime == DateTime.MinValue || (sig == _lastDbSig && !accountsChanged)) return;
        if (accountsChanged) LoadAccountsFromConfig();
        CheckNewEmails(sig);
    }

    private static (DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) GetDbSignature(string path)
    {
        var db = new FileInfo(path);
        if (!db.Exists) return (DateTime.MinValue, 0, DateTime.MinValue, 0);
        var wal = new FileInfo(path + "-wal");
        return (db.LastWriteTimeUtc, db.Length, wal.Exists ? wal.LastWriteTimeUtc : DateTime.MinValue, wal.Exists ? wal.Length : 0);
    }

    private (DateTime WriteUtc, long Length) GetConfigSignature()
    {
        var config = new FileInfo(_configPath);
        return config.Exists ? (config.LastWriteTimeUtc, config.Length) : (DateTime.MinValue, 0);
    }

    private void LoadAccountsFromConfig()
    {
        var sig = GetConfigSignature();
        var accounts = new Dictionary<string, string>();
        try
        {
            if (sig.WriteUtc != DateTime.MinValue)
            {
                using var stream = File.OpenRead(_configPath);
                using var doc = JsonDocument.Parse(stream);
                var root = doc.RootElement;

                if (root.TryGetProperty("*", out var starProp) && starProp.TryGetProperty("accounts", out var accsProp))
                {
                    foreach (var acc in accsProp.EnumerateArray())
                    {
                        string id = acc.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                        string email = acc.TryGetProperty("emailAddress", out var emailProp) ? emailProp.GetString() ?? "" : "";
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(email))
                        {
                            accounts[id] = email;
                        }
                    }
                }
            }
        }
        // A half-written config keeps the accounts already known and is read again on the next poll.
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); return; }

        _accountMap.Clear();
        foreach (var (id, email) in accounts) _accountMap[id] = email;
        _configSig = sig;
    }

    private void InitLastMaxDate()
    {
        _lastSeen.Clear();
        _baselineDate = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
        try
        {
            var sig = GetDbSignature(_dbPath);
            using var con = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly;Pooling=False;");
            con.Open();
            EnsureAccountIds(con);

            foreach (var acc in _accountIds)
            {
                using var cmd = con.CreateCommand();
                // Read mail counts too: it shows how far this account had synced.
                cmd.CommandText = "SELECT date, id FROM Message WHERE accountId = @acc AND draft = 0 ORDER BY date DESC, id DESC LIMIT 1;";
                cmd.Parameters.AddWithValue("@acc", acc);
                using var reader = cmd.ExecuteReader();
                if (!reader.Read()) continue;
                string id = reader.IsDBNull(1) ? "" : reader.GetString(1);
                _lastSeen[acc] = (reader.GetInt64(0), id);
                RememberSeenId(id);
            }

            _lastDbSig = sig;
            _initialized = true;
        }
        catch { } // Left uninitialized, so the next poll tries again.
    }

    private (long Date, string Id) LastSeen(string accountId) =>
        _lastSeen.TryGetValue(accountId, out var seen) ? seen : (_baselineDate, "");

    private void EnsureAccountIds(SqliteConnection con)
    {
        if (_accountMap.Count > 0)
        {
            _accountIds = _accountMap.Keys.ToList();
            return;
        }

        // Without a config, ask the database each time so a new account is seen. Steps through the accountId index.
        var found = new List<string>();
        using var cmd = con.CreateCommand();
        cmd.CommandText = @"
            WITH RECURSIVE a(id) AS (
                SELECT min(accountId) FROM Message
                UNION ALL
                SELECT (SELECT min(accountId) FROM Message WHERE accountId > a.id) FROM a WHERE a.id IS NOT NULL)
            SELECT id FROM a WHERE id IS NOT NULL;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) found.Add(reader.GetString(0));
        _accountIds = found;
    }

    private bool RememberSeenId(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        if (!_seenIds.Add(id)) return false;
        _seenOrder.Enqueue(id);
        while (_seenOrder.Count > MaxSeenIds)
            _seenIds.Remove(_seenOrder.Dequeue());
        return true;
    }

    private void CheckNewEmails((DateTime DbTime, long DbLen, DateTime WalTime, long WalLen) sig)
    {
        try
        {
            using var con = new SqliteConnection($"Data Source={_dbPath};Mode=ReadOnly;Pooling=False;");
            con.Open();
            EnsureAccountIds(con);

            var batch = new List<(string Id, string AccountId, string Subject, long DateUnix, string DataJson)>();

            foreach (var acc in _accountIds)
            {
                var last = LastSeen(acc);
                using var cmd = con.CreateCommand();
                // Uses Mailspring's MessageListDateIndex (accountId, date DESC) instead of a full table scan.
                cmd.CommandText = @"
                    SELECT id, accountId, subject, date, data
                    FROM Message
                    WHERE accountId = @acc AND date >= @lastDate
                      AND unread = 1 AND draft = 0
                    ORDER BY date DESC;";
                cmd.Parameters.AddWithValue("@acc", acc);
                cmd.Parameters.AddWithValue("@lastDate", last.Date);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string id = reader.GetString(0);
                    string accountId = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    string subject = reader.IsDBNull(2) ? "(No Subject)" : reader.GetString(2);
                    long dateUnix = reader.GetInt64(3);
                    string dataJson = reader.IsDBNull(4) ? "{}" : reader.GetString(4);

                    if (dateUnix < last.Date || (dateUnix == last.Date && string.CompareOrdinal(id, last.Id) <= 0))
                        continue;

                    batch.Add((id, accountId, subject, dateUnix, dataJson));
                }
            }

            foreach (var item in batch.OrderBy(x => x.DateUnix).ThenBy(x => x.Id, StringComparer.Ordinal))
            {
                var last = LastSeen(item.AccountId);
                if (item.DateUnix > last.Date || (item.DateUnix == last.Date && string.CompareOrdinal(item.Id, last.Id) > 0))
                    _lastSeen[item.AccountId] = (item.DateUnix, item.Id);

                if (!RememberSeenId(item.Id)) continue;

                var (senderDisplay, snippet) = ParseMessageData(item.DataJson);
                string accountEmail = _accountMap.TryGetValue(item.AccountId, out var mappedEmail) ? mappedEmail : "Gmail";

                var notif = new EmailNotification
                {
                    MessageId = item.Id,
                    Sender = senderDisplay,
                    Subject = string.IsNullOrWhiteSpace(item.Subject) ? "(No Subject)" : item.Subject,
                    BodyPreview = snippet,
                    AccountEmail = accountEmail,
                    FolderName = accountEmail,
                    ClientSource = "Mailspring",
                    ReceivedTime = DateTimeOffset.FromUnixTimeSeconds(item.DateUnix).LocalDateTime,
                    ExtractedVerificationCode = Helpers.CodeDetectionHelper.ExtractVerificationCode(item.Subject, snippet, DateTimeOffset.FromUnixTimeSeconds(item.DateUnix).LocalDateTime)
                };

                EmailReceived?.Invoke(notif);
            }

            _lastDbSig = sig;
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
    }

    private static (string Sender, string Snippet) ParseMessageData(string json)
    {
        string sender = "Unknown Sender";
        string snippet = "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("from", out var fromArr) && fromArr.GetArrayLength() > 0)
            {
                var first = fromArr[0];
                string name = first.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string email = first.TryGetProperty("email", out var e) ? e.GetString() ?? "" : "";

                if (!string.IsNullOrWhiteSpace(name)) sender = name;
                else if (!string.IsNullOrWhiteSpace(email)) sender = email;
            }
            if (doc.RootElement.TryGetProperty("snippet", out var s))
                snippet = s.GetString() ?? "";
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
        return (sender, snippet);
    }

    public void OpenEmail(EmailNotification email)
    {
        try
        {
            string localExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mailspring", "mailspring.exe");
            if (File.Exists(localExe))
            {
                // The per-user install folder is writable without elevation: never run it with MochiDock's Administrator token.
                if (DeElevatedProcessLauncher.IsElevated())
                {
                    using var _ = DeElevatedProcessLauncher.LaunchDeElevated(localExe, "");
                }
                else
                {
                    Process.Start(new ProcessStartInfo(localExe) { UseShellExecute = true });
                }
            }
            else
            {
                ShellLauncher.OpenUri("mailspring://");
            }
        }
        catch (Exception logEx) { AppLog.Warn("Mailspring", logEx); }
    }

    public void MarkAsRead(EmailNotification email)
    {
        // Marking read in Mailspring happens via its sync engine or when opening the client
    }

    // Mailspring's database is opened read only, so MochiDock cannot mark its mail read.
    public bool CanMarkAsRead(EmailNotification email) => false;
}
