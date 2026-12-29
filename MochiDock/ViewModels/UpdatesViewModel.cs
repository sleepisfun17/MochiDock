using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// What the updater needs from the rest of the app. <see cref="MainViewModel"/> implements it explicitly; tests pass a fake.
/// Call members on the UI thread.
/// </summary>
public interface IUpdatesHost
{
    /// <summary>The live settings object (import or reload can replace it, so it is read every time).</summary>
    AppSettings Settings { get; }
    void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None);

    /// <summary>The first-run welcome banner is open; What's New waits behind it.</summary>
    bool IsFirstRunWelcomeVisible { get; }

    /// <summary>The compact capsule is free for the "update available" notice (collapsed, not gaming, locked, quiet or busy).</summary>
    bool CanShowUpdateNotice();
    /// <summary>Shows <paramref name="text"/> as the capsule's update notice; a click on it opens the update.</summary>
    void ShowUpdateNotice(string text);

    /// <summary>Asks the user to confirm the install; true to install.</summary>
    bool ConfirmUpdate(UpdatePrompt prompt);
    /// <summary>Closes MochiDock so the setup that was just started can replace it.</summary>
    void ShutdownForUpdate();
}

/// <summary>The install the user is asked to confirm: the new version, and the notes of every release it brings (newest first).</summary>
public sealed record UpdatePrompt(string Version, IReadOnlyList<ReleaseNotes> Releases);

/// <summary>
/// Update check against GitHub Releases, the What's New banner, and the one-click update: only when the user asks (and confirms)
/// does MochiDock download the release's setup, check it against the release's SHA-256, and run it silently; it then restarts on
/// the new version. Exposed as <see cref="MainViewModel.Updates"/>. Use on the UI thread.
/// </summary>
public sealed class UpdatesViewModel : INotifyPropertyChanged
{
    private readonly IUpdatesHost _host;
    private readonly Func<string, CancellationToken, Task<UpdateCheckResult>> _check;
    private readonly Func<bool> _isInstalledCopy;

