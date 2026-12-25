using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>
/// Classic Outlook mail source. The COM work lives in <see cref="OutlookComReader"/>. When MochiDock is elevated
/// (the normal case) the reader runs in a non-elevated helper process, because Windows blocks COM between an
/// elevated client and a normal Outlook; otherwise it runs in this process.
/// </summary>
public class OutlookMailService : IMailService
{
    public string ServiceName => "Outlook";
    public bool IsAvailable => _enabled && OutlookComReader.IsInstalled;

    /// <summary>Why Outlook mail is not arriving (shown on the Health page), or null. Always null without classic Outlook or when it is not watched.</summary>
    public string? Problem => !IsAvailable ? null : _helperMissing ? OutlookHelperHost.MissingProblem : _host?.Problem;

    volatile bool _helperMissing;

    public event Action<EmailNotification>? EmailReceived;

    public bool FilterAds { get; set; } = true; // set from AppSettings.FilterAds at startup

    /// <summary>Folder names (besides every Inbox) watched with their subfolders; set from AppSettings.OutlookTrackedFolders at startup.</summary>
    public IReadOnlyList<string> TrackedFolders { get; set; } = OutlookFolderPolicy.DefaultTrackedFolders;

    /// <summary>Watch only the listed folders and their subfolders (not the Inbox); set from AppSettings.OutlookOnlyListedFolders.</summary>
    public bool OnlyListedFolders { get; set; }

    /// <summary>Whether Outlook is watched at all; set from AppSettings.EnableOutlookMail at startup, then through <see cref="UpdateEnabled"/>.</summary>
    public bool Enabled { get => _enabled; init => _enabled = value; }

    volatile bool _enabled = true;
    volatile OutlookComReader? _reader;
    volatile OutlookHelperHost? _host;
    readonly object _gate = new();
    bool _started, _connected;   // under _gate

    public void Start()
    {
        lock (_gate)
        {
            _started = true;
            if (_connected) Disconnect();
            _connected = _enabled;
            if (_connected) Connect();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _started = false;
            if (_connected) Disconnect();
            _connected = false;
        }
    }

    /// <summary>Starts or stops watching Outlook. Runs in the background, because stopping waits for the reader or the helper to end.</summary>
    public Task UpdateEnabled(bool enabled)
    {
        if (_enabled == enabled) return Task.CompletedTask;
        _enabled = enabled;
        return Task.Run(() =>
        {
            try
            {
                lock (_gate)
                {
                    // The newest choice counts, also when the box was clicked twice before this ran.
                    if (!_started || _connected == _enabled) return;
                    _connected = _enabled;
                    if (_connected) Connect(); else Disconnect();
                    AppLog.Info("Outlook", _connected ? "Watching Outlook again." : "Outlook is no longer watched (turned off in Settings).");
                }
            }
            catch (Exception ex) { AppLog.Warn("Outlook", ex); }
        });
    }

    internal virtual void Connect()
    {
        bool elevated = OutlookHelperHost.IsElevated();
        if (elevated && OutlookHelperHost.IsHelperAvailable)
        {
            var host = new OutlookHelperHost { TrackedFolders = TrackedFolders, OnlyListedFolders = OnlyListedFolders };
            host.MailArrived += OnMail;
            host.Start();
            _host = host;
            return;
        }

        if (elevated)
        {
            _helperMissing = true;
            AppLog.Warn("Outlook", "MochiDock is elevated but the Outlook helper is missing or incomplete; Outlook cannot be reached from an elevated process.");
            return;
        }

        var reader = new OutlookComReader(LogReaderMessage);
        reader.MailArrived += OnMail;
        reader.SetTrackedFolders(TrackedFolders, OnlyListedFolders);
        reader.Start();
        _reader = reader;
    }

    internal virtual void Disconnect()
    {
        _host?.Dispose();
        _host = null;
        _reader?.Stop();
        _reader = null;
        _helperMissing = false;
    }

    /// <summary>Applies a new tracked-folder list to the running reader or helper.</summary>
    public void UpdateTrackedFolders(IReadOnlyList<string> names, bool onlyListed)
    {
        TrackedFolders = names;
        OnlyListedFolders = onlyListed;
        _host?.SendTrackedFolders(names, onlyListed);
        _reader?.SetTrackedFolders(names, onlyListed);
    }

    public void OpenEmail(EmailNotification email)
    {
        if (_host is { } host) host.Open(email.EntryId);
        else if (_reader is { } reader) reader.Open(email.EntryId);
        else
        {
            ShellLauncher.StartRegisteredApp("outlook.exe");
        }
    }

    public void MarkAsRead(EmailNotification email)
    {
        if (_host is { } host) host.MarkRead(email.EntryId);
        else _reader?.MarkRead(email.EntryId);
    }

    public bool CanMarkAsRead(EmailNotification email) => _enabled;

    /// <summary>The Outlook reader reports routine steps and failures as plain text; only the failures are problems.</summary>
    internal static void LogReaderMessage(string message)
    {
        if (message.Contains("failed", StringComparison.OrdinalIgnoreCase) || message.Contains("could not", StringComparison.OrdinalIgnoreCase)) AppLog.Warn("Outlook", message);
        else AppLog.Info("Outlook", message);
    }

    void OnMail(OutlookMailDto mail)
    {
        if (!_enabled) return;   // already on its way when Outlook was turned off
        try
        {
            if (FilterAds && MailAdFilter.IsAdvertisement(mail.Sender, mail.Subject, mail.Body))
            {
                AppLog.Info("Outlook", "Skipped as advertisement.");
                return;
            }

            AppLog.Info("Outlook", "Mail reached the dock.");
            EmailReceived?.Invoke(new EmailNotification
            {
                EntryId = mail.EntryId,
                Sender = mail.Sender,
                Subject = mail.Subject,
                BodyPreview = CleanPreview(mail.Body),
                FolderName = mail.FolderName,
                ClientSource = "Outlook",
                ReceivedTime = mail.ReceivedTime,
                ExtractedVerificationCode = Helpers.CodeDetectionHelper.ExtractVerificationCode(mail.Subject, mail.Body, mail.ReceivedTime)
            });
        }
        catch (Exception ex) { AppLog.Warn("Outlook", ex); }
    }

    static string CleanPreview(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "(No content)";
        var clean = System.Text.RegularExpressions.Regex.Replace(body, @"\s+", " ").Trim();
        if (clean.Length > 90) clean = clean[..90] + "...";
        return clean;
    }
}
