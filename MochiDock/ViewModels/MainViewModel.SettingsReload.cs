using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// Applying settings that arrive from outside the view model: the integration status and retry, a settings import, and a reload
/// of settings.json.
/// </summary>
public partial class MainViewModel
{
    public async Task RefreshIntegrationStatusAsync()
    {
        await _gowaService.CheckConnectionAsync();
        OnPropertyChanged(nameof(IntegrationStatus));
    }

    /// <summary>Re-reads settings and restarts WhatsApp, mail and weather. Completes when the connection check is done (the buttons show it as busy).</summary>
    public async Task RetryIntegrations()
    {
        _settings = SettingsService.Load();
        _gowaService.ConfigureFromSettings(_settings);
        ImapMail?.Configure(_settings.ImapAccounts);
        ApplyOutlookFolders(_settings.OutlookTrackedFolders ?? new());
        _mailService.Stop();
        _mailService.Start();
        await _gowaService.StartAsync();
        _ = PollWeatherAsync();
        await Task.Delay(1200);
        await _gowaService.CheckConnectionAsync();
        OnPropertyChanged(nameof(IntegrationStatus));
    }

    private string _currentWeatherCity = "";

    private static readonly string[] SettingsWithoutOtherNotice =
    [
        nameof(NetworkStatusAlerts), nameof(CountdownNextHoliday), nameof(CountdownBirthday), nameof(WeekReviewNotice), nameof(Habits),
        nameof(LowDiskLimitGb), nameof(RecordStatsHistory), nameof(EnableFastingReminder), nameof(EnablePrayerPreNotification),
        nameof(PrayerSoundMode), nameof(PrayerAudioPath), nameof(InterfaceScalePercent), nameof(ShowJapanHolidays), nameof(ShowIndonesiaHolidays),
        nameof(PrimaryHolidayCountry), nameof(CountJointLeaveAsDayOff), nameof(WeekdayTasksFollowMyDays), nameof(SecondClockCity), nameof(EnableWorldClock), nameof(EnableDayLog), nameof(WorldClockCities), nameof(WeekStartsOnMonday),
        nameof(DownloadAudioFormat), nameof(AiUsageAlertsEnabled), nameof(ScriptWpm), nameof(AutoSettleNotifications), nameof(DockVisibilityMode),
        nameof(AgentIndicatorStyle), nameof(ShowAgentStatusInCapsule), nameof(AgentsBubbleOnCompanion), nameof(IsAiAgentWorking), nameof(IsAiAgentWaiting), nameof(IsAgentsBubbleVisible),
    ];

    public async Task ApplyImportedSettings(AppSettings settings)
    {
        bool gowaChanged = _gowaService.Enabled != settings.EnableWhatsApp ||
                           _gowaService.UseRemoteServer != string.Equals(settings.GowaMode, "Remote", StringComparison.OrdinalIgnoreCase) ||
                           !string.Equals(_gowaService.RemoteServerUrl, settings.RemoteGowaUrl, StringComparison.OrdinalIgnoreCase) ||
                           _gowaService.GowaPort != settings.GowaPort ||
                           _gowaService.WebhookPort != settings.WebhookPort ||
                           _gowaService.RemoteCredentialsChanged;

        string targetCity = string.IsNullOrWhiteSpace(settings.WeatherCity) ? "Tokyo" : settings.WeatherCity.Trim();
        bool cityChanged = !string.Equals(_currentWeatherCity, targetCity, StringComparison.OrdinalIgnoreCase);

        _settings = settings;
        SyncWatchedApps();
        _hardwareService.NetworkUnit = MochiDock.Core.TaskbarStyle.ParseNetworkUnit(_settings.TaskbarNetworkUnit);
        _hardwareService.PingHosts = MochiDock.Core.PingHosts.Build(_settings.PingHost, _settings.PingBackupHosts);
        ApplyConnectionMonitor();
        _hardwareAlerts.ResetContinuity();
        ApplyMailFilter();
        ApplyOutlookFolders(_settings.OutlookTrackedFolders ?? new());
        ImapMail?.Configure(_settings.ImapAccounts);
        _aiUsageService.HiddenProviders = _settings.HiddenAiProviders ??= new();
        _aiUsageService.AlertsEnabled = _settings.EnableAiUsageAlerts;
        _settings.LastActiveCardType = ValidManualCard();
        _settings.ActiveSystemModule = MochiDock.Core.NavigationPolicy.Module(_settings.ActiveSystemModule);
        NotifySystemModuleSelection();
        PrayerAudio.Stop();
        _snoozedUntil = settings.SnoozeUntilTicks > DateTime.Now.Ticks ? new DateTime(settings.SnoozeUntilTicks) : DateTime.MinValue;
        PruneSuppressedNotifications();
        ApplyCapsuleTheme(settings.CapsuleTheme);
        SetCapsuleScrollSpeed(settings.CapsuleScrollSpeed);
        OnPropertyChanged(nameof(CompactCapsuleText));
        OnPropertyChanged(nameof(WeatherCityDisplay));
        RaiseCapsuleStateChanged();

        if (cityChanged || _weatherInfo == null)
        {
            _ = PollWeatherAsync();
            _ = UpdatePrayerLocationAndScheduleAsync();
        }
        else
        {
            _ = UpdatePrayerScheduleAsync();
        }
        LinkMyDaysNow();
        ShowReplacedSettings(SettingsApply.Hotkey | SettingsApply.Companion | SettingsApply.OledCare | SettingsApply.Theme |
                             SettingsApply.Scale | SettingsApply.Reposition | SettingsApply.CapsuleRefresh);

        if (gowaChanged)
        {
            _gowaService.ConfigureFromSettings(_settings);
            await _gowaService.StartAsync();
            await Task.Delay(1200);
        }
        else
        {
            _gowaService.ConfigureFromSettings(_settings);
        }

        await _gowaService.CheckConnectionAsync();
        OnPropertyChanged(nameof(IntegrationStatus));
    }

