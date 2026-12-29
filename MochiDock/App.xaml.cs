using System.IO;
using System.Threading;
using System.Windows;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock;

public partial class App : System.Windows.Application
{
    private static Mutex? _singleInstanceMutex;
    private HolidayUpdateService? _holidays;
    private SecondLaunchSignal? _secondLaunch;
    private EventWaitHandle? _exitSignal;
    private RegisteredWaitHandle? _exitSignalWait;
    private MediaService? _mediaService;
    private IMailService? _mailService;
    private GowaService? _gowaService;
    private DiscordNotificationService? _discordService;
    private WeatherService? _weatherService;
    private PomodoroService? _pomodoroService;
    private PrayerTimesService? _prayerTimesService;
    private LrclibService? _lrclibService;
    private TasksService? _tasksService;
    private FileShelfService? _fileShelfService;
    private ClipboardService? _clipboardService;
    private MainWindow? _mainWindow;
    private SettingsWindowService? _settingsWindows;

    /// <summary>Opens the Advanced Settings window (or activates it), optionally at a section id or deep-link alias.</summary>
    public static void OpenSettings(string? section = null) => (Current as App)?._settingsWindows?.Show(section);

    /// <summary>Applies the capsule theme to the Advanced Settings window's caption.</summary>
    public static void ApplySettingsWindowTheme(string theme) => (Current as App)?._settingsWindows?.ApplyTheme(theme);

    /// <summary>Closes the Advanced Settings window, committing pending edits, before settings are flushed.</summary>
    public static void CloseSettingsWindow() => (Current as App)?._settingsWindows?.CloseForExit();

    /// <summary>Posts <paramref name="action"/> to the UI dispatcher if the application is still running.</summary>
    public static void BeginOnUI(Action action)
    {
        var d = Current?.Dispatcher;
        if (d == null || d.HasShutdownStarted || d.HasShutdownFinished) return;
        if (d.CheckAccess()) action();
        else d.BeginInvoke(action);
    }
    private DateTime _lastPersistenceWarningUtc = DateTime.MinValue;
    private FxRatesService? _fxRates;
    private DeviceBatteryService? _deviceBatteries;
    private PowerLogService? _powerLog;
    private StatsHistoryService? _statsHistory;
    private NetworkUsageService? _networkUsage;
    private DashboardBridge? _dashboard;
    private CalendarFeedService? _calendarFeed;

