using CapsuleNoticeKind = MochiDock.Core.CapsuleNoticeKind;
using CapsuleNoticePolicy = MochiDock.Core.CapsuleNoticePolicy;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Models;
using MochiDock.Services;
using MascotMood = MochiDock.Core.MascotMood;

namespace MochiDock.ViewModels;

public enum IslandCardType
{
    Media,
    Email,
    WhatsApp,
    Discord,
    Apps,
    Settings,
    Hardware,
    Summary,
    Weather,
    Pomodoro,
    Prayer,
    FileShelf,
    Clipboard,
    Today,
    FxRates,
    AiUsage,
    Script,
    Downloads,
    Countdowns,
    Week,
    Room,
    Games,
    QuickControls
}

public partial class MainViewModel : INotifyPropertyChanged
{
    // ───────────── Resting clock and header date/time ─────────────
    private DateTime _lastCalendarDate = DateTime.Today;
    public string CurrentTimeText => DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public string CurrentDateText => MochiDock.Core.DateDisplay.Full(DateTime.Now);
    public string HeaderDateTimeText => $"{CurrentDateText}  {CurrentTimeText}";
    public string CurrentDayOfWeekUpper => DateTime.Now.ToString("dddd", System.Globalization.CultureInfo.InvariantCulture).ToUpperInvariant();
    public string CurrentDateMonthText => DateTime.Now.ToString("MM/dd", System.Globalization.CultureInfo.InvariantCulture);
    public ObservableCollection<CalendarDayItem> CalendarDays { get; private set; } = CalendarHelper.GenerateMonthDays(DateTime.Today);

    // ───────────── Alive Idle Thoughts & Personality (Typewriter Engine) ─────────────
    private readonly string[] _idleThoughts = new[]
    {
        "waiting for you...",
        "boring...",
        "poking around...",
        "humming softly 🎵",
        "daydreaming...",
        "stretching...",
        "listening to the breeze...",
        "peek-a-boo~"
    };
    private int _idleThoughtIndex = 0;
    private readonly DispatcherTimer _idleTypewriterTimer;
    private string _targetIdleThought = "waiting for you...";
    private string _currentIdleThought = "waiting for you...";
        // ───────────── Alive Inactivity Sleep Tracker ─────────────
    private DateTime _lastActivityTime = DateTime.Now;
    private readonly DispatcherTimer _inactivitySleepTimer;

    public void ReportUserActivity()
    {
        _lastActivityTime = DateTime.Now;
        if (_baseMood is MascotMood.Sleeping or MascotMood.Coffee or MascotMood.Bored && !_isWorkstationLocked && _displayAwake)
        {
            MascotMood = MascotMood.Idle;   // you came to the dock: Mochi looks up
        }
    }
    private enum TypewriterState { Typing, Pausing, Deleting }
    private TypewriterState _typewriterState = TypewriterState.Pausing;
    private int _pauseTicks = 50; // ~5 seconds pause at 100ms ticks