    /// <summary>Refreshes everything that shows a setting, after the settings were replaced (an import, a restore, a linked PC).</summary>
    private void ShowReplacedSettings(SettingsApply effects)
    {
        ApplyDateFormat();
        ShowMyDays();
        _scenes?.OnScenesChanged();
        OnPropertyChanged(nameof(Settings));
        // OnboardingDismissed comes from the imported file: the welcome banner and the dock height read it.
        OnPropertyChanged(nameof(IsFirstRunWelcomeVisible));Updates.OnWelcomeVisibilityChanged();
        // Settings that show themselves only through their own property.
        foreach (string name in SettingsWithoutOtherNotice) OnPropertyChanged(name);
        SettingsChanged?.Invoke(effects);
        ApplyReminderSettings();
        ApplyAutoQuietSettings();
        OnPropertyChanged(nameof(HeaderTabOrder));
        OnPropertyChanged(nameof(IsCustomHeaderTabOrder));
        OnPropertyChanged(nameof(ShowStatsTab));
        OnPropertyChanged(nameof(ShowWeatherTab));
        OnPropertyChanged(nameof(ShowPomodoroTab));
        ApplyFocusLengths();
        OnPropertyChanged(nameof(RainSoonNotice));
        OnPropertyChanged(nameof(AirAndUvNotice));
        OnPropertyChanged(nameof(EnablePrayerTimes));
        OnPropertyChanged(nameof(EnablePrayerLog));
        OnPropertyChanged(nameof(EnableFastingTracker));
        FastingChanged?.Invoke();
        OnPropertyChanged(nameof(ShowTodayTab));OnPropertyChanged(nameof(ShowFxRatesTab));
        OnPropertyChanged(nameof(ShowAiUsageTab));
        OnPropertyChanged(nameof(ShowScriptTab));
        OnPropertyChanged(nameof(ShowDownloadsTab));
        OnPropertyChanged(nameof(ShowCountdownsTab));
        OnPropertyChanged(nameof(ShowWeekTab));
        OnPropertyChanged(nameof(ShowRoomTab));
        OnPropertyChanged(nameof(ShowMascot));
        OnPropertyChanged(nameof(ShowGamesTab));
        OnPropertyChanged(nameof(ShowQuickControlsTab));
        OnPropertyChanged(nameof(ShowControlCenterTrayIcon));
        OnPropertyChanged(nameof(VolumeScrollStep));
        ApplyPinnedAppVolumesFromSettings();
        RefreshCountdowns();
        OnPropertyChanged(nameof(WornAccessory));
        Controls.MascotControl.CurrentAccessory = WornAccessory ?? "";
        Fx?.Configure(ShowFxRatesTab, _isWorkstationLocked || !_displayAwake);
        Fx?.SetPairs(_settings.FxPairs);   // imported or reloaded settings bring their own pairs (no-op when unchanged)
        OnPropertyChanged(nameof(FxPairs));
        Taskbar.OnSettingsReplaced();
        Updates.OnSettingsReplaced();
        _powerComponentItems=null;OnPropertyChanged(nameof(PowerComponentItems));RecomputePowerAllowance();Battery.OnSettingsReplaced();
        OnPropertyChanged(nameof(HideInFullscreen));
        OnPropertyChanged(nameof(ShowRiotLaunch));
        OnPropertyChanged(nameof(EnableHardwareAlerts));
        OnPropertyChanged(nameof(LowDiskNotice));
        FxAlertsChanged?.Invoke();
        OnPropertyChanged(nameof(EnableGpuHardwareSensors));
        _hardwareService.SetGpuSensorsEnabled(_settings.EnableGpuHardwareSensors);
        OnPropertyChanged(nameof(PerformanceMode));
        RefreshPerformanceMode();
        SyncAiAgentActivityService();
        OnPropertyChanged(nameof(ShowFileShelfTab));
        OnPropertyChanged(nameof(ShowClipboardTab));
        OnPropertyChanged(nameof(PersistPinnedClipboard));
        OnPropertyChanged(nameof(EnableClipboardLink));
        StartClipboardLink();
        OnPropertyChanged(nameof(KeepClipboardImages));
        _clipboardService.SetKeepImages(_settings.KeepClipboardImages);
        OnPropertyChanged(nameof(DownloadDirectory));
        OnPropertyChanged(nameof(DownloadDirectoryDisplay));
        OnPropertyChanged(nameof(HasCustomDownloadDirectory));
        _clipboardService.SetPersistPinned(_settings.PersistPinnedClipboard);
        _clipboardService.SetEnabled(_settings.ShowClipboardTab);
        OnPropertyChanged(nameof(ExcludeFromScreenCapture));
        ExcludeFromScreenCaptureChanged?.Invoke(_settings.ExcludeFromScreenCapture);
        OnPropertyChanged(nameof(ShowLyricsPronunciation));
        OnPropertyChanged(nameof(ShowLyricsFurigana));
        OnPropertyChanged(nameof(EnableSyncedLyrics));OnPropertyChanged(nameof(EnableSounds));OnPropertyChanged(nameof(EnablePowerAlerts));
        OnPropertyChanged(nameof(LyricsOffsetMs));OnPropertyChanged(nameof(LyricsOffsetText));
        SoundService.Enabled = _settings.EnableSounds;
        SoundService.Volume = _settings.NotificationVolume;
        OnPropertyChanged(nameof(NotificationVolume));
        OnPropertyChanged(nameof(IsPrayerBesideClock));

        if ((ActiveCardType == IslandCardType.Hardware && !ShowStatsTab) ||
            (ActiveCardType == IslandCardType.Weather && !ShowWeatherTab) ||
            (ActiveCardType == IslandCardType.Pomodoro && !ShowPomodoroTab) ||
            (ActiveCardType == IslandCardType.Prayer && !EnablePrayerTimes) ||
            (ActiveCardType == IslandCardType.Today && !ShowTodayTab) ||
            (ActiveCardType == IslandCardType.FxRates && !ShowFxRatesTab) ||
            (ActiveCardType == IslandCardType.AiUsage && !ShowAiUsageTab) ||
            (ActiveCardType == IslandCardType.Script && !ShowScriptTab) ||
            (ActiveCardType == IslandCardType.Downloads && !ShowDownloadsTab) ||
            (ActiveCardType == IslandCardType.Countdowns && !ShowCountdownsTab) ||
            (ActiveCardType == IslandCardType.Week && !ShowWeekTab) ||
            (ActiveCardType == IslandCardType.Room && !ShowRoomTab) ||
            (ActiveCardType == IslandCardType.Games && !ShowGamesTab) ||
            (ActiveCardType == IslandCardType.QuickControls && !ShowQuickControlsTab) ||
            (ActiveCardType == IslandCardType.FileShelf && !ShowFileShelfTab) ||
            (ActiveCardType == IslandCardType.Clipboard && !ShowClipboardTab))
        {
            ActiveCardType = IslandCardType.Media;
        }
    }
    private DateTime _lockTimestamp = DateTime.MinValue;
    private int _lockedWhatsAppCount;
    private int _lockedEmailCount;
    private int _lockedDiscordCount;
    private readonly List<string> _lockedPreviews = new();
    private bool _meetingInPill;