    private void OnPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend) { try { _powerLog?.Checkpoint(); _statsHistory?.FlushAsync(); _networkUsage?.FlushAsync(); (_mainWindow?.DataContext as MochiDock.ViewModels.MainViewModel)?.FlushActivityAsync(); } catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); } }
    }

    // Windows shutdown, restart or sign-out: close and write the power session and finish pending settings and task saves now,
    // because the process may be ended soon after.
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        try { Task.WhenAll(_powerLog?.StopAsync() ?? Task.CompletedTask, _statsHistory?.FlushAsync() ?? Task.CompletedTask, _networkUsage?.FlushAsync() ?? Task.CompletedTask, SettingsService.FlushAsync(), _tasksService?.FlushAsync() ?? Task.CompletedTask).Wait(TimeSpan.FromSeconds(2)); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        base.OnSessionEnding(e);
    }
    private System.Net.Http.HttpClient? _fxHttp;

    // Writes the crash text where the user can always find it: the log folder (never read-only) and, best effort, next to the exe.
    private static void RecordCrash(string source, Exception? exception, string? text, bool terminating)
    {
        try
        {
            if (exception != null) MochiDock.Services.AppLog.Error(source, exception);
            string safeText = MochiDock.Services.AppLog.Redact(text ?? "");
            string body = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + source + (terminating ? " (terminating)" : "") + Environment.NewLine + safeText + Environment.NewLine;
            string logDir = MochiDock.Services.AppLog.Directory;
            Directory.CreateDirectory(logDir);
            File.AppendAllText(Path.Combine(logDir, "crash.log"), body);
            try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"), body); }
            catch (System.Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        }
        catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine("Crash logging failed: " + ex.Message); }
    }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            RecordCrash("AppDomain", e.ExceptionObject as Exception, e.ExceptionObject?.ToString(), e.IsTerminating);

        DispatcherUnhandledException += (s, e) =>
        {
            RecordCrash("Dispatcher", e.Exception, e.Exception.ToString(), true);
            e.Handled = false;
        };

        // A faulted background task nobody awaited (for example from the WhatsApp service) must leave a trace, not vanish.
        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            MochiDock.Services.AppLog.Error("Task", e.Exception?.Flatten() ?? new Exception("Unobserved task exception"));
            e.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // WPF runs OnStartup as soon as an App object exists and its dispatcher runs, even without Run(). When another program
        // (a test script, a designer) creates one, it must stay inert: no mutex, no services, and above all no reading or
        // saving the user's real settings.
        if (!string.Equals(System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name, "MochiDock", StringComparison.OrdinalIgnoreCase))
        {
            base.OnStartup(e);
            return;
        }

        // First of all: MochiDock runs as Administrator, so no DLL may come from the current folder or PATH.
        NativeLibrarySearch.Restrict();

        if (AmdCustomResolutionService.HandleCliArgs(e.Args) is { } amdCliExitCode)
        {
            Shutdown(amdCliExitCode);
            return;
        }

        const string mutexName = "Global\\MochiDockSingleInstanceMutex";
        _singleInstanceMutex = new Mutex(true, mutexName, out bool createdNew);

        if (!createdNew)
        {
            // Another instance is already running! Exit immediately. Its mutex is not ours to release in OnExit.
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            // The running copy opens its dock; the message is only for when it cannot be reached.
            if (SecondLaunchSignal.TrySend()) { Shutdown(); return; }
            System.Windows.MessageBox.Show(
                "MochiDock is already running in the background.\nPlease check your System Tray (taskbar overflow chevron ^) to access it.",
                "MochiDock",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);
        try
        {
            _exitSignal = new EventWaitHandle(false, EventResetMode.ManualReset, "Global\\MochiDockExitSignal");
            _exitSignalWait = ThreadPool.RegisterWaitForSingleObject(_exitSignal, (_, timedOut) =>
            {
                if (!timedOut && !Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(() => Shutdown());
            }, null, -1, executeOnlyOnce: true);
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        try { _secondLaunch = new SecondLaunchSignal(); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        SettingsService.PersistenceError += ReportPersistenceError;
        AtomicJsonStore.Error += message => MochiDock.Services.AppLog.Warn("Persistence", message);

        try
        {
            var settings = SettingsService.Load();
            _mediaService = new MediaService();
            _mailService = new CompositeMailService(
                new ImapMailService(new MailKitImapSessionFactory(), MailCredentialStore.Default) { FilterAds = settings.FilterAds },
                new MailspringMailService(),
                new OutlookMailService { Enabled = settings.EnableOutlookMail, FilterAds = settings.FilterAds, OnlyListedFolders = settings.OutlookOnlyListedFolders, TrackedFolders = MochiDock.Core.OutlookFolderPolicy.Split(MochiDock.Core.OutlookFolderPolicy.Join(settings.OutlookTrackedFolders)) }
            );
            (_mailService as CompositeMailService)?.Find<ImapMailService>()?.Configure(settings.ImapAccounts);
            _gowaService = new GowaService();
            _gowaService.ConfigureFromSettings(settings);
            _discordService = new DiscordNotificationService();
            _weatherService = new WeatherService();
            _pomodoroService = new PomodoroService();
            _prayerTimesService = new PrayerTimesService();
            _lrclibService = new LrclibService();

            _tasksService = new TasksService();
            _tasksService.PersistenceError += ReportPersistenceError;
            _fileShelfService = new FileShelfService();
            _clipboardService = new ClipboardService();

            var viewModel = new MainViewModel(_mediaService, _mailService, _gowaService, _discordService, _weatherService, _pomodoroService, _prayerTimesService, _lrclibService, _tasksService, _fileShelfService, _clipboardService, initialSettings: settings);
            _fxHttp=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(8)};
            _fxRates=new FxRatesService(new KeylessFxProvider(_fxHttp), initialPairs: settings.FxPairs);viewModel.ConfigureFx(_fxRates);_ = _fxRates.StartAsync(settings.ShowFxRatesTab);
            _deviceBatteries = new DeviceBatteryService();viewModel.Battery.ConfigureDevices(_deviceBatteries);
            _powerLog = new PowerLogService();_powerLog.PersistenceError += message => MochiDock.Services.AppLog.Warn("PowerLog", message);viewModel.ConfigurePowerLog(_powerLog);
            _statsHistory = new StatsHistoryService();_statsHistory.PersistenceError += message => MochiDock.Services.AppLog.Warn("StatsHistory", message);viewModel.ConfigureStatsHistory(_statsHistory);
            _networkUsage = new NetworkUsageService();_networkUsage.PersistenceError += message => MochiDock.Services.AppLog.Warn("NetworkUsage", message);viewModel.ConfigureNetworkUsage(_networkUsage);
            // A suspend leaves a gap the log ignores; save what we have first in case the PC never comes back (battery runs out).
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _calendarFeed = new CalendarFeedService(new DpapiProtector());viewModel.ConfigureCalendar(_calendarFeed);
            _holidays = new HolidayUpdateService();viewModel.ConfigureHolidays(_holidays);viewModel.ConfigureSettingsLink(new SettingsLink(SettingsService.LinkId),new SettingsLink(SettingsService.LinkId,records:true));viewModel.ConfigureMyDays(new MyDaysLink(SettingsService.LinkId));
            _mainWindow = new MainWindow(viewModel);
            _settingsWindows = new SettingsWindowService(_mainWindow, viewModel);
            _mainWindow.Show();
            _secondLaunch?.Listen(() => { if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(() => _mainWindow?.OpenDock()); });
            // Local dashboard pipe (\\.\pipe\MochiDock.Dashboard): opened only while EnableDashboardPipe is on (off by default).
            try { _dashboard = new DashboardBridge(viewModel, viewModel.AudioService, Dispatcher); _dashboard.Start(); }
            catch (Exception ex) { MochiDock.Services.AppLog.Warn("Dashboard", ex); }
            viewModel.Updates.Start();

            _ = Task.Run(async () =>
            {
                try { await _mediaService.InitializeAsync(); } catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }
                try { _mailService.Start(); } catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }
                try { await _discordService.StartAsync(); } catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }
                // Last, because it may first download the local WhatsApp engine (about 13 MB).
                try { await _gowaService.StartAsync(); } catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }
            });
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup_error.log"), ex.ToString());
                System.Windows.MessageBox.Show(
                    $"MochiDock encountered an error during startup:\n\n{ex.Message}\n\nDetails have been written to startup_error.log",
                    "MochiDock Startup Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }
            Shutdown(1);
        }
    }

    private void ReportPersistenceError(string message)
    {
        MochiDock.Services.AppLog.Warn("Persistence", message);
        var now = DateTime.UtcNow;
        if ((now - _lastPersistenceWarningUtc).TotalMinutes < 5) return;
        _lastPersistenceWarningUtc = now;
        BeginOnUI(() => MochiDock.Views.MochiDialog.Notify("MochiDock could not save data", message));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // First: from here on a second start must not be told that this copy will open its dock.
        try { _secondLaunch?.Dispose(); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        _secondLaunch = null;
        try { (_mainWindow?.DataContext as MochiDock.ViewModels.MainViewModel)?.Updates.Stop(); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        try { _settingsWindows?.CloseForExit(); }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        PrayerAudio.Stop();
        _mailService?.Stop();
        _gowaService?.Stop();
        _discordService?.Stop();
        try { _dashboard?.Dispose(); } catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        _dashboard = null;
        try
        {
            var flushGameSessions = (_mainWindow?.DataContext as MochiDock.ViewModels.MainViewModel)?.FlushGameSessionsAsync() ?? Task.CompletedTask;
            var flushActivity = (_mainWindow?.DataContext as MochiDock.ViewModels.MainViewModel)?.FlushActivityAsync() ?? Task.CompletedTask;
            Task.WhenAll(_fxRates?.StopAsync() ?? Task.CompletedTask, _deviceBatteries?.StopAsync() ?? Task.CompletedTask, _powerLog?.StopAsync() ?? Task.CompletedTask, _statsHistory?.FlushAsync() ?? Task.CompletedTask, _networkUsage?.FlushAsync() ?? Task.CompletedTask, SettingsService.FlushAsync(), _tasksService?.FlushAsync() ?? Task.CompletedTask, _fileShelfService?.StopServerAsync() ?? Task.CompletedTask, flushGameSessions, flushActivity).Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("App", ex); }
        _fxRates?.Dispose();_fxHttp?.Dispose();_deviceBatteries?.Dispose();
        Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;_powerLog?.Dispose();
        _calendarFeed?.Dispose();
        _holidays?.Dispose();

        try
        {
            _exitSignalWait?.Unregister(null);
            _exitSignal?.Dispose();
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("App", logEx); }

        _mediaService?.Dispose();
        base.OnExit(e);
    }
}