    public string CurrentIdleThought
    {
        get => _currentIdleThought;
        set
        {
            if (_currentIdleThought != value)
            {
                _currentIdleThought = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CompactCapsuleText));
                OnPropertyChanged(nameof(WeatherPillText));
            }
        }
    }

    private void OnTypewriterTick()
    {
        if (HasActiveMedia || IsStatsShownInCapsule || IsNotificationInMainPill || IsPomodoroInMainPill)
            return;

        switch (_typewriterState)
        {
            case TypewriterState.Pausing:
                _pauseTicks--;
                if (_pauseTicks <= 0)
                {
                    _typewriterState = TypewriterState.Deleting;
                }
                break;

            case TypewriterState.Deleting:
                if (!string.IsNullOrEmpty(_currentIdleThought))
                {
                    // Backspace one character (accounting for emoji/surrogates)
                    if (_currentIdleThought.Length >= 2 && char.IsSurrogatePair(_currentIdleThought, _currentIdleThought.Length - 2))
                    {
                        CurrentIdleThought = _currentIdleThought.Substring(0, _currentIdleThought.Length - 2);
                    }
                    else
                    {
                        CurrentIdleThought = _currentIdleThought.Substring(0, _currentIdleThought.Length - 1);
                    }
                }
                else
                {
                    // Advance to next thought
                    _idleThoughtIndex = (_idleThoughtIndex + 1) % _idleThoughts.Length;
                    _targetIdleThought = _idleThoughts[_idleThoughtIndex];
                    _typewriterState = TypewriterState.Typing;

                    if (_baseMood == MascotMood.Idle || _baseMood == MascotMood.Waiting)
                    {
                        MascotMood = (_idleThoughtIndex % 2 == 0) ? MascotMood.Waiting : MascotMood.Idle;
                    }
                }
                break;

            case TypewriterState.Typing:
                if (_currentIdleThought.Length < _targetIdleThought.Length)
                {
                    int nextLen = _currentIdleThought.Length + 1;
                    if (nextLen < _targetIdleThought.Length && char.IsHighSurrogate(_targetIdleThought[nextLen - 1]))
                    {
                        nextLen++;
                    }
                    CurrentIdleThought = _targetIdleThought.Substring(0, nextLen);
                }
                else
                {
                    _typewriterState = TypewriterState.Pausing;
                    _pauseTicks = 45; // ~4.5 seconds pause after completing word
                }
                break;
        }
    }

    private readonly MediaService _mediaService;
    private readonly IMailService _mailService;
    private readonly GowaService _gowaService;
    private readonly DiscordNotificationService _discordService;
    private readonly WeatherService _weatherService;
    private readonly PomodoroService _pomodoroService;
    private readonly PrayerTimesService _prayerTimesService;
    private readonly LrclibService _lrclibService;
    private readonly TasksService _tasksService;
    private readonly FileShelfService _fileShelfService;
    private readonly ClipboardService _clipboardService;
    private readonly AiUsageService _aiUsageService;
    public AiUsageService AiUsageService => _aiUsageService;
    public FileShelfService FileShelfService => _fileShelfService;
    private WeatherInfo? _weatherInfo;
    private readonly DispatcherTimer _weatherPollTimer;
    private bool _isWeatherLoading;
    public bool IsWeatherLoading
    {
        get => _isWeatherLoading;
        set
        {
            if (_isWeatherLoading == value) return;
            _isWeatherLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsWeatherHourlyUnavailable));
            OnPropertyChanged(nameof(IsWeatherDailyUnavailable));
        }
    }

    public WeatherInfo? WeatherInfo
    {
        get => _weatherInfo;
        set
        {
            _weatherInfo = value;
            _mascotWeather = _mascotWeatherTracker.Update(value?.Temperature);
            RefreshMascotMood();
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeatherDisplayText));
            OnPropertyChanged(nameof(WeatherConditionText));
            OnPropertyChanged(nameof(WeatherTemperatureBadge));
            OnPropertyChanged(nameof(WeatherTemperatureShort));
            OnPropertyChanged(nameof(IsWeatherHourlyUnavailable));
            OnPropertyChanged(nameof(IsWeatherDailyUnavailable));
            RaiseCapsuleStateChanged();
        }
    }
    public string WeatherCityDisplay => !string.IsNullOrWhiteSpace(_settings?.WeatherCity) ? _settings.WeatherCity : "Tokyo";
        public string WeatherTemperatureBadge => _weatherInfo != null ? $"{_weatherInfo.Temperature:0}°C" : "";
    public string WeatherTemperatureShort => _weatherInfo != null ? $"{_weatherInfo.Temperature:0}°" : "";
    public string WeatherDisplayText => _weatherInfo != null
        ? $"{_weatherInfo.Temperature:0}°C · {_weatherInfo.WindSpeed:0.0} m/s"
        : (_isWeatherLoading ? "Loading weather..." : "Weather unavailable");
    public string WeatherConditionText => _weatherInfo?.Condition ?? (_isWeatherLoading ? "Updating forecast..." : "Check connection or city");
    public bool IsWeatherHourlyUnavailable => !IsWeatherLoading && (_weatherInfo == null || _weatherInfo.HourlyList == null || _weatherInfo.HourlyList.Count == 0);
    public bool IsWeatherDailyUnavailable => !IsWeatherLoading && (_weatherInfo == null || _weatherInfo.DailyList == null || _weatherInfo.DailyList.Count == 0);
    public bool IsWeatherInMainPill => IsWeatherDue && !IsAgentAskingBesideClock && !IsAgentStatusBesideClock;
    /// <summary>The weather belongs in the capsule, unless the words about an agent take its place.</summary>
    private bool IsWeatherDue =>
        !IsMinimalDotActive &&
        (_settings?.ShowWeatherInCapsule ?? false) && _weatherInfo != null &&
        !HasActiveMedia && !IsNotificationInMainPill && !IsPrayerReminderVisible && !IsPrayerArrivalVisible && !IsMeetingInMainPill &&
        !IsRamadanBadgeDue;

    /// <summary>The capsule's meeting countdown text ("Standup · in 4 min"), or empty when no meeting is close or the option is off.</summary>
    public string MeetingCountdownText =>
        (_settings?.ShowMeetingCountdown ?? false) && CalendarFeed?.Events is { Count: > 0 } events
            ? MochiDock.Core.MeetingCountdownPolicy.Next(events, DateTime.Now)?.Text ?? ""
            : "";

    /// <summary>The next meeting for the privacy screen, which looks further ahead and behind than the capsule.</summary>
    public string PrivacyMeetingText =>
        (_settings?.ShowMeetingCountdown ?? false) && CalendarFeed?.Events is { Count: > 0 } events
            ? MochiDock.Core.MeetingCountdownPolicy.Next(events, DateTime.Now, MochiDock.Core.MeetingCountdownPolicy.PrivacyLeadMinutes, MochiDock.Core.MeetingCountdownPolicy.PrivacyGraceMinutes)?.Text ?? ""
            : "";

    /// <summary>
    /// The resting capsule shows the meeting countdown: below media, notifications, game and pinned-stats readouts and prayer
    /// notices; above the Pomodoro timer, the weather clock and the prayer countdown (which it hides while it shows).
    /// </summary>
    public bool IsMeetingInMainPill =>
        !IsMinimalDotActive && !_wasGaming && !HasActiveMedia && !IsStatsShownInCapsule && !IsNotificationInMainPill &&
        !IsPrayerReminderVisible && !IsPrayerArrivalVisible && !IsHardwareNoticeVisible && MeetingCountdownText.Length > 0;
    public bool IsWeatherInPrayerReminder => (_settings?.ShowWeatherInCapsule ?? false) && _weatherInfo != null && IsPrayerReminderVisible;
    public bool IsWeatherInGamingReadout => (_settings?.ShowWeatherInCapsule ?? false) && _weatherInfo != null;
    public string WeatherPillText => CurrentTimeText;
    /// <summary>The capsule shows only the clock (no weather, Pomodoro, media or notice). The side columns match so the time is centred.</summary>
    public bool IsRestingClockPill => !IsMinimalDotActive && !IsWeatherInMainPill && !IsPrayerBesideClock && !string.IsNullOrEmpty(CompactCapsuleText) && CompactCapsuleText == CurrentTimeText;
    public bool IsPrimaryCapsuleReading => !HasActiveMedia && !IsNotificationInMainPill && !IsHardwareNoticeVisible && !IsPrayerArrivalVisible;

    private readonly HardwareMonitorService _hardwareService = new();
    private readonly AudioEndpointService _audioService = new();
    public AudioEndpointService AudioService => _audioService;
    private readonly DispatcherTimer _autoCollapseTimer;
    private readonly DispatcherTimer _hardwarePollTimer;
    private bool _hardwarePollInFlight;

    private AppSettings _settings;
    public AppSettings Settings => _settings;

    private bool _isExpanded;
    private bool _isPinned;
    private IslandCardType _activeCardType = IslandCardType.Media;
    private MascotMood _mascotMood = MascotMood.Idle;
    // The mood the rest of the app asks for (set through MascotMood); the face shown is the policy's choice of it plus the ambient inputs.
    private MascotMood _baseMood = MascotMood.Idle;
    private bool _mascotOverdue, _mascotGpuHot, _mascotOverloaded, _mascotBatteryLow;
    private MochiDock.Core.MascotWeather _mascotWeather = MochiDock.Core.MascotWeather.Mild;
    private readonly MochiDock.Core.MascotWeatherTracker _mascotWeatherTracker = new();
    private readonly MochiDock.Core.SustainedLoadTracker _mascotLoadTracker = new();

    private HardwareStats _hardwareStats = new();
    private string _currentAudioDeviceName = "Audio Output";
    private System.Windows.Media.Color _ambientGlowColor = System.Windows.Media.Color.FromArgb(140, 10, 132, 255);

    // Gaming DND & Lock Screen State
    private bool _wasGaming;
    private int _queuedGamingWhatsAppCount;
    private int _queuedGamingEmailCount;
    private int _queuedGamingDiscordCount;
    private readonly List<string> _queuedGamingPreviews = new();

    private bool _isWorkstationLocked;
    private DateTime _snoozedUntil = DateTime.MinValue;

    private string _capsuleTheme = "Default";
    private double _capsuleScrollSpeed = 35;
    public string CapsuleTheme { get => _capsuleTheme; private set { _capsuleTheme = value; OnPropertyChanged(); } }
    public double CapsuleScrollSpeed { get => _capsuleScrollSpeed; private set { _capsuleScrollSpeed = value; OnPropertyChanged(); } }
    

    
    private string _idleStatusText = "Mochi is sleeping...";
    public string IdleStatusText
    {
        get => _idleStatusText;
        set { _idleStatusText = value; OnPropertyChanged(); OnPropertyChanged(nameof(CompactCapsuleText)); }
    }

    /// <summary>True when WhatsApp is on and at least one device is linked.</summary>
    public bool WhatsAppIsLinked => _gowaService.Enabled && _gowaService.Accounts.Count > 0;

    /// <summary>One line for the WhatsApp settings page: off, not linked yet (with the reason when known) or the linked device.</summary>
    public string WhatsAppLinkStatus
    {
        get
        {
            if (!_gowaService.Enabled) return "WhatsApp is off.";
            if (_gowaService.Accounts.Count > 0)
                return !string.IsNullOrEmpty(_gowaService.ConnectedDeviceName) ? $"Linked: {_gowaService.ConnectedDeviceName}" : "Linked.";
            return string.IsNullOrEmpty(_gowaService.ConnectionProblem) ? "Not linked yet." : $"Not linked yet ({_gowaService.ConnectionProblem}).";
        }
    }

    public string IntegrationStatus
    {
        get
        {
            string modeLabel = _gowaService.UseRemoteServer ? "Server" : "Local";
            string waStatus = !_gowaService.Enabled ? "WhatsApp: Off" : _gowaService.IsHealthy 
                ? (!string.IsNullOrEmpty(_gowaService.ConnectedDeviceName) ? $"WhatsApp ({modeLabel}): {_gowaService.ConnectedDeviceName}" : $"WhatsApp ({modeLabel}): Connected") 
                : $"WhatsApp ({modeLabel}): Disconnected" + (string.IsNullOrEmpty(_gowaService.ConnectionProblem) ? "" : $" ({_gowaService.ConnectionProblem})");
            string mailStatus = _mailService.IsAvailable ? "Mail: Ready" : "Mail: Unavailable";
            return $"{waStatus} · {mailStatus}";
        }
    }

    private string _lastClockMinute = "";
    public event Action? MediaPositionUpdated;
    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel(MediaService mediaService, IMailService mailService, GowaService gowaService, DiscordNotificationService discordService, WeatherService weatherService, PomodoroService pomodoroService, PrayerTimesService prayerTimesService, LrclibService lrclibService, TasksService tasksService, FileShelfService fileShelfService, ClipboardService clipboardService, Action<AppSettings>? saveNavigationSettings = null, AppSettings? initialSettings = null)
    {
        _saveNavigationSettings = saveNavigationSettings ?? SettingsService.Save;
        Battery = new BatteryViewModel(this);
        Taskbar = new TaskbarReadoutViewModel(this);
        Updates = new UpdatesViewModel(this);
        _lastClockMinute = CurrentTimeText;
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (s, e) =>
        {
            bool minuteChanged = false;
            string nowMinute = CurrentTimeText;
            if (!string.Equals(_lastClockMinute, nowMinute, StringComparison.Ordinal))
            {
                minuteChanged = true;
                _lastClockMinute = nowMinute;
                CheckFastingReminder();   // once a minute
                CheckImsakReminder();
                RemoveOldFinishedTasks();
                CheckFxAlerts();
                CheckLowDisk();
                OnPropertyChanged(nameof(CurrentTimeText));
                OnPropertyChanged(nameof(CurrentDateText));
                OnPropertyChanged(nameof(HeaderDateTimeText));
                bool meetingInPill = IsMeetingInMainPill;
                if (DateTime.Today != _countdownsDay) RefreshCountdowns();   // a new day: days left change and passed dates drop off
                if (meetingInPill != _meetingInPill)
                {
                    // The countdown starts or ends: the weather, Pomodoro and prayer modes give way to it or come back.
                    _meetingInPill = meetingInPill;
                    OnPropertyChanged(nameof(IsMeetingInMainPill));
                    OnPropertyChanged(nameof(IsCompactMarqueeEnabled));
                    RaiseCapsuleStateChanged();
                }
                else if (!_isExpanded && !HasActiveMedia && !IsStatsShownInCapsule && !IsNotificationInMainPill && !IsPomodoroInMainPill)
                {
                    OnPropertyChanged(nameof(CompactCapsuleText));
                }
            }
            UpdateActivityFace();   // Pomodoro state, FX change and the weather can change without navigation
            UpdateDayFace();        // throttled to every 30 seconds
            RecordMoodMinute();     // one minute of the face worn, for the Week and Room tabs
            if (DateTime.Today != _lastCalendarDate)
            {
                _lastCalendarDate = DateTime.Today;
                CalendarDays = CalendarHelper.GenerateMonthDays(DateTime.Today);
                OnPropertyChanged(nameof(CalendarDays));
                OnPropertyChanged(nameof(CurrentDayOfWeekUpper));
                OnPropertyChanged(nameof(CurrentDateMonthText));
            }
            if (_currentPrayerSchedule != null && (minuteChanged || _activeCardType == IslandCardType.Prayer || _prayerArrivalUntil != default))
            {
                UpdatePrayerSchedule();
                if (_activeCardType == IslandCardType.Prayer)
                {
                    OnPropertyChanged(nameof(CurrentPrayerSchedule));
                }
            }
        };
        _clockTimer.Start();

        _prayerTimesService = prayerTimesService;
        _tasksService = tasksService;
        _lrclibService = lrclibService;
        _fileShelfService = fileShelfService;
        _fileShelfService.PhoneFileReceived += () => App.Current.Dispatcher.BeginInvoke(ShowSurprisedMoment);
        _fileShelfService.Changed += () => App.Current.Dispatcher.BeginInvoke(() =>
        {
            if (!_fileShelfService.IsRunning && PhoneDropState == "Running") SetDropState("Stopped");
            OnPropertyChanged(nameof(DropServerUrl)); OnPropertyChanged(nameof(PhoneDropStatus)); OnPropertyChanged(nameof(IsPhoneDropRunning)); OnPropertyChanged(nameof(PhoneDropHelp));
            if (!_fileShelfService.IsRunning || !_fileShelfService.HasPendingApproval)
            {
                _dropProposal = null; OnPropertyChanged(nameof(HasDropProposal)); OnPropertyChanged(nameof(DropProposalText));
            }
        });
        _fileShelfService.ApprovalRequested += proposal => App.Current.Dispatcher.BeginInvoke(() =>
        {
            _dropProposal = proposal; ShowFileShelf(false);
            OnPropertyChanged(nameof(HasDropProposal)); OnPropertyChanged(nameof(DropProposalText));
        });
        ThemeService.LookChanged += () => { if (IsPhoneDropRunning) RefreshPhonePage(); };
        _clipboardService = clipboardService;
        StartPhoneText();
        _mediaService = mediaService;
        _mailService = mailService;
        Email = new EmailViewModel(this, mailService);
        _gowaService = gowaService;
        WhatsApp = new WhatsAppViewModel(this, gowaService);
        _discordService = discordService;
        Discord = new DiscordViewModel(this, discordService.OpenDiscord);
        _weatherService = weatherService;
        _pomodoroService = pomodoroService;

        _settings = initialSettings ?? SettingsService.Load();
        _hardwareService.SetGpuSensorsEnabled(_settings.EnableGpuHardwareSensors);
        RefreshPerformanceMode();
        MochiDock.Core.DateDisplay.Set(MochiDock.Core.DateDisplay.Parse(_settings.DateFormat));
        Controls.MascotControl.CurrentBadgeStyle = MochiDock.Core.MascotBadge.ParseStyle(_settings.MascotBadgeStyle);
        Controls.MascotControl.CurrentShowCatMouth = _settings.ShowCatMouth;
        Controls.MascotControl.CurrentMascotMouths = _settings.MascotMouths;
        Controls.MascotControl.CalmTransitions = _settings.CalmMascotTransitions;
        Controls.MascotControl.AudioReactiveMusic = _settings.AudioReactiveMascot;
        Controls.MascotControl.AudioPeakReader = () => !_wasGaming && _audioService.TryGetPeakLevel(out var peak) ? peak : null;
        _aiUsageService = new AiUsageService { HiddenProviders = _settings.HiddenAiProviders ?? new() };
        _aiUsageService.AlertsEnabled = _settings.EnableAiUsageAlerts;
        _aiUsageService.LowUsageDetected += OnAiLowUsage;
        _aiUsageService.QuotaResetDetected += OnAiQuotaReset;
        _aiAgentActivityService.SessionsChanged += OnAiAgentSessionsChanged;
        _aiAgentActivityService.TransitionsDetected += OnAiAgentTransitions;
        SyncAiAgentActivityService();
        SoundService.Enabled = _settings.EnableSounds;
        SoundService.Volume = _settings.NotificationVolume;
        InitAppVolumeGuard();

        _weatherPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(20)
        };
        _weatherPollTimer.Tick += async (s, e) =>
        {
            try { await PollWeatherAsync(); }
            catch (Exception ex) { AppLog.Warn("Weather", ex); }
        };
        _weatherPollTimer.Start();
        _ = PollWeatherAsync();

        _idleTypewriterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        _idleTypewriterTimer.Tick += (s, e) => OnTypewriterTick();
        // _idleTypewriterTimer.Start(); -- Self-talking typewriter engine disabled to keep clean resting clock

        _inactivitySleepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        // Resting and sleeping follow real keyboard and mouse idle time, not only the pointer on the dock (UpdateRestingFace).
        _inactivitySleepTimer.Tick += (s, e) => UpdateRestingFace(_wasGaming);
        _inactivitySleepTimer.Start();

        InitPomodoroAndPersistedState();

        _prayerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _prayerTimer.Tick += (s, e) => UpdatePrayerSchedule();
        _prayerTimer.Start();
        _ = UpdatePrayerLocationAndScheduleAsync();

        InitMessagingAndNotifications();
        InitGameSessions();
        InitPlaytime();
        // Started in the morning: a few sleepy seconds, once the startup work is done.
        if (MochiDock.Core.MascotTriggers.WakingOnStart(DateTime.Now)) App.Current.Dispatcher.BeginInvoke(new Action(ShowWakingMoment), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        MascotControl.AnyMochiPetted += OnMochiPetted;

        _prayerArrivalTimer.Tick += (_, _) => { _prayerArrivalTimer.Stop(); _prayerArrivalUntil = default; NotifyPrayerArrival(); };
        _hardwareNoticeTimer.Tick+=(_,_)=>{_hardwareNoticeTimer.Stop();ClearCapsuleNotice();NotifyHardwareNotice();};
        _autoCollapseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _autoCollapseTimer.Tick += (s, e) =>
        {
            if(!_isPinned && (IsDockInteractionActive?.Invoke()??false)){IsAutoCollapseDeferred=true;_autoCollapseTimer.Stop();return;}
            if (!_isPinned)
            {
                IsExpanded = false;
                _autoCollapseTimer.Stop();
            }
        };

        _hardwarePollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _hardwarePollTimer.Tick += OnHardwarePollTick;
        _hardwarePollTimer.Start();
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                if(!value)IsAutoCollapseDeferred=false;
                OnPropertyChanged();
                if (!value)
                {
                    OnPropertyChanged(nameof(CompactCapsuleText));
                    OnPropertyChanged(nameof(IsRestingClockPill));
                }
                SyncMediaTimeline();
                UpdateActivityFace();
                RefreshHistoryCharts(force: true);
                if (!_isExpanded && !_isPinned)
                {
                    _autoCollapseTimer.Stop();
                }
                if (!_isExpanded && Updates.HasPendingNotice)
                {
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Background,
                        new Action(OnDockCollapsedForUpdateNotice));
                }
            }
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned != value)
            {
                _isPinned = value;
                UpdateSettings(x => x.IsExpandedPinned = value);

                OnPropertyChanged();
                OnPropertyChanged(nameof(PinButtonBackground));
                OnPropertyChanged(nameof(PinButtonForeground));
                OnPropertyChanged(nameof(PinToolTip));
            }
        }
    }

    public string PinButtonBackground => _isPinned ? "#0A84FF" : "#25252A";
    public string PinButtonForeground => _isPinned ? "#FFFFFF" : "#E0E0E6";
    public string PinToolTip => _isPinned ? "Unpin Island" : "Pin Island Open";


    public bool ShowTodayTab { get=>_settings.ShowTodayTab; set { UpdateSettings(x => x.ShowTodayTab = value); OnPropertyChanged(); if(!value&&ActiveCardType==IslandCardType.Today) ActiveCardType=IslandCardType.Media; } }
    public bool ShowJapanHolidays { get => _settings.ShowJapanHolidays; set { UpdateSettings(x => x.ShowJapanHolidays = value); OnPropertyChanged(); RefreshCountdowns(); } }
    public bool DownloadAudioFormat { get => _settings.DownloadAudioFormat; set { if (_settings.DownloadAudioFormat == value) return; UpdateSettings(x => x.DownloadAudioFormat = value); OnPropertyChanged(); } }
    public string DownloadDirectory
    {
        get => _settings.DownloadDirectory ?? "";
        set
        {
            string normalized = value?.Trim() ?? "";
            if (string.Equals(_settings.DownloadDirectory ?? "", normalized, StringComparison.Ordinal)) return;
            UpdateSettings(x => x.DownloadDirectory = normalized);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DownloadDirectoryDisplay));
            OnPropertyChanged(nameof(HasCustomDownloadDirectory));
        }
    }
    public string DownloadDirectoryDisplay =>
        string.IsNullOrWhiteSpace(DownloadDirectory) ? @"%LocalAppData%\MochiDock\PairedDrop" : DownloadDirectory;
    public bool HasCustomDownloadDirectory => !string.IsNullOrWhiteSpace(DownloadDirectory);
    public bool WeekStartsOnMonday { get => _settings.WeekStartsOnMonday; set { UpdateSettings(x => x.WeekStartsOnMonday = value); OnPropertyChanged(); } }
    public bool ShowIndonesiaHolidays { get => _settings.ShowIndonesiaHolidays; set { UpdateSettings(x => x.ShowIndonesiaHolidays = value); OnPropertyChanged(); RefreshCountdowns(); } }
    public string PrimaryHolidayCountry
    {
        get => MochiDock.Core.HolidayEngine.NormalizePrimaryCountry(_settings.PrimaryHolidayCountry);
        set
        {
            string norm = MochiDock.Core.HolidayEngine.NormalizePrimaryCountry(value);
            if (string.Equals(MochiDock.Core.HolidayEngine.NormalizePrimaryCountry(_settings.PrimaryHolidayCountry), norm, StringComparison.Ordinal)) return;
            UpdateSettings(x => x.PrimaryHolidayCountry = norm);
            OnPropertyChanged();
            RefreshCountdowns();
        }
    }
    public string SecondClockCity { get => _settings.SecondClockCity; set { if (_settings.SecondClockCity == value) return; UpdateSettings(x => x.SecondClockCity = value); OnPropertyChanged(); } }
    public bool CountJointLeaveAsDayOff { get => _settings.CountJointLeaveAsDayOff; set { if (_settings.CountJointLeaveAsDayOff == value) return; UpdateSettings(x => x.CountJointLeaveAsDayOff = value); OnPropertyChanged(); RefreshCountdowns(); } }

    /// <summary>Keeps the holiday dates current; null in tests that do not need it.</summary>
    public HolidayUpdateService? HolidayUpdates { get; private set; }
    /// <summary>Changes when the holiday list was replaced, so the calendar redraws.</summary>
    public DateOnly HolidayListDate => MochiDock.Core.HolidayEngine.Data.Updated;
    public void ConfigureHolidays(HolidayUpdateService service)
    {
        HolidayUpdates = service;
        service.LoadSaved();
        RefreshCountdowns();
        service.Changed += () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => { if (service.IsChecking) return; OnPropertyChanged(nameof(HolidayListDate)); RefreshCountdowns(); });
        service.Start(() => _settings.ShowJapanHolidays || _settings.ShowIndonesiaHolidays);
    }
    public bool HideInFullscreen { get=>_settings.HideInFullscreen; set { UpdateSettings(x => x.HideInFullscreen = value); OnPropertyChanged(); } }
    public bool EnablePowerAlerts { get=>_settings.EnablePowerAlerts; set { if(_settings.EnablePowerAlerts==value) return; UpdateSettings(x => x.EnablePowerAlerts = value); OnPropertyChanged(); } }

    // Charger / low-battery notices: the policy decides when, this gate decides whether the capsule may show one right now.
    private readonly MochiDock.Core.PowerNoticePolicy _powerPolicy=new();
    public event Action<MochiDock.Core.PowerNoticeKind,int>? PowerNoticeRequested;
    public void OnPowerState(MochiDock.Core.PowerState? state)
    {
        RefreshPerformanceMode();
        if(state is not {} s) return;
        Battery.UpdateSystemPower(s);
        _mascotBatteryLow = MochiDock.Core.MascotTriggers.BatteryLow(s, _mascotBatteryLow);
        RefreshMascotMood();
        var kind=_powerPolicy.Evaluate(s,DateTimeOffset.UtcNow);
        if(kind==MochiDock.Core.PowerNoticeKind.None||!CanShowPowerNotice()) return;
        PowerNoticeRequested?.Invoke(kind,s.Percent);
        string powerSpeech = kind switch
        {
            MochiDock.Core.PowerNoticeKind.PluggedIn => $"Charger connected · {s.Percent}%",
            MochiDock.Core.PowerNoticeKind.Unplugged => $"On battery · {s.Percent}%",
            MochiDock.Core.PowerNoticeKind.LowBattery => $"Battery low · {s.Percent}%",
            MochiDock.Core.PowerNoticeKind.CriticalBattery => $"Battery critical · {s.Percent}%",
            _ => "",
        };
        RaiseCompanionSpeech(powerSpeech, 5000);
    }
    private bool CanShowPowerNotice()=>EnablePowerAlerts&&!_hardwarePresentationSuppressed&&!_isWorkstationLocked&&_displayAwake&&!_wasGaming&&!IsNotificationInMainPill&&!IsPrayerArrivalVisible&&!IsPrayerReminderVisible&&ShouldShowNotification("Power");

    public bool EnableHardwareAlerts { get=>_settings.EnableHardwareAlerts; set { UpdateSettings(x => x.EnableHardwareAlerts = value, SettingsApply.HardwareAlerts); OnPropertyChanged();_hardwareNoticeUntil=default;NotifyHardwareNotice(); } }
    public bool EnableGpuHardwareSensors { get=>_settings.EnableGpuHardwareSensors; set { if(_settings.EnableGpuHardwareSensors==value) return; UpdateSettings(x => x.EnableGpuHardwareSensors = value); _hardwareService.SetGpuSensorsEnabled(value); OnPropertyChanged(); } }
    private bool _displayAwake=true;
    private long _hardwareSampleSeq;
    private long _appliedHardwareSampleSeq;

    public void StopHardwareCapture(){_connection?.Dispose();EndPlaytimeSession();EndGameProfile();_lol.Stop();StopPubgFetch();var ended = _hardwareService.EndGameCapture();if(ended != null) OnGameSessionEnded(ended);_hardwareService.Dispose();}
    public void SetDisplayAwake(bool awake){Fx?.Configure(ShowFxRatesTab,_isWorkstationLocked||!awake);if(!awake){_hardwareNoticeUntil=default;_hardwareAlerts.ResetContinuity();NotifyHardwareNotice();DismissPrayerArrival();}_displayAwake=awake;ApplyConnectionMonitor();Battery.ApplyConfiguration();Taskbar.ApplySampler();_hardwareService.ResetSamplingBaseline();if(!awake){var ended = _hardwareService.EndGameCapture();if(ended != null) App.BeginOnUI(() => OnGameSessionEnded(ended));}}
    public bool IsBatteryModuleActive => ActiveSystemModule=="Battery";
    public FxRatesService? Fx {get;private set;}
    public void ConfigureFx(FxRatesService service){Fx=service;service.Changed+=()=>App.BeginOnUI(CheckFxAlerts);OnPropertyChanged(nameof(Fx));}
    /// <summary>The FX card's three pairs as saved (always normalized).</summary>
    public string[] FxPairs=>MochiDock.Core.FxPairPolicy.Normalize(_settings.FxPairs);
    /// <summary>Saves the FX card's pairs (normalized to three valid, distinct ones), applies them to the FX service and notifies the settings pages. Call on the UI thread.</summary>
    public void SetFxPairs(IEnumerable<string>? pairs)
    {
        var normalized=MochiDock.Core.FxPairPolicy.Normalize(pairs);
        UpdateSettings(s=>{s.FxPairs=normalized.ToList();s.FxAlerts=MochiDock.Core.FxAlerts.Clean(s.FxAlerts,normalized);});
        Fx?.SetPairs(normalized);
        OnPropertyChanged(nameof(FxPairs));
    }
    /// <summary>Read-only calendar feed behind the Today agenda (null until the app wires it up).</summary>
    public CalendarFeedService? CalendarFeed {get;private set;}
    public void ConfigureCalendar(CalendarFeedService service){SetReminderCalendar(service);OnPropertyChanged(nameof(CalendarFeed));ApplyReminderSettings();ApplyAutoQuietSettings();}
    public bool ShowFxRatesTab {get=>_settings.ShowFxRatesTab;set{UpdateSettings(x => x.ShowFxRatesTab = value);OnPropertyChanged();Fx?.Configure(value,_isWorkstationLocked||!_displayAwake);if(!value&&ActiveCardType==IslandCardType.FxRates)ActiveCardType=IslandCardType.Media;}}
    public bool IsFxRatesActive=>ActiveCardType==IslandCardType.FxRates;
    public bool IsTodayActive => ActiveCardType==IslandCardType.Today;
    public bool IsMediaActive => _activeCardType == IslandCardType.Media;
    public bool IsWhatsAppActive => _activeCardType == IslandCardType.WhatsApp;
    public bool IsEmailActive => _activeCardType == IslandCardType.Email;
    public bool IsDiscordActive => _activeCardType == IslandCardType.Discord;
    public bool IsSettingsActive => _activeCardType == IslandCardType.Settings;
    public bool IsHardwareActive => _activeCardType == IslandCardType.Hardware;
    public bool IsSummaryActive => _activeCardType == IslandCardType.Summary;
    public bool IsWeatherActive => _activeCardType == IslandCardType.Weather;
    public bool IsPomodoroActive => _activeCardType == IslandCardType.Pomodoro;
    public bool IsPrayerActive => _activeCardType == IslandCardType.Prayer;
    public bool IsFileShelfActive => _activeCardType == IslandCardType.FileShelf;
    public bool IsClipboardActive => _activeCardType == IslandCardType.Clipboard;
    public bool IsAiUsageActive => _activeCardType == IslandCardType.AiUsage;
    public bool IsScriptActive => _activeCardType == IslandCardType.Script;
    public bool IsDownloadsActive => _activeCardType == IslandCardType.Downloads;
    public bool IsCountdownsActive => _activeCardType == IslandCardType.Countdowns;
    public bool IsWeekActive => _activeCardType == IslandCardType.Week;
    public bool IsRoomActive => _activeCardType == IslandCardType.Room;
    public bool IsGamesActive => _activeCardType == IslandCardType.Games;
    public bool IsQuickControlsActive => _activeCardType == IslandCardType.QuickControls;

    public bool AiUsageAlertsEnabled
    {
        get => _settings.EnableAiUsageAlerts;
        set { _aiUsageService.AlertsEnabled = value; UpdateSettings(x => x.EnableAiUsageAlerts = value); SyncAiAgentActivityService(); OnPropertyChanged(); }
    }

    public bool IsAiProviderEnabled(string id) =>
        !(_settings.HiddenAiProviders ?? new()).Contains(id, StringComparer.OrdinalIgnoreCase);

    public void SetAiProviderEnabled(string id, bool enabled)
    {
        UpdateSettings(x =>
        {
            var hidden = x.HiddenAiProviders ??= new();
            hidden.RemoveAll(p => string.Equals(p, id, StringComparison.OrdinalIgnoreCase));
            if (!enabled) hidden.Add(id);
            _aiUsageService.HiddenProviders = hidden;
        });
        _ = _aiUsageService.RefreshAllAsync(force: false);
    }

    // Low-usage notice: reuses the capsule notice slot of the hardware alerts, but opens the AI tab and does not need hardware alerts on.
    private void OnAiLowUsage(MochiDock.Core.AiUsageAlertReading reading)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(() =>
        {
            if (!_settings.EnableAiUsageAlerts || _hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
                IsNotificationInMainPill || IsPrayerReminderVisible || !ShouldShowNotification("Hardware")) return;
            ShowTwoLineNotice(CapsuleNoticeKind.AiUsage, $"{reading.ProviderName} {MochiDock.Core.AiUsageParsing.FormatLeftPercent(reading.LeftPercent)} left", $"{reading.WindowLabel} limit", provider: reading.ProviderId);
            NotifyHardwareNotice();
        });
    }

    private readonly Services.AiAgentActivityService _aiAgentActivityService = new();
    public Services.AiAgentActivityService AiAgentActivityService => _aiAgentActivityService;
    /// <summary>For the dot in the capsule, so false while another indicator style is chosen.</summary>
    public bool IsAiAgentWorking => _anyAgentWorking && AgentIndicatorStyle == MochiDock.Core.AgentIndicatorStyle.Dot;
    public bool IsAiAgentWaiting => _anyAgentWaiting && AgentIndicatorStyle == MochiDock.Core.AgentIndicatorStyle.Dot;
    private bool _anyAgentWorking, _anyAgentWaiting;
    public string AiAgentStatusText { get; private set; } = "";

    private void OnAiAgentSessionsChanged(IReadOnlyList<MochiDock.Core.AiAgentSession> sessions)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(() =>
        {
            _anyAgentWaiting = sessions.Any(s => s.State == MochiDock.Core.AiAgentState.WaitingForInput);
            _anyAgentWorking = sessions.Any(s => s.IsWorking);
            var primary = sessions.FirstOrDefault(s => s.State == MochiDock.Core.AiAgentState.WaitingForInput)
                ?? sessions.FirstOrDefault(s => s.State == MochiDock.Core.AiAgentState.Working)
                ?? sessions.FirstOrDefault(s => s.IsWorking);
            AiAgentStatusText = primary is null ? "" : $"{primary.ProviderName}: {primary.Detail}";
            OnPropertyChanged(nameof(AiAgentStatusText));
            _recentAgents.Follow(sessions);
            ShowAgentSessions(sessions);
            DropAnsweredAgentNotice(sessions);
        });
    }

    // What the agent notice on screen tells; empty while another notice, or none, is there.
    private IReadOnlyList<MochiDock.Core.AiAgentTransition> _agentNews = [];

    // "Needs you" has no more to say once the question was answered.
    private void DropAnsweredAgentNotice(IReadOnlyList<MochiDock.Core.AiAgentSession> sessions)
    {
        if (_agentNews.Count == 0 || !IsHardwareNoticeVisible || _noticeTone != MochiDock.Core.NoticeTone.Attention) return;
        var asked = _agentNews.Where(t => t.Kind == MochiDock.Core.AiAgentTransitionKind.NeedsInput).ToList();
        if (asked.Count == 0 || sessions.Any(s => s.State == MochiDock.Core.AiAgentState.WaitingForInput && asked.Any(t => t.Session.SessionId == s.SessionId))) return;
        ClearCapsuleNotice();
        NotifyHardwareNotice();
    }

    private void OnAiAgentTransitions(IReadOnlyList<MochiDock.Core.AiAgentTransition> transitions)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(() =>
        {
            _recentAgents.Note(transitions, DateTimeOffset.UtcNow);
            if (transitions.Any(t => t.Kind != MochiDock.Core.AiAgentTransitionKind.NeedsInput))
                _ = _aiUsageService.RefreshAllAsync(force: false);
            if (!_settings.EnableAiUsageAlerts || _hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
                IsNotificationInMainPill || IsPrayerReminderVisible || !ShouldShowNotification("Hardware")) return;
            ShowAgentNews(transitions);
        });
    }

    // Agents that end while the notice about others is still there join it: "2 agents finished".
    private void ShowAgentNews(IReadOnlyList<MochiDock.Core.AiAgentTransition> transitions)
    {
        if (IsAgentsBubbleVisible)
        {
            // The bubble keeps saying who needs the user. The desktop companion still says it once, unless it shows the bubble too.
            var asks = transitions.Where(t => t.Kind == MochiDock.Core.AiAgentTransitionKind.NeedsInput).ToList();
            if (!IsAgentsBubbleOnCompanionVisible && MochiDock.Core.AiAgentNotices.Build(asks) is { } ask) RaiseCompanionSpeech(ask.Title, 6000);
            transitions = MochiDock.Core.AgentsBubble.NotToldByBubble(transitions, bubbleVisible: true);
        }
        var news = (IsHardwareNoticeVisible ? _agentNews : []).Concat(transitions.Where(MochiDock.Core.AiAgentNotices.IsWorthTelling)).ToList();
        if (!transitions.Any(MochiDock.Core.AiAgentNotices.IsWorthTelling) || MochiDock.Core.AiAgentNotices.Build(news) is not { } notice) return;
        ShowTwoLineNotice(CapsuleNoticeKind.AiUsage, notice.Title, notice.Detail, notice.Seconds, notice.Tone, provider: notice.ProviderId);
        _noticeToolTip = notice.ToolTip;
        _agentNews = news;
        NotifyHardwareNotice();
    }

    private void OnAiQuotaReset(MochiDock.Core.AiUsageResetEvent reset)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        dispatcher.BeginInvoke(() =>
        {
            if (!_settings.EnableAiUsageAlerts || _hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
                IsNotificationInMainPill || IsPrayerReminderVisible || !ShouldShowNotification("Hardware")) return;
            ShowTwoLineNotice(CapsuleNoticeKind.AiUsage, $"{reset.ProviderName} is full again", $"{reset.WindowLabel} limit reset", tone: MochiDock.Core.NoticeTone.Good, provider: reset.ProviderId);
            NotifyHardwareNotice();
        });
    }

    public bool ShowAiUsageTab { get => _settings.ShowAiUsageTab; set { UpdateSettings(x => x.ShowAiUsageTab = value); SyncAiAgentActivityService(); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.AiUsage) ActiveCardType = IslandCardType.Media; } }
    public bool ShowScriptTab { get => _settings.ShowScriptTab; set { UpdateSettings(x => x.ShowScriptTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Script) ActiveCardType = IslandCardType.Media; } }
    public bool ShowDownloadsTab { get => _settings.ShowDownloadsTab; set { UpdateSettings(x => x.ShowDownloadsTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Downloads) ActiveCardType = IslandCardType.Media; } }
    public bool ShowCountdownsTab { get => _settings.ShowCountdownsTab; set { UpdateSettings(x => x.ShowCountdownsTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Countdowns) ActiveCardType = IslandCardType.Media; } }
    public bool ShowWeekTab { get => _settings.ShowWeekTab; set { UpdateSettings(x => x.ShowWeekTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Week) ActiveCardType = IslandCardType.Media; } }
    public bool ShowGamesTab { get => _settings.ShowGamesTab; set { UpdateSettings(x => x.ShowGamesTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Games) ActiveCardType = IslandCardType.Media; } }
    public bool ShowQuickControlsTab { get => _settings.ShowQuickControlsTab; set { UpdateSettings(x => x.ShowQuickControlsTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.QuickControls) ActiveCardType = IslandCardType.Media; } }
    /// <summary>False hides the mascot everywhere in the island (the pill, the expanded header and the notice capsules).</summary>
    public bool ShowMascot { get => _settings.ShowMascot; set { UpdateSettings(x => x.ShowMascot = value, SettingsApply.CapsuleRefresh); OnPropertyChanged(); } }
    public bool ShowRoomTab { get => _settings.ShowRoomTab; set { UpdateSettings(x => x.ShowRoomTab = value); OnPropertyChanged(); if (!value && ActiveCardType == IslandCardType.Room) ActiveCardType = IslandCardType.Media; } }

    public double? IslandHorizontalRatio { get => _settings.IslandHorizontalRatio; set { UpdateSettings(x => x.IslandHorizontalRatio = value); OnPropertyChanged(); } }
    public bool ExcludeFromScreenCapture { get => _settings.ExcludeFromScreenCapture; set { UpdateSettings(x => x.ExcludeFromScreenCapture = value); OnPropertyChanged(); ExcludeFromScreenCaptureChanged?.Invoke(value); } }
    public event Action<bool>? ExcludeFromScreenCaptureChanged;
    private bool _isScreenCaptureExclusionUnavailable;
    public bool IsScreenCaptureExclusionUnavailable
    {
        get => _isScreenCaptureExclusionUnavailable;
        private set
        {
            if (_isScreenCaptureExclusionUnavailable == value) return;
            _isScreenCaptureExclusionUnavailable = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScreenCaptureExclusionStatus));
        }
    }
    public string ScreenCaptureExclusionStatus => IsScreenCaptureExclusionUnavailable
        ? "Screen capture exclusion could not be applied on this display/session."
        : "";
    public void ReportScreenCaptureAffinityResult(bool requested, bool applied) =>
        IsScreenCaptureExclusionUnavailable = requested && !applied;
    public int ScriptWpm { get => _settings.ScriptWpm; set { UpdateSettings(x => x.ScriptWpm = value); OnPropertyChanged(); } }

    public ObservableCollection<TodoTaskItem> Tasks => _tasksService.Tasks;
    public ObservableCollection<ShelfFileItem> ShelfFiles => _fileShelfService.ShelfFiles;
    public ObservableCollection<ClipboardHistoryItem> ClipboardHistory => _clipboardService.History;
    public string DropServerUrl => _fileShelfService.DropUrl;
    public string PhoneDropStatus => _fileShelfService.Status;
    public bool IsPhoneDropRunning => _fileShelfService.IsRunning;
    public string[] PhoneDropAddresses => FileShelfService.GetAddresses();
    public string PhoneDropAddress { get => _fileShelfService.LocalIpAddress; set { _fileShelfService.LocalIpAddress = value; OnPropertyChanged(); } }
    private DropProposal? _dropProposal;
    public bool HasDropProposal => _dropProposal != null;
    public string DropProposalText => _dropProposal == null ? "" : string.Join("\n", _dropProposal.Files.Select(f => $"{f.Name} — {f.Size:N0} bytes"));
    public void AnswerDropProposal(bool approve)
    {
        if (_dropProposal != null) _fileShelfService.Answer(_dropProposal.Id, approve);
        _dropProposal = null;
        OnPropertyChanged(nameof(HasDropProposal)); OnPropertyChanged(nameof(DropProposalText));
    }
    public ClipboardService ClipboardServiceInstance => _clipboardService;

    // ───────────── Feature tab order & visibility toggles ─────────────
    public IReadOnlyList<MochiDock.Core.HeaderTabId> HeaderTabOrder =>
        MochiDock.Core.HeaderTabOrder.NormalizeOrder(_settings?.HeaderTabOrder);

    public bool IsCustomHeaderTabOrder =>
        !MochiDock.Core.HeaderTabOrder.IsDefaultOrder(HeaderTabOrder);

    public void MoveHeaderTab(MochiDock.Core.HeaderTabId tab, int delta) =>
        ApplyHeaderTabOrder(MochiDock.Core.HeaderTabOrder.Move(HeaderTabOrder, tab, delta));

    public void MoveHeaderTabTo(MochiDock.Core.HeaderTabId tab, int targetIndex) =>
        ApplyHeaderTabOrder(MochiDock.Core.HeaderTabOrder.MoveTo(HeaderTabOrder, tab, targetIndex));

    public void ResetHeaderTabOrder() =>
        ApplyHeaderTabOrder(MochiDock.Core.HeaderTabOrder.DefaultOrder);

    private void ApplyHeaderTabOrder(IReadOnlyList<MochiDock.Core.HeaderTabId> next)
    {
        if (_settings == null) return;
        var current = HeaderTabOrder;
        if (next.SequenceEqual(current)) return;
        UpdateSettings(x => x.HeaderTabOrder = next.Select(t => t.ToString()).ToList());
        OnPropertyChanged(nameof(HeaderTabOrder));
        OnPropertyChanged(nameof(IsCustomHeaderTabOrder));
    }

    public bool ShowStatsTab
    {
        get => _settings?.ShowStatsTab ?? true;
        set
        {
            if (_settings != null && _settings.ShowStatsTab != value)
            {
                UpdateSettings(x => x.ShowStatsTab = value);
                OnPropertyChanged();
                if (!value && ActiveCardType == IslandCardType.Hardware) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool ShowWeatherTab
    {
        get => _settings?.ShowWeatherTab ?? true;
        set
        {
            if (_settings != null && _settings.ShowWeatherTab != value)
            {
                UpdateSettings(x => x.ShowWeatherTab = value);
                OnPropertyChanged();
                if (!value && ActiveCardType == IslandCardType.Weather) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool ShowPomodoroTab
    {
        get => _settings?.ShowPomodoroTab ?? true;
        set
        {
            if (_settings != null && _settings.ShowPomodoroTab != value)
            {
                UpdateSettings(x => x.ShowPomodoroTab = value);
                OnPropertyChanged();
                if (!value && ActiveCardType == IslandCardType.Pomodoro) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool ShowFileShelfTab
    {
        get => _settings?.ShowFileShelfTab ?? true;
        set
        {
            if (_settings != null && _settings.ShowFileShelfTab != value)
            {
                UpdateSettings(x => x.ShowFileShelfTab = value);
                OnPropertyChanged();
                if (!value && ActiveCardType == IslandCardType.FileShelf) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool ShowClipboardTab
    {
        get => _settings?.ShowClipboardTab ?? false;
        set
        {
            if (_settings != null && _settings.ShowClipboardTab != value)
            {
                UpdateSettings(x => x.ShowClipboardTab = value);
                _clipboardService.SetEnabled(value);
                OnPropertyChanged();
                if (!value && ActiveCardType == IslandCardType.Clipboard) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool PersistPinnedClipboard
    {
        get => _settings?.PersistPinnedClipboard ?? false;
        set
        {
            if (_settings != null && _settings.PersistPinnedClipboard != value)
            {
                UpdateSettings(x => x.PersistPinnedClipboard = value);
                _clipboardService.SetPersistPinned(value);
                OnPropertyChanged();
            }
        }
    }

    public bool KeepClipboardImages
    {
        get => _settings?.KeepClipboardImages ?? false;
        set
        {
            if (_settings == null || _settings.KeepClipboardImages == value) return;
            UpdateSettings(x => x.KeepClipboardImages = value, SettingsApply.None);
            _clipboardService.SetKeepImages(value);
            OnPropertyChanged();
        }
    }

    public bool AutoSettleNotifications
    {
        get => _settings?.AutoSettleNotifications ?? true;
        set
        {
            if (_settings == null || _settings.AutoSettleNotifications == value) return;
            UpdateSettings(x => x.AutoSettleNotifications = value, SettingsApply.CapsuleRefresh);
            OnPropertyChanged();
            RaiseCapsuleStateChanged();
        }
    }

    public bool EnableSounds
    {
        get => _settings?.EnableSounds ?? true;
        set
        {
            if (_settings == null || _settings.EnableSounds == value) return;
            SoundService.Enabled = value;
            UpdateSettings(x => x.EnableSounds = value);
            OnPropertyChanged();
        }
    }

    public int NotificationVolume
    {
        get => _settings?.NotificationVolume ?? 100;
        set
        {
            int percent = Math.Clamp(value, 0, 100);
            if (_settings == null || _settings.NotificationVolume == percent) return;
            SoundService.Volume = percent;
            UpdateSettings(x => x.NotificationVolume = percent);
            OnPropertyChanged();
        }
    }

    public HardwareStats HardwareStats
    {
        get => _hardwareStats;
        set
        {
            _hardwareStats = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GamesChipText));
            OnPropertyChanged(nameof(GamesChipToolTip));
            if (IsStatsShownInCapsule)
            {
                OnPropertyChanged(nameof(CompactCapsuleText));
                OnPropertyChanged(nameof(CompactCapsuleIconType));
            }
        }
    }

    // Multitasking Activity Tracking
    public bool HasActiveWhatsApp => WhatsApp.HasCurrent;
    public bool HasActiveEmail => CurrentEmail != null;
    public bool HasActiveDiscord => CurrentDiscord != null;
    public bool HasActiveMedia => _currentMedia.IsPlaying;
    public bool IsAudioWaveformVisible => !IsMinimalDotActive && !IsHardwareNoticeVisible && !IsPrayerReminderVisible && !IsPrayerArrivalVisible && _currentMedia.IsPlaying && !_wasGaming;
    public bool IsStatsShownInCapsule => _isStatsPinnedToCapsule || _wasGaming;

    private bool _isMediaMixerOpen;
    public bool IsMediaMixerOpen
    {
        get => _isMediaMixerOpen;
        set { if (_isMediaMixerOpen != value) { _isMediaMixerOpen = value; OnPropertyChanged(); } }
    }

    private int _mediaMixerSessionCount;
    public int MediaMixerSessionCount
    {
        get => _mediaMixerSessionCount;
        set { if (_mediaMixerSessionCount != value) { _mediaMixerSessionCount = value; OnPropertyChanged(); } }
    }

    public bool IsGamingSessionActive => _wasGaming;

    /// <summary>Set by DashboardBridge while a dashboard client is connected, so hardware readings keep coming with the Stats card closed.</summary>
    public bool HasExternalStatsConsumer { get; set; }
    public bool IsCompactMarqueeEnabled => HasActiveMedia || IsNotificationInMainPill || IsMeetingInMainPill;

    private bool _isStatsPinnedToCapsule;
    public bool IsStatsPinnedToCapsule
    {
        get => _isStatsPinnedToCapsule;
        set
        {
            if (_isStatsPinnedToCapsule != value)
            {
                _isStatsPinnedToCapsule = value;
                UpdateSettings(x => x.IsStatsPinnedToCapsule = value);

                OnPropertyChanged();
                OnPropertyChanged(nameof(IsStatsShownInCapsule));
                OnPropertyChanged(nameof(IsCompactMarqueeEnabled));
                OnPropertyChanged(nameof(CompactCapsuleText));
                OnPropertyChanged(nameof(CompactCapsuleIconType));
                OnPropertyChanged(nameof(IsCompactTextVisible));
                OnPropertyChanged(nameof(HasCompanionBubble));
                OnPropertyChanged(nameof(HasMultipleActivities));
                OnPropertyChanged(nameof(HasSingleNotification));
                OnPropertyChanged(nameof(GamesChipText));
                OnPropertyChanged(nameof(GamesChipToolTip));
            }
        }
    }

    /// <summary>The face Mochi shows. Setting it asks for a mood; <see cref="MochiDock.Core.MascotMoodPolicy"/> decides what is shown.</summary>
    public MascotMood MascotMood
    {
        get => _mascotMood;
        set
        {
            _baseMood = value;
            RefreshMascotMood();
        }
    }

    /// <summary>Works out the face from the requested mood and the ambient inputs, and raises a change when it differs.</summary>
    public void RefreshMascotMood()
    {
        var mood = MochiDock.Core.MascotMoodPolicy.Choose(new MochiDock.Core.MascotInputs(
            _baseMood, _settings?.ExpressiveMochi ?? true, _mascotOverdue, _mascotGpuHot || _mascotSustainedHot, _mascotOverloaded, _mascotBatteryLow, _mascotWeather, _mascotPetted, _isWorkstationLocked || !_displayAwake, _mascotActivity, _mascotDay));
        if (_mascotMood == mood) return;
        _mascotMood = mood;
        OnPropertyChanged(nameof(MascotMood));
    }

    private readonly DispatcherTimer? _clockTimer;
    public void StopPresentationTimers(){_appVolumeGuard?.Dispose();_scenes?.Dispose();_clockTimer?.Stop();_quickTimerTick?.Stop();StopSleepTimers();StopAutoQuiet();Taskbar.Stop();_aiUsageService.Dispose();_aiAgentActivityService.Dispose();_hardwareNoticeTimer.Stop();StopAgendaReminders();StopStatsHistory();_agentStepTimer?.Stop();_prayerArrivalTimer.Stop();_autoCollapseTimer.Stop();_hardwarePollTimer.Stop();}
    public bool IsAutoCollapseDeferred {get;set;}
    public bool IsEditingInDock {get;set;}
    public bool IsDraggingInDock {get;set;}
    public Func<bool>? IsDockInteractionActive {get;set;}
    public bool IsWorkstationLocked => _isWorkstationLocked;
    public bool IsDisplayAwake => _displayAwake;
    public event Action<string, int, bool>? CompanionSpeechRequested;

    public void RaiseCompanionSpeech(string? text, int durationMs = 6000, bool opensDock = false)
    {
        if (!_settings.EnableDesktopCompanion || !_settings.CompanionSpeechBubbles) return;
        if (_isWorkstationLocked || !_displayAwake || _wasGaming) return;
        string clean = MochiDock.Core.CompanionSpeech.Truncate(text);
        if (string.IsNullOrEmpty(clean)) return;
        CompanionSpeechRequested?.Invoke(clean, durationMs, opensDock);
    }

    public string DockVisibilityMode => MochiDock.Core.DockVisibilityPolicy.Normalize(_settings.DockVisibilityMode);

    public void ApplyDockVisibilityMode(string? mode)
    {
        var parsed = MochiDock.Core.DockVisibilityPolicy.Parse(mode);
        string normalized = parsed.ToString();
        UpdateSettings(x =>
        {
            x.DockVisibilityMode = normalized;
            if (parsed == MochiDock.Core.DockVisibilityMode.MascotOnly)
            {
                x.EnableDesktopCompanion = true;
                x.CompanionSpeechBubbles = true;
            }
        }, SettingsApply.Companion | SettingsApply.Reposition | SettingsApply.CapsuleRefresh);
        OnPropertyChanged(nameof(DockVisibilityMode));
        OnPropertyChanged(nameof(IsMinimalDotActive));
        RaiseCapsuleStateChanged();
    }

    public bool IsFirstRunWelcomeVisible => MochiDock.Core.OnboardingPolicy.ShouldShowFirstRunWelcome(_settings?.OnboardingDismissed ?? true);
    public void DismissFirstRunWelcome()
    {
        // Got it always hides the banner: if the flag is already set (an import or reload set it while the banner was showing),
        // only the save is skipped, never the notifications below, so the button can never look dead.
        if (!_settings.OnboardingDismissed) UpdateSettings(x => x.OnboardingDismissed = true, SettingsApply.None);
        if (_noticeKind == CapsuleNoticeKind.Welcome)
        {
            ClearCapsuleNotice();
            NotifyHardwareNotice();
        }
        OnPropertyChanged(nameof(IsFirstRunWelcomeVisible));Updates.OnWelcomeVisibilityChanged();
    }

    public void SetCapsuleScrollSpeed(double speed)
    {
        CapsuleScrollSpeed = Math.Clamp(speed, 10, 100);
        UpdateSettings(x => x.CapsuleScrollSpeed = CapsuleScrollSpeed);
    }

    /// <summary>The Mascot setting (Auto, Mochi, Kuro or Shiro): saves it and redraws every mascot.</summary>
    public void ApplyMascotChoice(string choice)
    {
        choice = MochiDock.Core.MascotChoice.Normalize(choice);
        UpdateSettings(x => x.Mascot = choice, SettingsApply.Theme);
    }

    /// <summary>The Mascot status badge style (Charm, Bubble, Sticker or Off): saves it and redraws every mascot.</summary>
    public void ApplyMascotBadgeStyle(string style)
    {
        style = MochiDock.Core.MascotBadge.NormalizeStyle(style);
        Controls.MascotControl.CurrentBadgeStyle = MochiDock.Core.MascotBadge.ParseStyle(style);
        UpdateSettings(x => x.MascotBadgeStyle = style, SettingsApply.None);
    }

    /// <summary>Shows or hides the tiny nose and :3 mouth on Kuro and Shiro, saving immediately.</summary>
    public void ApplyShowCatMouth(bool show)
    {
        Controls.MascotControl.CurrentShowCatMouth = show;
        UpdateSettings(x => x.ShowCatMouth = show, SettingsApply.None);
    }

    /// <summary>Shows or hides the mouth/nose/beak for one specific animal mascot, saving immediately.</summary>
    public void ApplyMascotMouth(MochiDock.Core.MascotKind kind, bool show)
    {
        string key = MochiDock.Core.MascotMouthPolicy.KeyFor(kind);
        if (string.IsNullOrEmpty(key)) return;
        UpdateSettings(x =>
        {
            x.MascotMouths ??= new(StringComparer.OrdinalIgnoreCase);
            x.MascotMouths[key] = show;
        }, SettingsApply.None);
        Controls.MascotControl.CurrentMascotMouths = _settings.MascotMouths;
    }

    public void ApplyCapsuleTheme(string theme)
    {
        theme = MochiDock.Core.ThemePolicy.Normalize(theme);
        Controls.MascotControl.CurrentChoice = _settings.Mascot;   // the mascot picker; ThemeService resolves Auto against the theme
        Controls.MascotControl.CurrentBadgeStyle = MochiDock.Core.MascotBadge.ParseStyle(_settings.MascotBadgeStyle);
        Controls.MascotControl.CurrentShowCatMouth = _settings.ShowCatMouth;
        Controls.MascotControl.CurrentMascotMouths = _settings.MascotMouths;
        Controls.MascotControl.CalmTransitions = _settings.CalmMascotTransitions;
        Controls.MascotControl.AudioReactiveMusic = _settings.AudioReactiveMascot;
        Controls.MascotControl.CurrentAccessory = WornAccessory ?? "";
        bool changed = !string.Equals(_settings.CapsuleTheme, theme, StringComparison.Ordinal);
        CapsuleTheme = theme;
        if (changed)
        {
            UpdateSettings(x => x.CapsuleTheme = theme, SettingsApply.None);
        }

        if (System.Windows.Application.Current?.MainWindow != null)
        {
            ThemeService.ApplyTheme(System.Windows.Application.Current.MainWindow, theme);
        }
        App.ApplySettingsWindowTheme(theme);
    }

    public void ToggleHardwareMode()
    {
        _hardwareService.IsGamingMode = !_hardwareService.IsGamingMode;
        UpdateSettings(x => x.IsHardwareGamingMode = _hardwareService.IsGamingMode);

        HardwareStats = _hardwareService.GetCurrentStats();
    }

    public string CurrentAudioDeviceName
    {
        get => _currentAudioDeviceName;
        set
        {
            if (_currentAudioDeviceName != value)
            {
                _currentAudioDeviceName = value;
                OnPropertyChanged();
            }
        }
    }

    public void RefreshAudioDeviceName()
    {
        try
        {
            var devices = _audioService.GetPlaybackDevices();
            var def = devices.FirstOrDefault(d => d.IsDefault);
            if (def != null)
            {
                CurrentAudioDeviceName = def.Name;
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("ViewModel", logEx); }
    }

    /// <summary>Every active playback device, the current default marked, for the audio output menu.</summary>
    public IReadOnlyList<AudioDeviceInfo> GetAudioDevices()
    {
        try { return _audioService.GetPlaybackDevices(); }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("ViewModel", logEx); return Array.Empty<AudioDeviceInfo>(); }
    }

    /// <summary>Makes the chosen device the default playback device.</summary>
    public void SelectAudioDevice(string deviceId)
    {
        try
        {
            var device = _audioService.GetPlaybackDevices().FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
            if (device != null && !device.IsDefault && _audioService.SetDefaultPlaybackDevice(device.Id)) CurrentAudioDeviceName = device.Name;
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("ViewModel", logEx); }
    }

    public void SwitchNextAudioDevice()
    {
        try
        {
            var devices = _audioService.GetPlaybackDevices();
            if (devices.Count <= 1) return;

            string? nextId = MochiDock.Core.AudioMixer.SelectNextCycleDevice(
                devices.Select(d => (d.Id, d.IsDefault)).ToList(),
                _settings.AudioCycleDeviceIds);
            if (string.IsNullOrEmpty(nextId)) return;

            var nextDevice = devices.FirstOrDefault(d => string.Equals(d.Id, nextId, StringComparison.OrdinalIgnoreCase));
            if (nextDevice != null && _audioService.SetDefaultPlaybackDevice(nextDevice.Id))
            {
                CurrentAudioDeviceName = nextDevice.Name;
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("ViewModel", logEx); }
    }

    public void AddTask(string input, int? explicitMinutes = null, DateTime? selectedDate = null) => _tasksService.AddTaskWithNaturalLanguage(input, explicitMinutes, selectedDate);
    public void EditTask(TodoTaskItem task, string input, int? explicitMinutes = null, DateTime? selectedDate = null)
    {
        if (_tasksService.UpdateTask(task, input, explicitMinutes, selectedDate))
        {
            UpdateOverdueMood();
            UpdateDayFace(force: true);
        }
    }
    public void SnoozeTask(TodoTaskItem task, MochiDock.Core.TaskSnoozePreset preset)
    {
        _tasksService.RescheduleTask(task, preset);
        SkipHeadsUp(task);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
    }
    public void SetTaskRepeat(TodoTaskItem task, MochiDock.Core.TaskRepeatRule? rule)
    {
        _tasksService.SetRepeat(task, rule);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
    }
    public void SetTaskRepeatEnd(TodoTaskItem task, DateTime? until) => _tasksService.SetRepeatEnd(task, until);
    public void SetTaskNote(TodoTaskItem task, string? note) => _tasksService.SetNote(task, note);
    public void SetTaskSteps(TodoTaskItem task, string? lines) => _tasksService.SetSteps(task, lines);
    public void ToggleTaskStep(TodoTaskItem task, int index) => _tasksService.ToggleStep(task, index);
    public void SkipTaskOccurrence(TodoTaskItem task)
    {
        _tasksService.SkipOccurrence(task);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
    }
    public void ToggleTask(TodoTaskItem task)
    {
        var completedAt = task.CompletedAt;
        if (!task.IsCompleted && task.Id == _focusTaskId)
        {
            CreditFocusTask();
            _focusTaskId = null;   // a running timer goes on without a task
        }
        _tasksService.ToggleTaskCompleted(task);
        RecordTaskToggled(task.IsCompleted, completedAt);
        UpdateOverdueMood();
        if (task.IsCompleted)
        {
            // The last task due today gets a 5-second cheer followed by a timed Proud checkmark celebration.
            if (TodaysTasksDone())
            {
                var cheer = TimeSpan.FromSeconds(5);
                ShowMoment(MascotMood.Cheering, cheer);
                StartProudCelebration(cheer);
            }
            else
            {
                ShowHappyMoment();
            }
        }
        UpdateDayFace(force: true);
    }
    public void DeleteTask(TodoTaskItem task)
    {
        _tasksService.DeleteTask(task);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
    }
    public int ClearFinishedTasks()
    {
        int count = _tasksService.ClearFinished();
        UpdateDayFace(force: true);
        return count;
    }
    /// <summary>Puts back the task just deleted, or the finished tasks just cleared.</summary>
    public void UndoTaskRemoval()
    {
        _tasksService.UndoRemoval();
        UpdateOverdueMood();
        UpdateDayFace(force: true);
    }

    public async Task<int> RestoreTasksAsync(BackupCopy copy)
    {
        int count = await BackupRestore.RestoreTasksAsync(copy, _tasksService);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
        return count;
    }

    private DateTime _finishedTasksDay;
    // Once per start and day, so choosing a period in Settings removes nothing on the spot.
    private void RemoveOldFinishedTasks()
    {
        if (_finishedTasksDay == DateTime.Today || CleanupWaitsForLink) return;
        _finishedTasksDay = DateTime.Today;
        _tasksService.RemoveOldFinished(_settings.RemoveFinishedTasksAfterDays, DateTime.Today);
    }

    public void AddShelfFiles(IReadOnlyList<string> paths)
    {
        foreach (string path in paths) _fileShelfService.AddFile(path);
        ShowShelfNotice(paths.Any(System.IO.Directory.Exists) ? "Folders cannot be added" : "");
    }
    public void ShowShelfNotice(string text) { ShelfNotice = text; OnPropertyChanged(nameof(ShelfNotice)); }
    /// <summary>Why something was not put on the shelf or dragged out, or empty.</summary>
    public string ShelfNotice { get; private set; } = "";
    private bool _isFileDragOver;
    /// <summary>Files from another program are held over the open dock.</summary>
    public bool IsFileDragOver
    {
        get => _isFileDragOver;
        set { if (_isFileDragOver == value) return; _isFileDragOver = value; OnPropertyChanged(); }
    }
    public void RemoveShelfFile(ShelfFileItem item) => _fileShelfService.RemoveFile(item);
    public void ShareShelfFile(ShelfFileItem item, bool share) => _fileShelfService.SetShared(item, share);
    public void ClearShelfFiles() => _fileShelfService.ClearShelf();
    public string PhoneDropState { get; private set; } = "Stopped";
    public bool CanStartPhoneDrop => PhoneDropState == "Stopped";
    public bool CanStopPhoneDrop => PhoneDropState is "Starting" or "Running" or "Faulted";
    private void SetDropState(string state)
    {
        PhoneDropState = state;
        OnPropertyChanged(nameof(PhoneDropState)); OnPropertyChanged(nameof(CanStartPhoneDrop));
        OnPropertyChanged(nameof(CanStopPhoneDrop)); OnPropertyChanged(nameof(IsPhoneDropRunning)); OnPropertyChanged(nameof(PhoneDropHelp));
        OnPropertyChanged(nameof(PhoneDropStatus)); OnPropertyChanged(nameof(DropServerUrl));
    }
    public async Task StartPhoneDropServerAsync()
    {
        if (!CanStartPhoneDrop) return;
        SetDropState("Starting");
        RefreshPhonePage();
        try { await _fileShelfService.StartServerAsync(); SetDropState("Running"); }
        catch { SetDropState("Faulted"); throw; }
    }
    // The page keeps its plain look when this fails; sending files matters more.
    private void RefreshPhonePage()
    {
        try { _fileShelfService.PageLook = PhoneDropLook.Create(CapsuleTheme); }
        catch (Exception ex) { AppLog.Warn("PhoneDrop", ex); }
    }
    public async Task StopPhoneDropServerAsync()
    {
        if (PhoneDropState == "Stopping") return;
        SetDropState("Stopping");
        try { await _fileShelfService.StopServerAsync(); SetDropState("Stopped"); }
        catch { SetDropState("Faulted"); throw; }
    }

    public void RecallClipboard(ClipboardHistoryItem item) => _clipboardService.CopyToClipboard(item);
    public void TogglePinClipboard(ClipboardHistoryItem item) => _clipboardService.TogglePin(item);
    public void NamePinnedClipboard(ClipboardHistoryItem item, string name) => _clipboardService.SetName(item, name);
    public void MovePinnedClipboard(ClipboardHistoryItem source, ClipboardHistoryItem target, bool insertAfter) =>
        _clipboardService.MovePinnedByRelativeTarget(source, target, insertAfter);
    public bool MovePinnedClipboardByOffset(ClipboardHistoryItem item, int delta)
    {
        int idx = _clipboardService.History.IndexOf(item);
        return idx >= 0 && _clipboardService.MovePinned(item, idx + delta);
    }
    public void ClearUnpinnedClipboard() => _clipboardService.ClearUnpinned();

    public void ShowHardware(bool rememberSelection = true)
    {
        if (rememberSelection) NavigateManually(IslandCardType.Hardware); else ActiveCardType = IslandCardType.Hardware;
        IsExpanded = true;
        _ = Task.Run(() =>
        {
            try
            {
                long seq = Interlocked.Increment(ref _hardwareSampleSeq);
                var fresh = _hardwareService.GetCurrentStats();
                App.BeginOnUI(() =>
                {
                    if (seq >= Interlocked.Read(ref _appliedHardwareSampleSeq))
                    {
                        Interlocked.Exchange(ref _appliedHardwareSampleSeq, seq);
                        HardwareStats = fresh;
                    }
                });
            }
            catch (Exception ex) { MochiDock.Services.AppLog.Warn("Hardware", ex); }
        });
    }

    public float AdjustMasterVolume(float delta) => _audioService.AdjustMasterVolume(delta);
    public float GetMasterVolume() => _audioService.GetMasterVolume();
    public bool IsMuted() => _audioService.IsMuted();

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        if (name == nameof(CompactCapsuleText))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPrimaryCapsuleReading)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRestingClockPill)));
        }
    }
}