    // Summary Card properties
    private string _summaryTitle = "Session Summary";
    private string _summarySubtitle = "While you were away:";
    private int _summaryWhatsAppCount;
    private int _summaryEmailCount;
    private string _summaryDetails = "";
    private bool _summaryIsMorning;

    public string SummaryTitle
    {
        get => _summaryTitle;
        set { _summaryTitle = value; OnPropertyChanged(); }
    }

    public string SummarySubtitle
    {
        get => _summarySubtitle;
        set { _summarySubtitle = value; OnPropertyChanged(); }
    }

    public int SummaryWhatsAppCount
    {
        get => _summaryWhatsAppCount;
        set { _summaryWhatsAppCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSummaryWhatsApp)); }
    }

    public int SummaryEmailCount
    {
        get => _summaryEmailCount;
        set { _summaryEmailCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSummaryEmail)); }
    }

    public bool HasSummaryWhatsApp => _summaryWhatsAppCount > 0;
    public bool HasSummaryEmail => _summaryEmailCount > 0;

    public string SummaryDetails
    {
        get => _summaryDetails;
        set { _summaryDetails = value; OnPropertyChanged(); }
    }

    public bool SummaryIsMorning
    {
        get => _summaryIsMorning;
        set { _summaryIsMorning = value; OnPropertyChanged(); }
    }

    public System.Windows.Media.Color AmbientGlowColor
    {
        get => _ambientGlowColor;
        set
        {
            if (_ambientGlowColor != value)
            {
                _ambientGlowColor = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>Re-reads settings.json (after flushing pending saves) and applies it the same way an import does.</summary>
    public async Task ReloadSettingsAsync()
    {
        await SettingsService.FlushAsync();
        await ApplyImportedSettings(SettingsService.Load());
    }
}
