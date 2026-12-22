using System;
using System.Threading;
using System.Threading.Tasks;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private void InitPomodoroAndPersistedState()
    {
        ApplyFocusLengths();
        LoadTimers();
        StartMicrophone();
        _tasksService.TasksChanged += NotifyFocusTask;

        _pomodoroService.Tick += () =>
        {
            App.BeginOnUI(() =>
            {
                OnPropertyChanged(nameof(PomodoroTimeDisplay));
                OnPropertyChanged(nameof(PomodoroProgress));
                OnPropertyChanged(nameof(PomodoroPillText));
                OnPropertyChanged(nameof(CompactCapsuleText));
            });
        };

        _pomodoroService.StateChanged += () =>
        {
            App.BeginOnUI(() =>
            {
                OnPropertyChanged(nameof(PomodoroTimeDisplay));
                OnPropertyChanged(nameof(PomodoroProgress));
                OnPropertyChanged(nameof(PomodoroStateText));
                NotifyFocusTask();
                OnPropertyChanged(nameof(PomodoroPlayPauseIcon));
                OnPropertyChanged(nameof(PomodoroPlayPauseLabel));
                OnPropertyChanged(nameof(IsPomodoroInMainPill));
                OnPropertyChanged(nameof(PomodoroPillText));
                RaiseCapsuleStateChanged();
                if (_autoQuietTimer?.IsEnabled == true) UpdateAutoQuiet();
            });
        };

        _pomodoroService.Completed += (finishedState) =>
        {
            var length = _pomodoroService.TotalDuration;   // read now: the break below replaces it
            App.BeginOnUI(() =>
            {
                if (finishedState == PomodoroState.Working) FinishFocus(length);
                SoundService.PlayNotificationSound();
                MascotMood = MascotMood.Happy;
                ShowMoment(MascotMood.Cheering, TimeSpan.FromSeconds(5));
                ShowPomodoro(false);
            });
        };

        _snoozedUntil = _settings.SnoozeUntilTicks > DateTime.Now.Ticks ? new DateTime(_settings.SnoozeUntilTicks) : DateTime.MinValue;
        CapsuleTheme = _settings.CapsuleTheme;
        CapsuleScrollSpeed = _settings.CapsuleScrollSpeed;
        ApplyCapsuleTheme(_settings.CapsuleTheme);
        RefreshCountdowns();
        Taskbar.Start();

        _ = Task.Run(async () =>
        {
            await Task.Delay(2000);
            await _gowaService.CheckConnectionAsync();
            App.BeginOnUI(() => OnPropertyChanged(nameof(IntegrationStatus)));
        });

        _isStatsPinnedToCapsule = _settings.IsStatsPinnedToCapsule;
        _isPinned = _settings.IsExpandedPinned;
        _hardwareService.IsGamingMode = _settings.IsHardwareGamingMode;
        _hardwareService.SetNotGameProcesses(_settings.NotGameProcesses);
        _hardwareService.PingHosts = MochiDock.Core.PingHosts.Build(_settings.PingHost, _settings.PingBackupHosts);
        _hardwareService.NetworkUnit = MochiDock.Core.TaskbarStyle.ParseNetworkUnit(_settings.TaskbarNetworkUnit);
        ApplyConnectionMonitor();

        _settings.LastActiveCardType = ValidManualCard();
        _settings.ActiveSystemModule = MochiDock.Core.NavigationPolicy.Module(_settings.ActiveSystemModule);
        _activeCardType = Enum.Parse<IslandCardType>(_settings.LastActiveCardType);
    }

    private void InitMessagingAndNotifications()
    {
        _mediaService.MediaUpdated += OnMediaUpdated;
        _mediaService.TimelineUpdated += OnTimelineUpdated;
        _mailService.EmailReceived += OnEmailReceived;
        _gowaService.MessageReceived += OnGowaMessageReceived;
        _gowaService.MessageReadOrDismissed += OnGowaMessageReadOrDismissed;
        _gowaService.AccountsChanged += () => App.Current.Dispatcher.BeginInvoke(() =>
        {
            WhatsApp.NotifyAccountsChanged();
            OnPropertyChanged(nameof(HasMultipleWhatsAppAccounts));
            OnPropertyChanged(nameof(IntegrationStatus));
        });
        _discordService.MessageReceived += OnDiscordMessageReceived;
        _discordService.MessageRemoved += OnDiscordMessageRemoved;
        _discordService.AppMessageReceived += OnAppMessageReceived;
        _discordService.RecentAppsChanged += () => App.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(UnwatchedRecentApps)));
        _discordService.AccessChanged += () => App.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(NotificationAccessAllowed)));
        _discordService.SetWatchedApps(WatchedApps, _settings.WatchAllApps);
    }

    private void OnHardwarePollTick(object? sender, EventArgs e)
    {
        if (_hardwareNoticeUntil != default && DateTimeOffset.UtcNow >= _hardwareNoticeUntil) { _hardwareNoticeUntil = default; NotifyHardwareNotice(); }
        if (_hardwarePollInFlight) return;
        _hardwarePollInFlight = true;

        bool locked = _isWorkstationLocked;
        bool awake = _displayAwake;
        bool statsVisible = _isExpanded && _activeCardType == IslandCardType.Hardware;
        bool pinned = IsStatsShownInCapsule;
        bool gamingMode = _settings.IsHardwareGamingMode;
        // A connected dashboard client (the local dashboard pipe) also needs readings, as the hardware alerts do.
        bool alerts = EnableHardwareAlerts || HasExternalStatsConsumer;
        bool sessionSummary = _settings.EnableGameSessionSummary;

        // Readings are taken whenever something needs them (Stats open, readout pinned, a game, or hardware alerts, which are
        // on by default); each one also feeds the 2-minute Stats charts, so they keep recording while the card is closed.
        // Only the heavy part (chart shapes, per-core grid, top processes, drives) waits for the card (includeHeavy).
        _ = Task.Run(() =>
        {
            long sampleSeq = Interlocked.Increment(ref _hardwareSampleSeq);
            bool isGaming = _hardwareService.IsGameRunning();
            bool canCapture = !locked && awake && isGaming && (gamingMode || sessionSummary) && !_isWorkstationLocked && _displayAwake;
            var endedSession = _hardwareService.SetGameCapture(canCapture, raiseEvent: false);
            bool sample = MochiDock.Core.LocalFeaturePolicy.SampleHardware(locked, awake, statsVisible, pinned, isGaming && gamingMode, alerts);
            HardwareStats? stats = sample ? _hardwareService.GetCurrentStats(includeHeavy: statsVisible, isGamingActiveOverride: isGaming) : null;
            return (isGaming, stats, endedSession, sampleSeq);
        }).ContinueWith(t =>
        {
            App.BeginOnUI(() =>
            {
                try
                {
                    if (t.IsFaulted || t.IsCanceled)
                    {
                        if (t.Exception != null) AppLog.Warn("Hardware", t.Exception);
                        return;
                    }
                    var (isGaming, stats, endedSession, sampleSeq) = t.Result;
                    if (endedSession != null)
                    {
                        OnGameSessionEnded(endedSession);
                    }
                    bool gamingStateChanged = _wasGaming != isGaming;

                    // Adaptive polling frequency: 300ms during games, 1000ms while stats card open or active, 2000ms idle
                    bool nowStatsVisible = _isExpanded && _activeCardType == IslandCardType.Hardware;
                    var targetInterval = isGaming ? TimeSpan.FromMilliseconds(300) : (nowStatsVisible ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(2));
                    if (_hardwarePollTimer.Interval != targetInterval)
                    {
                        _hardwarePollTimer.Interval = targetInterval;
                    }

                    // Detect Game Transitions
                    if (gamingStateChanged)
                    {
                        if (isGaming)
                        {
                            MascotMood = MascotMood.Focused;
                        }
                        else
                        {
                            if (_queuedGamingWhatsAppCount > 0 || _queuedGamingEmailCount > 0 || _queuedGamingDiscordCount > 0 || _queuedGamingAppsCount > 0 || HasFreshGameSession())
                            {
                                ShowGamingSummary();
                            }
                            else
                            {
                                MascotMood = CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle;
                            }
                        }
                    }
                    UpdatePlaytime(isGaming, gamingStateChanged);
                    if (gamingStateChanged) { _gameTrouble.Reset(); _mascotGameTrouble = false; }
                    RefreshGamingFace(isGaming);
                    ExpireGamingPassThrough();
                    UpdateGameProfile(isGaming, gamingStateChanged);
                    UpdateLolStats(isGaming);
                    UpdateRestingFace(isGaming);
                    _wasGaming = isGaming;

                    if (stats != null && sampleSeq >= Interlocked.Read(ref _appliedHardwareSampleSeq))
                    {
                        Interlocked.Exchange(ref _appliedHardwareSampleSeq, sampleSeq);
                        HardwareStats = stats;
                        NoteFullSample();
                        UpdateMascotFromHardware(HardwareStats);
                        if (EnableHardwareAlerts) CheckHardwareAlerts();
                        Battery.RequestPowerSample();
                    }
                    else if (_mascotGpuHot || _mascotOverloaded)
                    {
                        // No fresh readings while sampling is paused: the hot and dizzy faces must not stay on.
                        _mascotGpuHot = _mascotOverloaded = false;
                        _mascotLoadTracker.Update(DateTime.Now, double.NaN, double.NaN);
                        RefreshMascotMood();
                    }

                    if (gamingStateChanged)
                    {
                        OnPropertyChanged(nameof(IsStatsShownInCapsule));
                        OnPropertyChanged(nameof(IsGamingSessionActive));
                        OnPropertyChanged(nameof(IsAudioWaveformVisible));
                        OnPropertyChanged(nameof(IsCompactMarqueeEnabled));
                        OnPropertyChanged(nameof(CompactCapsuleText));
                        OnPropertyChanged(nameof(CompactCapsuleIconType));
                        OnPropertyChanged(nameof(IsCompactTextVisible));
                        OnPropertyChanged(nameof(HasCompanionBubble));
                        OnPropertyChanged(nameof(HasMultipleActivities));
                        OnPropertyChanged(nameof(HasSingleNotification));
                    }
                }
                finally
                {
                    _hardwarePollInFlight = false;
                }
            });
        }, TaskScheduler.Default);
    }
}