    /// <param name="check">The release check (tests pass a fake); by default GitHub Releases through <see cref="UpdateCheckService"/>.</param>
    /// <param name="isInstalledCopy">Whether this copy runs from the setup's install folder; by default read once from disk.</param>
    public UpdatesViewModel(IUpdatesHost host, Func<string, CancellationToken, Task<UpdateCheckResult>>? check = null, Func<bool>? isInstalledCopy = null)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _check = check ?? new UpdateCheckService().CheckAsync;
        if (isInstalledCopy != null) _isInstalledCopy = isInstalledCopy;
        else
        {
            var installed = new Lazy<bool>(UpdateInstaller.IsInstalledCopy);
            _isInstalledCopy = () => installed.Value;
        }
    }

    private AppSettings S => _host.Settings;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>The first-run welcome banner opened or closed: What's New may show or hide.</summary>
    public void OnWelcomeVisibilityChanged() => OnPropertyChanged(nameof(IsWhatsNewBannerVisible));

    /// <summary>After import or reload replaced every setting (the check switch, dismissed version, last check time).</summary>
    public void OnSettingsReplaced()
    {
        OnPropertyChanged(nameof(CheckForUpdates));
        NotifyState();
    }

    private CancellationTokenSource? _updateCts;
    private System.Windows.Threading.DispatcherTimer? _updateTimer;
    private UpdateOffer? _availableUpdate;
    private string _updateStatus = "";
    private bool _updateBusy;
    private readonly UpdateInstaller _updateInstaller = new();
    private CancellationTokenSource? _downloadCts;
    private bool _installing;
    // The "update available" capsule notice: shown once per version after an automatic check, retried while something else holds it back.
    private string? _pendingUpdateNotice;
    private System.Windows.Threading.DispatcherTimer? _updateNoticeRetry;
    private int? _downloadPercent;
    private bool _confirmingUpdate;
    private bool _whatsNewOpen;
    private const int MaxWhatsNewHighlights = 4;
    private IReadOnlyList<ReleaseHighlight> _whatsNewHighlights = Array.Empty<ReleaseHighlight>();
    private int _whatsNewMore;
    private IReadOnlyList<ReleaseNotes>? _history;

    /// <summary>True while the update confirmation prompt is open so auto-collapse pauses.</summary>
    public bool IsConfirming => _confirmingUpdate;

    /// <summary>True when this copy runs from the setup's install folder (only that copy updates itself).</summary>
    public bool IsInstalledCopy => _isInstalledCopy();
    /// <summary>An update can be installed from inside the app: the release has a verifiable setup and this is the installed copy.</summary>
    public bool CanInstall => _availableUpdate?.Installer != null && IsInstalledCopy && !_installing;
    public bool IsDownloading => _downloadCts != null;
    /// <summary>Why an available update has to be installed by hand, or empty.</summary>
    public string InstallHint => _availableUpdate == null || _installing ? "" :
        _availableUpdate.Installer == null ? "This release has no setup MochiDock can check, so install it from the release page." :
        !IsInstalledCopy ? "This copy wasn't installed with the setup; download the update from the release page." : "";
    public bool HasInstallHint => InstallHint.Length > 0;

    public string CurrentVersionText => UpdateCheckService.CurrentVersion;
    public UpdateOffer? AvailableUpdate => _availableUpdate;
    public bool HasUpdate => _availableUpdate != null;
    public string TrayText => _availableUpdate == null ? "" : CanInstall ? $"Update to {_availableUpdate.Version}…" : $"Update available: {_availableUpdate.Version}";

    public string StatusText
    {
        get
        {
            if (_installing && _updateStatus.Length > 0) return _updateStatus;
            if (_availableUpdate != null) return $"Version {_availableUpdate.Version} is available (you have {CurrentVersionText}).";
            string last = S.LastUpdateCheckUtc is { } t ? $" Last checked {t.ToLocalTime():g}." : "";
            return string.IsNullOrEmpty(_updateStatus) ? $"Version {CurrentVersionText}.{last}" : $"Version {CurrentVersionText}. {_updateStatus}{last}";
        }
    }

    /// <summary>The update button in the quick settings header: the version, "Checking…", "Update to x", or the download progress.</summary>
    public UpdateChipState ChipState =>
        UpdateChipPolicy.State(_updateBusy, _availableUpdate != null, CanInstall, IsDownloading, _installing);
    public string ChipText => UpdateChipPolicy.Text(ChipState, CurrentVersionText, _availableUpdate?.Version, _downloadPercent);
    public bool IsChipHighlighted => UpdateChipPolicy.IsHighlighted(ChipState);
    public bool IsChipInteractive => UpdateChipPolicy.IsInteractive(ChipState);
    public string ChipToolTip => ChipState switch
    {
        UpdateChipState.Current => StatusText + " Click to check now.",
        UpdateChipState.Install => StatusText + " Click to update.",
        UpdateChipState.Available => StatusText + " " + InstallHint + " Click to open the release page.",
        _ => StatusText,
    };

    /// <summary>The persistent nudge (capsule dot and expanded-dock banner): an update is available, not dismissed, not installing.</summary>
    public bool IsNudgeVisible => UpdateNudgePolicy.ShouldNudge(_availableUpdate?.Version, S.DismissedUpdateVersion, _installing);
    /// <summary>A download or install is running: the banner then shows the progress text and only a cancel button.</summary>
    public bool IsBannerBusy => _availableUpdate != null && (_installing || IsDownloading);
    public bool IsBannerShown => IsNudgeVisible || IsBannerBusy;
    public string BannerText => _availableUpdate == null ? "" : IsBannerBusy ? ChipText : $"MochiDock {_availableUpdate.Version} is available";
    public string BannerSummary => _availableUpdate == null || IsBannerBusy ? "" : ReleaseHighlights.FormatInlineSummary(_availableUpdate.Highlights, maxTitles: 3);
    public bool HasBannerSummary => BannerSummary.Length > 0;
    public string BannerActionText => CanInstall ? "Update" : "Download";

    public bool IsWhatsNewBannerVisible => _whatsNewOpen && _whatsNewHighlights.Count > 0 && !_host.IsFirstRunWelcomeVisible && !IsBannerShown;
    public string WhatsNewTitle => $"Updated to v{CurrentVersionText}";
    public IReadOnlyList<ReleaseHighlight> WhatsNewHighlights => _whatsNewHighlights;
    /// <summary>The changes the banner has no room for: "and 4 more".</summary>
    public string WhatsNewMoreText => $"and {_whatsNewMore} more";
    public bool HasMoreWhatsNew => _whatsNewMore > 0;

    /// <summary>The notes of every release up to this build, newest first, from the changelog built into the app. Read once, on first use.</summary>
    public IReadOnlyList<ReleaseNotes> ReleaseHistory => _history ??= MochiDock.Core.ReleaseHistory.ParseChangelog(ReadEmbeddedChangelog());
    /// <summary>The notes of the releases newer than this build, newest first; empty when it is current.</summary>
    public IReadOnlyList<ReleaseNotes> AvailableReleases => _availableUpdate?.Releases ?? Array.Empty<ReleaseNotes>();

    private void NotifyChip()
    {
        OnPropertyChanged(nameof(ChipState));
        OnPropertyChanged(nameof(ChipText));
        OnPropertyChanged(nameof(IsChipHighlighted));
        OnPropertyChanged(nameof(IsChipInteractive));
        OnPropertyChanged(nameof(ChipToolTip));
        OnPropertyChanged(nameof(BannerText));
        OnPropertyChanged(nameof(BannerSummary));
        OnPropertyChanged(nameof(HasBannerSummary));
    }

    /// <summary>A click on the header's update button: check, install (after its confirmation), or open the release page.</summary>
    public Task ChipClickAsync()
    {
        switch (ChipState)
        {
            case UpdateChipState.Current: return CheckAsync(manual: true);
            case UpdateChipState.Install: return InstallAsync();
            case UpdateChipState.Available: OpenReleasePage(); break;
        }
        return Task.CompletedTask;
    }

    /// <summary>Dismiss on the dot/banner: remembers the version; a newer release nudges again. The chip, tray and Settings keep showing the update.</summary>
    public void DismissNudge()
    {
        if (_availableUpdate is not { } offer) return;
        _host.UpdateSettings(x => x.DismissedUpdateVersion = offer.Version, SettingsApply.None);
        _updateNoticeRetry?.Stop();
        _pendingUpdateNotice = null;
        NotifyState();
    }

    /// <summary>The banner's Update button: installs after the usual confirmation, or opens the release page on copies that cannot self-update.</summary>
    public Task BannerActionAsync() => ChipClickAsync();

    private void NotifyState()
    {
        NotifyChip();
        OnPropertyChanged(nameof(IsNudgeVisible));
        OnPropertyChanged(nameof(IsBannerBusy));
        OnPropertyChanged(nameof(IsBannerShown));
        OnPropertyChanged(nameof(IsWhatsNewBannerVisible));
        OnPropertyChanged(nameof(BannerActionText));
        OnPropertyChanged(nameof(AvailableUpdate));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(TrayText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(IsDownloading));
        OnPropertyChanged(nameof(InstallHint));
        OnPropertyChanged(nameof(HasInstallHint));
    }

    /// <summary>Loads highlights for the current build from the embedded CHANGELOG.md and opens the What's New banner on upgrades.</summary>
    public void InitializeWhatsNew()
    {
        if (_whatsNewHighlights.Count == 0)
        {
            var all = ReleaseHighlights.ParseFromChangelog(ReadEmbeddedChangelog(), CurrentVersionText, maxItems: int.MaxValue);
            _whatsNewHighlights = all.Take(MaxWhatsNewHighlights).ToList();
            _whatsNewMore = all.Count - _whatsNewHighlights.Count;
            OnPropertyChanged(nameof(WhatsNewHighlights));
            OnPropertyChanged(nameof(WhatsNewMoreText));
            OnPropertyChanged(nameof(HasMoreWhatsNew));
        }

        if (!S.OnboardingDismissed)
        {
            if (string.IsNullOrWhiteSpace(S.LastSeenVersion))
                _host.UpdateSettings(x => x.LastSeenVersion = CurrentVersionText, SettingsApply.None);
            return;
        }

        if (_whatsNewHighlights.Count > 0 && WhatsNewPolicy.ShouldShow(CurrentVersionText, S.LastSeenVersion, onboardingDismissed: true))
        {
            _whatsNewOpen = true;
            OnPropertyChanged(nameof(WhatsNewTitle));
            OnPropertyChanged(nameof(IsWhatsNewBannerVisible));
        }
    }

    public void DismissWhatsNew()
    {
        _whatsNewOpen = false;
        if (!string.Equals(S.LastSeenVersion, CurrentVersionText, StringComparison.OrdinalIgnoreCase))
            _host.UpdateSettings(x => x.LastSeenVersion = CurrentVersionText, SettingsApply.None);
        OnPropertyChanged(nameof(IsWhatsNewBannerVisible));
    }

    /// <summary>Opens the project's list of releases in the browser.</summary>
    public static void OpenAllReleasesPage() => ShellLauncher.OpenUri(UpdateFeed.ReleasePrefix + "releases");

    private static string ReadEmbeddedChangelog()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MochiDock.CHANGELOG.md");
            if (stream == null) return "";
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            AppLog.Warn("Update", ex);
            return "";
        }
    }

    /// <summary>First check 30 seconds after start (never delays startup), then every 4 hours while "Check for updates" is on.</summary>
    public void Start()
    {
        InitializeWhatsNew();
        if (_updateTimer != null) return;
        UpdateInstaller.CleanUp();   // a setup left from an earlier update is no longer needed
        _updateCts = new CancellationTokenSource();
        _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _updateTimer.Tick += (s, e) =>
        {
            _updateTimer!.Interval = TimeSpan.FromHours(4);
            _ = CheckAsync(manual: false);
        };
        _updateTimer.Start();
    }

    public void Stop()
    {
        _updateTimer?.Stop();
        _updateTimer = null;
        _updateNoticeRetry?.Stop();
        _pendingUpdateNotice = null;
        try { _updateCts?.Cancel(); } catch (Exception ex) { AppLog.Warn("Update", ex); }
        try { _updateCts?.Dispose(); } catch { }
        _updateCts = null;
        try { _downloadCts?.Cancel(); } catch (Exception ex) { AppLog.Warn("Update", ex); }
    }

    public async Task CheckAsync(bool manual)
    {
        if (!manual && !S.CheckForUpdates) return;
        if (_updateBusy || _installing) return;
        _updateBusy = true;
        var cts = _updateCts ??= new CancellationTokenSource();
        try
        {
            _updateStatus = "Checking...";
            OnPropertyChanged(nameof(StatusText));
            NotifyChip();
            var result = await _check(UpdateCheckService.CurrentVersion, cts.Token);
            if (result.State != UpdateCheckState.Failed)
            {
                _availableUpdate = result.Offer;
                _updateStatus = result.State == UpdateCheckState.Available ? "" : result.Message;
                _host.UpdateSettings(x => x.LastUpdateCheckUtc = DateTime.UtcNow);
            }
            else if (_availableUpdate == null)
            {
                _updateStatus = result.Message;
            }
            if (UpdateAnnouncePolicy.ShouldAnnounce(result.Offer?.Version, S.LastAnnouncedUpdate, manual) &&
                UpdateNudgePolicy.ShouldNudge(result.Offer?.Version, S.DismissedUpdateVersion, _installing))
            {
                _pendingUpdateNotice = result.Offer!.Version;
                TryShowNotice();
            }
        }
        catch (OperationCanceledException) { _updateStatus = ""; }
        finally
        {
            _updateBusy = false;
            NotifyState();
        }
    }

    public bool CheckForUpdates
    {
        get => S.CheckForUpdates;
        set
        {
            if (S.CheckForUpdates == value) return;
            _host.UpdateSettings(s => s.CheckForUpdates = value, SettingsApply.None);
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Shows the pending "update available" notice when the compact capsule is idle and nothing else holds it (expanded, gaming,
    /// lock, screen off, a message, prayer or reminder, snooze or quiet hours); otherwise waits for collapse or retries every five minutes.
    /// The version counts as announced only once the notice was actually shown in the compact pill.
    /// </summary>
    private void TryShowNotice()
    {
        if (_pendingUpdateNotice is not { } version || _availableUpdate?.Version != version) { _pendingUpdateNotice = null; _updateNoticeRetry?.Stop(); return; }
        bool canShow = _host.CanShowUpdateNotice();
        if (!canShow)
        {
            if (_updateNoticeRetry == null)
            {
                _updateNoticeRetry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
                _updateNoticeRetry.Tick += (_, _) => TryShowNotice();
            }
            if (!_updateNoticeRetry.IsEnabled) _updateNoticeRetry.Start();
            return;
        }
        _updateNoticeRetry?.Stop();
        _pendingUpdateNotice = null;
        _host.UpdateSettings(x => x.LastAnnouncedUpdate = version, SettingsApply.None);
        AppLog.Info("Update", $"Update notice: {version}.");
        _host.ShowUpdateNotice(CanInstall ? $"Update {version} available · Tap to update" : $"Update {version} available · Tap for details");
    }

    /// <summary>True while an "update available" notice waits for the capsule to be free.</summary>
    public bool HasPendingNotice => _pendingUpdateNotice != null;

    /// <summary>The dock collapsed: try the waiting notice again now instead of at the next five-minute retry.</summary>
    public void RetryPendingNotice()
    {
        if (_pendingUpdateNotice != null) TryShowNotice();
    }

    /// <summary>
    /// The tray's update item: installs when that is possible, otherwise opens the release page.
    /// </summary>
    public Task FromTrayAsync() => CanInstall ? InstallAsync() : Task.Run(OpenReleasePage);

    /// <summary>
    /// After one confirmation: downloads the release's setup, checks its size and SHA-256 against the release, starts it silently and
    /// closes MochiDock, which the setup starts again on the new version. Any failure leaves the current version running.
    /// </summary>
    public async Task InstallAsync()
    {
        var offer = _availableUpdate;
        if (offer?.Installer is not { } asset || !IsInstalledCopy || _installing || _confirmingUpdate) return;
        bool confirmed;
        _confirmingUpdate = true;
        try
        {
            confirmed = _host.ConfirmUpdate(new UpdatePrompt(offer.Version, AvailableReleases));
        }
        finally
        {
            _confirmingUpdate = false;
        }
        if (!confirmed) return;

        _installing = true;
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        _downloadPercent = null;
        _updateStatus = "Starting the download…";
        NotifyState();
        bool launched = false;
        bool downloadDone = false;
        try
        {
            var progress = new Progress<(long Done, long Total)>(p =>
            {
                if (downloadDone || !_installing) return;
                _updateStatus = $"Downloading {p.Done / 1048576.0:0.0} of {p.Total / 1048576.0:0.0} MB…";
                _downloadPercent = p.Total > 0 ? (int)(p.Done * 100 / p.Total) : null;
                OnPropertyChanged(nameof(StatusText));
                NotifyChip();
            });
            var setup = await _updateInstaller.DownloadAsync(asset, progress, _downloadCts.Token);
            downloadDone = true;
            _downloadCts.Dispose();
            _downloadCts = null;
            _downloadPercent = null;
            _updateStatus = "Installing, MochiDock will restart in a moment…";
            NotifyState();
            if (!await Task.Run(() => UpdateInstaller.Launch(setup)))
            {
                _updateStatus = "The update installer could not be started.";
                return;
            }
            launched = true;
            await Task.Delay(400);   // let the setup start before this copy leaves
            _host.ShutdownForUpdate();
        }
        catch (OperationCanceledException) { _updateStatus = "Update canceled."; }
        catch (UpdateVerificationException ex) { _updateStatus = ex.Message; AppLog.Warn("Update", ex); }
        catch (Exception ex)
        {
            _updateStatus = "The update could not be downloaded or started. Try again, or install it from the release page.";
            AppLog.Warn("Update", ex);
        }
        finally
        {
            downloadDone = true;
            _downloadCts?.Dispose();
            _downloadCts = null;
            if (!launched)
            {
                _installing = false;
                NotifyState();
            }
        }
    }

    public void CancelDownload() => _downloadCts?.Cancel();

    /// <summary>Opens the release page in the browser. Only addresses of this project's releases are ever opened.</summary>
    public void OpenReleasePage()
    {
        string? url = _availableUpdate?.Url;
        if (!UpdateFeed.IsTrustedReleaseUrl(url)) return;
        ShellLauncher.OpenUri(url);
    }
}
