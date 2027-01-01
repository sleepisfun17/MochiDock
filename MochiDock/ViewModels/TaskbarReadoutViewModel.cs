using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// What the taskbar readout needs from the rest of the app. <see cref="MainViewModel"/> implements it explicitly; tests pass a fake.
/// Call members on the UI thread. <see cref="INotifyPropertyChanged.PropertyChanged"/> must be raised for
/// <see cref="CurrentPrayerSchedule"/> and <see cref="WeatherInfo"/>.
/// </summary>
public interface ITaskbarReadoutHost : INotifyPropertyChanged
{
    /// <summary>The live settings object (it can be replaced by import or reload, so it is read every time, never cached).</summary>
    AppSettings Settings { get; }
    /// <summary>Changes and saves settings, then raises <see cref="SettingsChanged"/>.</summary>
    void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None);
    event Action<SettingsApply>? SettingsChanged;

    PrayerSchedule? CurrentPrayerSchedule { get; }
    /// <summary>The next prayer's name, "Iftar" for Maghrib on a fasted Ramadan day.</summary>
    string NextPrayerLabel { get; }
    WeatherInfo? WeatherInfo { get; }
    HardwareStats HardwareStats { get; }
    bool IsWorkstationLocked { get; }
    bool IsDisplayAwake { get; }

    IReadOnlyList<DeviceBatteryReading> TaskbarDeviceBatteries { get; }
    string GetDeviceBatteryHistory(string key);
    void HideDeviceBatteriesOnTaskbar();
    event Action? DeviceBatteriesChanged;
    event Action? DeviceBatterySettingsChanged;

    void ResetTaskbarSampling();
    TaskbarSample SampleTaskbar(TaskbarNeeds needs);
    string DetectedCpuName { get; }
    string DetectedGpuName { get; }
}

/// <summary>
/// The taskbar readout (blocks on the left edge and beside the tray): its settings, the sampler timer and the blocks the widget
/// draws. Opening a card from a block stays with <see cref="MainViewModel.OpenTaskbarBlock"/>. Use on the UI thread.
/// </summary>
public sealed class TaskbarReadoutViewModel : INotifyPropertyChanged
{
    private readonly ITaskbarReadoutHost _host;

    // The sampler runs only while a CPU, GPU, memory, disk or network item is on; prayer, weather and battery blocks refresh when their own
    // data changes, with no polling. It pauses while the PC is locked or the display is off, and stops with the dock.
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _prayerTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _showAlternatePrayerRemaining;
    private bool _prayerPulseOn;
    private int _prayerAlternateElapsedSeconds;
    private TaskbarSample _sample = new();
    private IReadOnlyList<TaskbarBlock> _leftBlocks = Array.Empty<TaskbarBlock>();
    private IReadOnlyList<TaskbarBlock> _rightBlocks = Array.Empty<TaskbarBlock>();
    private IReadOnlyList<TaskbarBlock> _blocks = Array.Empty<TaskbarBlock>();
    private PrayerSchedule? _schedule;
    private bool _started;
    private bool _stopped;

    /// <summary>Stores the host only; nothing runs until <see cref="Start"/>.</summary>
    public TaskbarReadoutViewModel(ITaskbarReadoutHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _timer.Tick += (_, _) => Tick();
        _prayerTimer.Tick += (_, _) => OnPrayerTick();
    }

    private AppSettings S => _host.Settings;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>True while the sampler timer runs (tests and diagnostics).</summary>
    public bool IsSampling => _timer.IsEnabled;

    /// <summary>The blocks drawn on the left side of the taskbar.</summary>
    public IReadOnlyList<TaskbarBlock> LeftBlocks => _leftBlocks;

    /// <summary>The blocks drawn on the right side of the taskbar (beside the tray / after task buttons).</summary>
    public IReadOnlyList<TaskbarBlock> RightBlocks => _rightBlocks;

    /// <summary>Combined list of active taskbar blocks (Left then Right).</summary>
    public IReadOnlyList<TaskbarBlock> Blocks => _blocks;

    /// <summary>Raised on the dispatcher after <see cref="LeftBlocks"/> or <see cref="RightBlocks"/> changed.</summary>
    public event Action? BlocksChanged;

    /// <summary>Raised on the dispatcher after taskbar monitor, placement, zone, font, colour or formatting changed.</summary>
    public event Action? StyleChanged;

    /// <summary>Hooks the data the prayer, weather and battery blocks follow, and starts the sampler when an item needs it. Call once.</summary>
    public void Start()
    {
        if (_started) return;
        _started = true;
        ApplyRefreshInterval();
        _host.PropertyChanged += OnHostPropertyChanged;
        _host.DeviceBatteriesChanged += RefreshBlocks;
        _host.DeviceBatterySettingsChanged += RefreshBlocks;
        _host.SettingsChanged += OnHostSettingsChanged;
        HookSchedule();
        ApplySampler();
        RefreshBlocks();
    }

    /// <summary>Stops the sampler for good (app shutdown).</summary>
    public void Stop()
    {
        _stopped = true;
        _timer.Stop();
        _prayerTimer.Stop();
    }

    /// <summary>After import or reload replaced every setting: refreshes all bindings, the sampler and the blocks.</summary>
    public void OnSettingsReplaced()
    {
        OnPropertyChanged(string.Empty);
        ApplyRefreshInterval();
        ApplySampler();
        RefreshBlocks();
        StyleChanged?.Invoke();
    }

    private void OnHostPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ITaskbarReadoutHost.CurrentPrayerSchedule)) { HookSchedule(); ApplyPrayerTimer(); RefreshBlocks(); }
        else if (e.PropertyName == nameof(ITaskbarReadoutHost.WeatherInfo)) RefreshBlocks();
    }

    private void OnHostSettingsChanged(SettingsApply _)
    {
        ApplyRefreshInterval();
        ApplySampler();
        RefreshBlocks();
    }

    private void ApplyRefreshInterval() =>
        _timer.Interval = TimeSpan.FromSeconds(TaskbarStyle.ClampRefreshSeconds(S.TaskbarRefreshSeconds));

    public bool ShowCpuLoad { get => S.TaskbarShowCpuLoad; set => SetOption(S.TaskbarShowCpuLoad, value, v => S.TaskbarShowCpuLoad = v); }
    public bool ShowCpuTemp { get => S.TaskbarShowCpuTemp; set => SetOption(S.TaskbarShowCpuTemp, value, v => S.TaskbarShowCpuTemp = v); }
    public bool ShowGpuLoad { get => S.TaskbarShowGpuLoad; set => SetOption(S.TaskbarShowGpuLoad, value, v => S.TaskbarShowGpuLoad = v); }
    public bool ShowGpuTemp { get => S.TaskbarShowGpuTemp; set => SetOption(S.TaskbarShowGpuTemp, value, v => S.TaskbarShowGpuTemp = v); }
    public bool ShowMemory { get => S.TaskbarShowMemory; set => SetOption(S.TaskbarShowMemory, value, v => S.TaskbarShowMemory = v); }
    public bool ShowDisk { get => S.TaskbarShowDisk; set => SetOption(S.TaskbarShowDisk, value, v => S.TaskbarShowDisk = v); }
    public bool ShowUpload { get => S.TaskbarShowUpload; set => SetOption(S.TaskbarShowUpload, value, v => S.TaskbarShowUpload = v); }
    public bool ShowDownload { get => S.TaskbarShowDownload; set => SetOption(S.TaskbarShowDownload, value, v => S.TaskbarShowDownload = v); }
    public bool ShowPrayer { get => S.TaskbarShowPrayer; set => SetOption(S.TaskbarShowPrayer, value, v => S.TaskbarShowPrayer = v); }
    public bool ShowWeatherTemp { get => S.TaskbarShowWeatherTemp; set => SetOption(S.TaskbarShowWeatherTemp, value, v => S.TaskbarShowWeatherTemp = v); }
    public bool ShowWeatherGusts { get => S.TaskbarShowWeatherGusts; set => SetOption(S.TaskbarShowWeatherGusts, value, v => S.TaskbarShowWeatherGusts = v); }
    public bool ShowWeatherWind { get => S.TaskbarShowWeatherWind; set => SetOption(S.TaskbarShowWeatherWind, value, v => S.TaskbarShowWeatherWind = v); }
    public bool ShowAiUsage { get => S.TaskbarShowAiUsage; set => SetOption(S.TaskbarShowAiUsage, value, v => S.TaskbarShowAiUsage = v); }
    public bool AiMonoIcons { get => S.TaskbarAiMonoIcons; set => SetOption(S.TaskbarAiMonoIcons, value, v => S.TaskbarAiMonoIcons = v); }

    public IReadOnlyList<TaskbarBlockKind> BlockOrder => TaskbarReadouts.NormalizeOrder(S.TaskbarBlockOrder);

    public TaskbarZone GetBlockZone(TaskbarBlockKind kind)
    {
        var map = TaskbarReadouts.ParseZones(S.TaskbarBlockZones);
        return TaskbarReadouts.ZoneOf(map, kind);
    }

    public void SetBlockZone(TaskbarBlockKind kind, TaskbarZone zone)
    {
        if (GetBlockZone(kind) == zone) return;
        _host.UpdateSettings(x =>
        {
            x.TaskbarBlockZones ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            x.TaskbarBlockZones[kind.ToString()] = TaskbarStyle.FormatZone(zone);
        });
        StyleChanged?.Invoke();
    }

    public string Monitor
    {
        get => S.TaskbarMonitor ?? "";
        set
        {
            string trimmed = value?.Trim() ?? "";
            if (string.Equals(S.TaskbarMonitor, trimmed, StringComparison.OrdinalIgnoreCase)) return;
            S.TaskbarMonitor = trimmed;
            SaveStyle(nameof(Monitor));
        }
    }

    public string Placement
    {
        get => TaskbarStyle.FormatPlacement(CurrentPlacement);
        set
        {
            string normalized = TaskbarStyle.FormatPlacement(TaskbarStyle.ParsePlacement(value));
            if (string.Equals(S.TaskbarPlacement, normalized, StringComparison.Ordinal)) return;
            S.TaskbarPlacement = normalized;
            SaveStyle(nameof(Placement));
        }
    }

    public int OffsetPx
    {
        get => EffectiveOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampOffset(value);
            if (S.TaskbarOffsetPx == clamped) return;
            S.TaskbarOffsetPx = clamped;
            SaveStyle(nameof(OffsetPx));
        }
    }

    public int LeftOffsetPx
    {
        get => EffectiveLeftOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampOffset(value);
            if (S.TaskbarLeftOffsetPx == clamped) return;
            S.TaskbarLeftOffsetPx = clamped;
            SaveStyle(nameof(LeftOffsetPx));
        }
    }

    public int VerticalOffsetPx
    {
        get => EffectiveVerticalOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampVerticalOffset(value);
            if (S.TaskbarVerticalOffsetPx == clamped) return;
            S.TaskbarVerticalOffsetPx = clamped;
            SaveStyle(nameof(VerticalOffsetPx));
        }
    }

    public string FontFamily
    {
        get => S.TaskbarFontFamily ?? "";
        set
        {
            string trimmed = value?.Trim() ?? "";
            if (string.Equals(S.TaskbarFontFamily, trimmed, StringComparison.Ordinal)) return;
            S.TaskbarFontFamily = trimmed;
            SaveStyle(nameof(FontFamily));
        }
    }

    public double FontSize
    {
        get => TaskbarStyle.ClampFontSize(S.TaskbarFontSize);
        set
        {
            double clamped = TaskbarStyle.ClampFontSize(value);
            if (Math.Abs(S.TaskbarFontSize - clamped) < 0.01) return;
            S.TaskbarFontSize = clamped;
            SaveStyle(nameof(FontSize));
        }
    }

    public bool FontBold
    {
        get => S.TaskbarFontBold;
        set
        {
            if (S.TaskbarFontBold == value) return;
            S.TaskbarFontBold = value;
            SaveStyle(nameof(FontBold));
        }
    }

    public int BlockSpacing
    {
        get => TaskbarStyle.ClampBlockSpacing(S.TaskbarBlockSpacing);
        set
        {
            int clamped = TaskbarStyle.ClampBlockSpacing(value);
            if (S.TaskbarBlockSpacing == clamped) return;
            S.TaskbarBlockSpacing = clamped;
            SaveStyle(nameof(BlockSpacing));
        }
    }

    public bool StableWidth
    {
        get => S.TaskbarStableWidth;
        set
        {
            if (S.TaskbarStableWidth == value) return;
            S.TaskbarStableWidth = value;
            SaveStyle(nameof(StableWidth));
        }
    }

    /// <summary>Whether OLED care (shift and idle dim, switched on in Display) also covers the taskbar readout.</summary>
    public bool OledCare
    {
        get => S.OledCareTaskbar;
        set
        {
            if (S.OledCareTaskbar == value) return;
            S.OledCareTaskbar = value;
            SaveStyle(nameof(OledCare));
        }
    }

    public string LabelColor
    {
        get => TaskbarStyle.NormalizeHexColor(S.TaskbarLabelColor);
        set
        {
            string normalized = TaskbarStyle.NormalizeHexColor(value);
            if (string.Equals(S.TaskbarLabelColor, normalized, StringComparison.Ordinal)) return;
            S.TaskbarLabelColor = normalized;
            SaveStyle(nameof(LabelColor));
        }
    }

    public string ValueColor
    {
        get => TaskbarStyle.NormalizeHexColor(S.TaskbarValueColor);
        set
        {
            string normalized = TaskbarStyle.NormalizeHexColor(value);
            if (string.Equals(S.TaskbarValueColor, normalized, StringComparison.Ordinal)) return;
            S.TaskbarValueColor = normalized;
            SaveStyle(nameof(ValueColor));
        }
    }

    public string NetworkArrows
    {
        get => TaskbarStyle.FormatArrowStyle(TaskbarStyle.ParseArrowStyle(S.TaskbarNetworkArrows));
        set
        {
            string normalized = TaskbarStyle.FormatArrowStyle(TaskbarStyle.ParseArrowStyle(value));
            if (string.Equals(S.TaskbarNetworkArrows, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarNetworkArrows = normalized);
            OnPropertyChanged(nameof(NetworkArrows));
            StyleChanged?.Invoke();
        }
    }

    public string NetworkUnit
    {
        get => TaskbarStyle.FormatNetworkUnit(TaskbarStyle.ParseNetworkUnit(S.TaskbarNetworkUnit));
        set
        {
            string normalized = TaskbarStyle.FormatNetworkUnit(TaskbarStyle.ParseNetworkUnit(value));
            if (string.Equals(S.TaskbarNetworkUnit, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarNetworkUnit = normalized);
            OnPropertyChanged(nameof(NetworkUnit));
            StyleChanged?.Invoke();
        }
    }

    public bool CompactLabels
    {
        get => S.TaskbarCompactLabels;
        set
        {
            if (S.TaskbarCompactLabels == value) return;
            _host.UpdateSettings(x => x.TaskbarCompactLabels = value);
            OnPropertyChanged(nameof(CompactLabels));
            StyleChanged?.Invoke();
        }
    }

    public int RefreshSeconds
    {
        get => TaskbarStyle.ClampRefreshSeconds(S.TaskbarRefreshSeconds);
        set
        {
            int clamped = TaskbarStyle.ClampRefreshSeconds(value);
            if (S.TaskbarRefreshSeconds == clamped) return;
            _host.UpdateSettings(x => x.TaskbarRefreshSeconds = clamped);
            OnPropertyChanged(nameof(RefreshSeconds));
        }
    }

    public string BatteryLayout
    {
        get => TaskbarStyle.FormatBatteryLayout(TaskbarStyle.ParseBatteryLayout(S.TaskbarBatteryLayout));
        set
        {
            string normalized = TaskbarStyle.FormatBatteryLayout(TaskbarStyle.ParseBatteryLayout(value));
            if (string.Equals(S.TaskbarBatteryLayout, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarBatteryLayout = normalized);
            OnPropertyChanged(nameof(BatteryLayout));
            StyleChanged?.Invoke();
        }
    }

    public string PrayerDisplay
    {
        get => TaskbarStyle.FormatPrayerDisplay(TaskbarStyle.ParsePrayerDisplay(S.TaskbarPrayerDisplay));
        set
        {
            string normalized = TaskbarStyle.FormatPrayerDisplay(TaskbarStyle.ParsePrayerDisplay(value));
            if (string.Equals(S.TaskbarPrayerDisplay, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarPrayerDisplay = normalized);
            OnPropertyChanged(nameof(PrayerDisplay));
            StyleChanged?.Invoke();
            ApplyPrayerTimer();
            RefreshBlocks();
        }
    }

    public int PrayerApproachMinutes
    {
        get => TaskbarStyle.ClampPrayerWindowMinutes(S.TaskbarPrayerApproachMinutes);
        set
        {
            int clamped = TaskbarStyle.ClampPrayerWindowMinutes(value);
            if (S.TaskbarPrayerApproachMinutes == clamped) return;
            _host.UpdateSettings(x => x.TaskbarPrayerApproachMinutes = clamped);
            OnPropertyChanged(nameof(PrayerApproachMinutes));
            StyleChanged?.Invoke();
            ApplyPrayerTimer();
            RefreshBlocks();
        }
    }

    public int PrayerElapsedMinutes
    {
        get => TaskbarStyle.ClampPrayerWindowMinutes(S.TaskbarPrayerElapsedMinutes);
        set
        {
            int clamped = TaskbarStyle.ClampPrayerWindowMinutes(value);
            if (S.TaskbarPrayerElapsedMinutes == clamped) return;
            _host.UpdateSettings(x => x.TaskbarPrayerElapsedMinutes = clamped);
            OnPropertyChanged(nameof(PrayerElapsedMinutes));
            StyleChanged?.Invoke();
        }
    }

    public int PrayerAlternateSeconds
    {
        get => TaskbarStyle.ClampPrayerAlternateSeconds(S.TaskbarPrayerAlternateSeconds);
        set
        {
            int clamped = TaskbarStyle.ClampPrayerAlternateSeconds(value);
            if (S.TaskbarPrayerAlternateSeconds == clamped) return;
            _host.UpdateSettings(x => x.TaskbarPrayerAlternateSeconds = clamped);
            _prayerAlternateElapsedSeconds = 0;
            if (clamped == 0) _showAlternatePrayerRemaining = false;
            OnPropertyChanged(nameof(PrayerAlternateSeconds));
            StyleChanged?.Invoke();
            ApplyPrayerTimer();
            RefreshBlocks();
        }
    }

    public string PrayerAlertStyle
    {
        get => TaskbarStyle.FormatPrayerAlertStyle(TaskbarStyle.ParsePrayerAlertStyle(S.TaskbarPrayerAlertStyle));
        set
        {
            string normalized = TaskbarStyle.FormatPrayerAlertStyle(TaskbarStyle.ParsePrayerAlertStyle(value));
            if (string.Equals(S.TaskbarPrayerAlertStyle, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarPrayerAlertStyle = normalized);
            if (TaskbarStyle.ParsePrayerAlertStyle(normalized) != TaskbarPrayerAlertStyle.PillPulse)
                _prayerPulseOn = false;
            OnPropertyChanged(nameof(PrayerAlertStyle));
            StyleChanged?.Invoke();
            ApplyPrayerTimer();
        }
    }

    public string WeatherIcon
    {
        get => TaskbarStyle.FormatWeatherIconStyle(TaskbarStyle.ParseWeatherIconStyle(S.TaskbarWeatherIcon));
        set
        {
            string normalized = TaskbarStyle.FormatWeatherIconStyle(TaskbarStyle.ParseWeatherIconStyle(value));
            if (string.Equals(S.TaskbarWeatherIcon, normalized, StringComparison.Ordinal)) return;
            _host.UpdateSettings(x => x.TaskbarWeatherIcon = normalized);
            OnPropertyChanged(nameof(WeatherIcon));
            StyleChanged?.Invoke();
        }
    }

    public TaskbarPlacementMode CurrentPlacement => TaskbarStyle.ParsePlacement(S.TaskbarPlacement);
    public int EffectiveOffsetPx => TaskbarStyle.ClampOffset(S.TaskbarOffsetPx);
    public int EffectiveLeftOffsetPx => TaskbarStyle.ClampOffset(S.TaskbarLeftOffsetPx);
    public int EffectiveVerticalOffsetPx => TaskbarStyle.ClampVerticalOffset(S.TaskbarVerticalOffsetPx);

    public TaskbarAppearance CurrentAppearance => new()
    {
        FontFamily = S.TaskbarFontFamily ?? "",
        FontSize = TaskbarStyle.ClampFontSize(S.TaskbarFontSize),
        Bold = S.TaskbarFontBold,
        LabelColorHex = TaskbarStyle.NormalizeHexColor(S.TaskbarLabelColor),
        ValueColorHex = TaskbarStyle.NormalizeHexColor(S.TaskbarValueColor),
        BlockSpacing = TaskbarStyle.ClampBlockSpacing(S.TaskbarBlockSpacing),
        StableWidth = S.TaskbarStableWidth,
        BatteryLayout = TaskbarStyle.ParseBatteryLayout(S.TaskbarBatteryLayout),
        PrayerAlertStyle = TaskbarStyle.ParsePrayerAlertStyle(S.TaskbarPrayerAlertStyle),
        PrayerPulseOn = _prayerPulseOn,
    };

    public void MoveBlock(TaskbarBlockKind kind, int delta) => SaveBlockOrder(TaskbarReadouts.MoveBlock(BlockOrder, kind, delta));

    public void MoveBlockTo(TaskbarBlockKind kind, int targetIndex) => SaveBlockOrder(TaskbarReadouts.MoveBlockTo(BlockOrder, kind, targetIndex));

    private void SaveBlockOrder(IReadOnlyList<TaskbarBlockKind> next)
    {
        if (next.SequenceEqual(BlockOrder)) return;
        _host.UpdateSettings(x => x.TaskbarBlockOrder = next.Select(k => k.ToString()).ToList());
        OnPropertyChanged(nameof(BlockOrder));
        StyleChanged?.Invoke();
    }

    private void SaveStyle(string propertyName)
    {
        _host.UpdateSettings(_ => { });
        OnPropertyChanged(propertyName);
        StyleChanged?.Invoke();
    }

    private void SetOption(bool current, bool value, Action<bool> assign, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (current == value) return;
        _host.UpdateSettings(_ => assign(value));
        OnPropertyChanged(name);
    }

    /// <summary>Which items are on, their block order, zone, formatting and alert thresholds.</summary>
    private TaskbarOptions BuildOptions() => new()
    {
        CpuLoad = S.TaskbarShowCpuLoad,
        CpuTemp = S.TaskbarShowCpuTemp,
        GpuLoad = S.TaskbarShowGpuLoad,
        GpuTemp = S.TaskbarShowGpuTemp,
        Memory = S.TaskbarShowMemory,
        Disk = S.TaskbarShowDisk,
        Upload = S.TaskbarShowUpload,
        Download = S.TaskbarShowDownload,
        Prayer = S.TaskbarShowPrayer && S.EnablePrayerTimes,
        WeatherTemp = S.TaskbarShowWeatherTemp && S.ShowWeatherTab,
        WeatherWind = S.TaskbarShowWeatherWind && S.ShowWeatherTab,
        WeatherGusts = S.TaskbarShowWeatherGusts && S.ShowWeatherTab,
        AiUsage = S.TaskbarShowAiUsage && S.ShowAiUsageTab,
        AiMonoIcons = S.TaskbarAiMonoIcons,
        Batteries = S.EnableDeviceBatteries && S.ShowDeviceBatteriesOnTaskbar,
        BlockOrder = TaskbarReadouts.NormalizeOrder(S.TaskbarBlockOrder),
        BlockZones = TaskbarReadouts.ParseZones(S.TaskbarBlockZones),
        NetworkArrows = TaskbarStyle.ParseArrowStyle(S.TaskbarNetworkArrows),
        NetworkUnit = TaskbarStyle.ParseNetworkUnit(S.TaskbarNetworkUnit),
        CompactLabels = S.TaskbarCompactLabels,
        BatteryLayout = TaskbarStyle.ParseBatteryLayout(S.TaskbarBatteryLayout),
        PrayerDisplay = TaskbarStyle.ParsePrayerDisplay(S.TaskbarPrayerDisplay),
        WeatherIconStyle = TaskbarStyle.ParseWeatherIconStyle(S.TaskbarWeatherIcon),
        PrayerWarnMinutes = TaskbarStyle.ClampPrayerWindowMinutes(S.TaskbarPrayerApproachMinutes),
        PrayerElapsedMinutes = TaskbarStyle.ClampPrayerWindowMinutes(S.TaskbarPrayerElapsedMinutes),
        PrayerShowAlternateRemaining = _showAlternatePrayerRemaining,
        CpuAlert = S.CpuAlertThreshold,
        GpuAlert = S.GpuAlertThreshold,
        TempAlert = S.GpuTempHotThreshold,
        CpuTempAlert = S.CpuTempHotThreshold,
        GpuTempAlert = S.GpuTempHotThreshold,
    };

    /// <summary>Builds Left and Right preview blocks using live data when present and sample values for unavailable items.</summary>
    public (IReadOnlyList<TaskbarBlock> Left, IReadOnlyList<TaskbarBlock> Right) BuildPreview(TaskbarSnapshot sampleFallback)
    {
        var options = BuildOptions();
        var live = BuildLiveSnapshot(options);
        var merged = new TaskbarSnapshot
        {
            CpuPercent = live.CpuPercent ?? sampleFallback.CpuPercent,
            CpuTempC = live.CpuTempC ?? sampleFallback.CpuTempC,
            CpuTempMeasured = live.CpuTempC is not null ? live.CpuTempMeasured : sampleFallback.CpuTempMeasured,
            GpuPercent = live.GpuPercent ?? sampleFallback.GpuPercent,
            GpuTempC = live.GpuTempC ?? sampleFallback.GpuTempC,
            RamPercent = live.RamPercent ?? sampleFallback.RamPercent,
            DiskPercent = live.DiskPercent ?? sampleFallback.DiskPercent,
            NetUpBytesPerSecond = live.NetUpBytesPerSecond ?? sampleFallback.NetUpBytesPerSecond,
            NetDownBytesPerSecond = live.NetDownBytesPerSecond ?? sampleFallback.NetDownBytesPerSecond,
            PrayerName = !string.IsNullOrWhiteSpace(live.PrayerName) ? live.PrayerName : sampleFallback.PrayerName,
            PrayerTime = !string.IsNullOrWhiteSpace(live.PrayerTime) ? live.PrayerTime : sampleFallback.PrayerTime,
            PrayerRemaining = live.PrayerRemaining ?? sampleFallback.PrayerRemaining,
            CurrentPrayerName = live.CurrentPrayerName,
            CurrentPrayerTime = live.CurrentPrayerTime,
            CurrentPrayerElapsed = live.CurrentPrayerElapsed,
            WeatherTempC = live.WeatherTempC ?? sampleFallback.WeatherTempC,
            WindMetersPerSecond = live.WindMetersPerSecond ?? sampleFallback.WindMetersPerSecond,
            WindGustMetersPerSecond = live.WindMetersPerSecond is null ? sampleFallback.WindGustMetersPerSecond : live.WindGustMetersPerSecond,
            WindFrom = live.WindMetersPerSecond is null ? sampleFallback.WindFrom : live.WindFrom,
            WeatherGlyph = !string.IsNullOrWhiteSpace(live.WeatherGlyph) ? live.WeatherGlyph : sampleFallback.WeatherGlyph,
            WeatherCondition = !string.IsNullOrWhiteSpace(live.WeatherCondition) ? live.WeatherCondition : sampleFallback.WeatherCondition,
            Batteries = live.Batteries.Count > 0 ? live.Batteries : sampleFallback.Batteries,
            AiProviders = live.AiProviders.Count > 0 ? live.AiProviders : sampleFallback.AiProviders,
        };
        return TaskbarReadouts.BuildSplit(merged, options);
    }

    private void HookSchedule()
    {
        if (ReferenceEquals(_schedule, _host.CurrentPrayerSchedule)) return;
        if (_schedule != null) _schedule.PropertyChanged -= OnScheduleChanged;
        _schedule = _host.CurrentPrayerSchedule;
        if (_schedule != null) _schedule.PropertyChanged += OnScheduleChanged;
    }

    private bool _prayerUnderOneMinute;

    private void OnScheduleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PrayerSchedule.NextPrayer)
            or nameof(PrayerSchedule.CountdownText)
            or nameof(PrayerSchedule.CurrentPrayerElapsedText)
            or nameof(PrayerSchedule.IsDaytime))
        {
            ApplyPrayerTimer();
            RefreshBlocks();
            return;
        }
        if (e.PropertyName == nameof(PrayerSchedule.CountdownFullText))
        {
            bool underOne = _host.CurrentPrayerSchedule?.NextPrayerInstant is not null
                && _host.CurrentPrayerSchedule.TimeUntilNextPrayer is var rem
                && rem > TimeSpan.Zero
                && rem < TimeSpan.FromMinutes(1);
            if (underOne != _prayerUnderOneMinute)
            {
                _prayerUnderOneMinute = underOne;
                RefreshBlocks();
            }
        }
    }

    /// <summary>Starts or stops the sampler timer: it runs only while a sampled item is on and the PC is in use (not locked, display on).</summary>
    public void ApplySampler()
    {
        if (!_started) return;
        var options = BuildOptions();
        bool wanted = options.NeedsSampler && !_stopped && !_host.IsWorkstationLocked && _host.IsDisplayAwake;
        if (wanted && !_timer.IsEnabled)
        {
            _host.ResetTaskbarSampling();
            _timer.Start();
            Tick();
        }
        else if (!wanted)
        {
            _timer.Stop();
            if (!options.NeedsSampler) _sample = new TaskbarSample();
        }
        ApplyPrayerTimer();
    }

    private void ApplyPrayerTimer()
    {
        if (!_started) return;
        bool active = S.TaskbarShowPrayer && S.EnablePrayerTimes && !_stopped && !_host.IsWorkstationLocked && _host.IsDisplayAwake;
        bool approaching = active && IsPrayerApproaching();
        bool alternating = active && !approaching
            && TaskbarStyle.ParsePrayerDisplay(S.TaskbarPrayerDisplay) == TaskbarPrayerDisplay.Time
            && TaskbarStyle.ClampPrayerAlternateSeconds(S.TaskbarPrayerAlternateSeconds) > 0;
        bool wanted = approaching || alternating;
        if (wanted && !_prayerTimer.IsEnabled)
        {
            _prayerTimer.Start();
        }
        else if (!wanted && _prayerTimer.IsEnabled)
        {
            _prayerTimer.Stop();
            _prayerAlternateElapsedSeconds = 0;
            bool changed = _showAlternatePrayerRemaining || _prayerPulseOn;
            _showAlternatePrayerRemaining = false;
            _prayerPulseOn = false;
            if (changed) { StyleChanged?.Invoke(); RefreshBlocks(); }
        }
    }

    private bool IsPrayerApproaching()
    {
        int warnMinutes = TaskbarStyle.ClampPrayerWindowMinutes(S.TaskbarPrayerApproachMinutes);
        if (warnMinutes <= 0 || _host.CurrentPrayerSchedule?.NextPrayerInstant is not { } nextAt) return false;
        var rem = nextAt - DateTimeOffset.UtcNow;
        return rem > TimeSpan.Zero && rem <= TimeSpan.FromMinutes(warnMinutes);
    }

    private void OnPrayerTick()
    {
        if (_stopped || !S.TaskbarShowPrayer || !S.EnablePrayerTimes || _host.IsWorkstationLocked || !_host.IsDisplayAwake)
        {
            ApplyPrayerTimer();
            return;
        }
        if (IsPrayerApproaching())
        {
            _showAlternatePrayerRemaining = false;
            _prayerAlternateElapsedSeconds = 0;
            if (TaskbarStyle.ParsePrayerAlertStyle(S.TaskbarPrayerAlertStyle) == TaskbarPrayerAlertStyle.PillPulse)
            {
                _prayerPulseOn = !_prayerPulseOn;
                StyleChanged?.Invoke();
            }
            else if (_prayerPulseOn)
            {
                _prayerPulseOn = false;
                StyleChanged?.Invoke();
            }
            RefreshBlocks();
            return;
        }

        if (_prayerPulseOn)
        {
            _prayerPulseOn = false;
            StyleChanged?.Invoke();
        }

        int interval = TaskbarStyle.ClampPrayerAlternateSeconds(S.TaskbarPrayerAlternateSeconds);
        if (interval > 0 && TaskbarStyle.ParsePrayerDisplay(S.TaskbarPrayerDisplay) == TaskbarPrayerDisplay.Time)
        {
            _prayerAlternateElapsedSeconds++;
            if (_prayerAlternateElapsedSeconds >= interval)
            {
                _prayerAlternateElapsedSeconds = 0;
                _showAlternatePrayerRemaining = !_showAlternatePrayerRemaining;
                RefreshBlocks();
            }
        }
        else
        {
            ApplyPrayerTimer();
        }
    }

    private void Tick()
    {
        try
        {
            var options = BuildOptions();
            if (!options.NeedsSampler || _stopped) { _timer.Stop(); return; }
            // Reading counters, adapters and sensors can block: sample on a pool thread, one at a time, and apply on the UI thread.
            if (Interlocked.CompareExchange(ref _sampleRunning, 1, 0) != 0) return;
            var needs = options.Needs;
            var dispatcher = _timer.Dispatcher;
            _ = Task.Run(() =>
            {
                TaskbarSample? result = null;
                try { result = _host.SampleTaskbar(needs); }
                catch (Exception ex) { AppLog.Warn("Taskbar", ex); }
                try
                {
                    dispatcher.BeginInvoke(() =>
                    {
                        Volatile.Write(ref _sampleRunning, 0);
                        // Dropped when the sampler was stopped (locked, display off, shutdown) while the read was in flight.
                        if (result is null || _stopped || !_timer.IsEnabled) return;
                        _sample = result;
                        RefreshBlocks();
                    });
                }
                catch (Exception ex) { AppLog.Warn("Taskbar", ex); }
            });
        }
        catch (Exception ex) { AppLog.Warn("Taskbar", ex); }
    }

    private int _sampleRunning;

    private TaskbarSnapshot BuildLiveSnapshot(TaskbarOptions options) => new()
    {
        CpuPercent = _sample.CpuPercent, CpuTempC = _sample.CpuTempC, CpuTempMeasured = _sample.CpuTempMeasured,
        GpuPercent = _sample.GpuPercent, GpuTempC = _sample.GpuTempC,
        RamPercent = _sample.RamPercent, DiskPercent = _sample.DiskPercent,
        NetDownBytesPerSecond = _sample.NetDownBytesPerSecond, NetUpBytesPerSecond = _sample.NetUpBytesPerSecond,
        PrayerName = _host.NextPrayerLabel,
        PrayerTime = _host.CurrentPrayerSchedule?.NextPrayer?.FormattedTime ?? "",
        PrayerRemaining = _host.CurrentPrayerSchedule?.NextPrayerInstant is { } nextAt ? nextAt - DateTimeOffset.UtcNow : null,
        CurrentPrayerName = _host.CurrentPrayerSchedule?.CurrentPrayer?.Name ?? "",
        CurrentPrayerTime = _host.CurrentPrayerSchedule?.CurrentPrayer?.FormattedTime ?? "",
        CurrentPrayerElapsed = _host.CurrentPrayerSchedule?.CurrentPrayerInstant is { } curAt ? DateTimeOffset.UtcNow - curAt : null,
        WeatherTempC = _host.WeatherInfo?.Temperature,
        WindMetersPerSecond = _host.WeatherInfo?.WindSpeed,
        WindGustMetersPerSecond = _host.WeatherInfo?.WindGust,
        WindFrom = _host.WeatherInfo?.WindFrom,
        WeatherGlyph = ResolveWeatherGlyph(),
        WeatherCondition = _host.WeatherInfo?.Condition ?? "",
        Batteries = options.Batteries
            ? _host.TaskbarDeviceBatteries.Select(r => new TaskbarBattery(MochiDock.Views.Cards.DeviceBatteryRowConverter.Glyph(r.Kind), r.Name, r.Via, r.Percent, r.Charging, r.Stale, r.ReadAtUtc)).ToArray()
            : Array.Empty<TaskbarBattery>(),
        AiProviders = options.AiUsage ? BuildAiProviders() : Array.Empty<TaskbarAiProvider>(),
    };

    private IReadOnlyList<TaskbarAiProvider> BuildAiProviders()
    {
        if (_host is not MainViewModel vm) return Array.Empty<TaskbarAiProvider>();
        var list = new List<TaskbarAiProvider>();
        foreach (var s in vm.AiUsageService.Snapshots)
        {
            if (s.Windows.Count == 0) continue;
            var tightest = s.Windows.MaxBy(w => w.UsedRatio)!;
            int usedPct = (int)Math.Round(Math.Clamp(tightest.UsedRatio * 100.0, 0, 100));
            string code = s.ProviderId.ToLowerInvariant() switch
            {
                "claude" => "CLD",
                "codex" => "CDX",
                "antigravity" => "AGY",
                "cursor" => "CRS",
                "gemini" => "GEM",
                "copilot" => "COP",
                _ => s.ProviderName.Length >= 3 ? s.ProviderName[..3].ToUpperInvariant() : s.ProviderName.ToUpperInvariant(),
            };
            bool stale = s.IsError || s.State is Services.AiProviderState.LastSeen or Services.AiProviderState.Offline;
            var active = vm.AiAgentActivityService.ActiveSessions;
            bool isWorking = active.Any(a => string.Equals(a.ProviderId, s.ProviderId, StringComparison.OrdinalIgnoreCase) && a.IsWorking);
            bool isWaiting = active.Any(a => string.Equals(a.ProviderId, s.ProviderId, StringComparison.OrdinalIgnoreCase) && a.State == AiAgentState.WaitingForInput);
            list.Add(new TaskbarAiProvider(code, s.ProviderName, usedPct, tightest.Label, tightest.ResetsInText, stale, usedPct >= 85, isWorking, isWaiting));
        }
        return list;
    }

    private string ResolveWeatherGlyph()
    {
        if (_host.WeatherInfo is null) return "";
        bool isNight = _host.WeatherInfo.IsDay is { } isDay
            ? !isDay
            : (_host.CurrentPrayerSchedule is { } ps && !string.IsNullOrEmpty(ps.TimeZoneId)
                ? !ps.IsDaytime
                : (DateTime.Now.Hour < 6 || DateTime.Now.Hour >= 18));
        return TaskbarReadouts.ResolveWeatherGlyph(_host.WeatherInfo.IconKind, _host.WeatherInfo.WeatherIcon, isNight);
    }

    /// <summary>Rebuilds Left and Right blocks from the latest data and raises <see cref="BlocksChanged"/> only when either side differs.</summary>
    public void RefreshBlocks()
    {
        var options = BuildOptions();
        var snapshot = BuildLiveSnapshot(options);
        var (left, right) = TaskbarReadouts.BuildSplit(snapshot, options);
        if (left.SequenceEqual(_leftBlocks) && right.SequenceEqual(_rightBlocks)) return;
        _leftBlocks = left;
        _rightBlocks = right;
        _blocks = left.Concat(right).ToArray();
        BlocksChanged?.Invoke();
    }

    /// <summary>Hides every item in <paramref name="kind"/> from the taskbar readout.</summary>
    public void HideBlock(TaskbarBlockKind kind)
    {
        _host.UpdateSettings(x =>
        {
            switch (kind)
            {
                case TaskbarBlockKind.System:
                    x.TaskbarShowCpuLoad = false;
                    x.TaskbarShowCpuTemp = false;
                    x.TaskbarShowGpuLoad = false;
                    x.TaskbarShowGpuTemp = false;
                    break;
                case TaskbarBlockKind.MemoryDisk:
                    x.TaskbarShowMemory = false;
                    x.TaskbarShowDisk = false;
                    break;
                case TaskbarBlockKind.Network:
                    x.TaskbarShowUpload = false;
                    x.TaskbarShowDownload = false;
                    break;
                case TaskbarBlockKind.Prayer:
                    x.TaskbarShowPrayer = false;
                    break;
                case TaskbarBlockKind.Weather:
                    x.TaskbarShowWeatherTemp = false;
                    x.TaskbarShowWeatherWind = false;
                    break;
                case TaskbarBlockKind.AiUsage:
                    x.TaskbarShowAiUsage = false;
                    break;
            }
        });

        switch (kind)
        {
            case TaskbarBlockKind.System:
                OnPropertyChanged(nameof(ShowCpuLoad));
                OnPropertyChanged(nameof(ShowCpuTemp));
                OnPropertyChanged(nameof(ShowGpuLoad));
                OnPropertyChanged(nameof(ShowGpuTemp));
                break;
            case TaskbarBlockKind.MemoryDisk:
                OnPropertyChanged(nameof(ShowMemory));
                OnPropertyChanged(nameof(ShowDisk));
                break;
            case TaskbarBlockKind.Network:
                OnPropertyChanged(nameof(ShowUpload));
                OnPropertyChanged(nameof(ShowDownload));
                break;
            case TaskbarBlockKind.Prayer:
                OnPropertyChanged(nameof(ShowPrayer));
                break;
            case TaskbarBlockKind.Weather:
                OnPropertyChanged(nameof(ShowWeatherTemp));
                OnPropertyChanged(nameof(ShowWeatherWind));
                break;
            case TaskbarBlockKind.Batteries:
                _host.HideDeviceBatteriesOnTaskbar();
                return;
            case TaskbarBlockKind.AiUsage:
                OnPropertyChanged(nameof(ShowAiUsage));
                break;
        }

        StyleChanged?.Invoke();
    }

    /// <summary>Builds rich, live-updating hover card content for a taskbar block from existing in-memory telemetry and schedules.</summary>
    public TaskbarHoverInfo? BuildHoverInfo(TaskbarBlockKind kind, IReadOnlyList<TaskbarBlock> shownBlocks) =>
        TaskbarReadouts.BuildDetailedHoverInfo(kind, shownBlocks, BuildRichHoverRows(kind));

    private IReadOnlyList<TaskbarHoverRow>? BuildRichHoverRows(TaskbarBlockKind kind)
    {
        var rows = new List<TaskbarHoverRow>();
        switch (kind)
        {
            case TaskbarBlockKind.Prayer:
            {
                var ps = _host.CurrentPrayerSchedule;
                if (ps == null || string.IsNullOrEmpty(ps.TimeZoneId)) return null;

                if (ps.NextPrayer is { } next)
                {
                    string daySuffix = string.IsNullOrEmpty(ps.NextPrayerDayText) ? "" : $" {ps.NextPrayerDayText}";
                    rows.Add(new TaskbarHoverRow($"{_host.NextPrayerLabel} ({next.FormattedTime}{daySuffix})", ps.CountdownFullText, TaskbarHoverRowKind.KeyValue, Highlight: true));
                }

                if (ps.HasPeriodBanner)
                {
                    var pillKind = ps.IsActivePeriodDhuha
                        ? TaskbarHoverRowKind.PillWarning
                        : ps.IsAnyPeriodActive ? TaskbarHoverRowKind.PillAccent : TaskbarHoverRowKind.Muted;
                    rows.Add(new TaskbarHoverRow(ps.ActivePeriodStatusText, "", pillKind));
                }

                rows.Add(new TaskbarHoverRow("", "", TaskbarHoverRowKind.Divider));
                rows.Add(new TaskbarHoverRow("TODAY'S SCHEDULE", "", TaskbarHoverRowKind.Section));

                PrayerTimeItem[] scheduleItems = [ps.Fajr, ps.Sunrise, ps.Dhuhr, ps.Asr, ps.Maghrib, ps.Isha];
                foreach (var item in scheduleItems)
                {
                    bool isActiveFard = ps.IsAnyPeriodActive && !ps.IsActivePeriodDhuha &&
                        string.Equals(item.Name, ps.ActivePeriodName, StringComparison.OrdinalIgnoreCase);
                    bool isNext = !isActiveFard && item.IsNext;
                    string label = isActiveFard ? $"{item.Name} · now" : isNext ? $"{item.Name} · next" : item.Name;
                    rows.Add(new TaskbarHoverRow(label, item.FormattedTime, TaskbarHoverRowKind.KeyValue, Highlight: isActiveFard || isNext));
                }

                if (ps.HasDhuha && !ps.IsActivePeriodDhuha)
                    rows.Add(new TaskbarHoverRow("Dhuha", ps.DhuhaRangeText));

                var footerParts = new[] { ps.PlaceName, ps.HijriDate, ps.QiblaBearingText }
                    .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, "Qibla unavailable", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (footerParts.Length > 0)
                    rows.Add(new TaskbarHoverRow(string.Join(" · ", footerParts), "", TaskbarHoverRowKind.Muted));
                return rows;
            }

            case TaskbarBlockKind.System:
            {
                var hs = _host.HardwareStats;
                double? cpuPct = _sample.CpuPercent ?? hs.CpuUsage;
                double? cpuTemp = _sample.CpuTempC ?? (hs.CpuTemp > 0 ? hs.CpuTemp : null);
                bool cpuMeasured = _sample.CpuTempC.HasValue ? _sample.CpuTempMeasured : hs.IsCpuTempMeasured;
                string cpuName = !string.IsNullOrWhiteSpace(hs.CpuName) && hs.CpuName != "CPU" ? hs.CpuName.Trim() : _host.DetectedCpuName;
                string gpuName = !string.IsNullOrWhiteSpace(hs.GpuName) && hs.GpuName != "GPU" ? hs.GpuName.Trim() : _host.DetectedGpuName;

                rows.Add(new TaskbarHoverRow(cpuName, "", TaskbarHoverRowKind.Section));
                string cpuLoadText = $"{cpuPct:0}%";
                if (hs.UserCpuPercent.HasValue && hs.SystemCpuPercent.HasValue)
                    cpuLoadText += $" (User {hs.UserCpuPercent.Value:0}% · Sys {hs.SystemCpuPercent.Value:0}%)";
                rows.Add(new TaskbarHoverRow("Load", cpuLoadText));
                rows.Add(new TaskbarHoverRow("Temperature", cpuTemp is { } ct && ct > 0 ? (cpuMeasured ? $"{ct:0}°C" : $"~{ct:0}°C (est.)") : "—"));
                rows.Add(new TaskbarHoverRow("Clock", hs.CpuSpeedGhz is { } ghz && ghz > 0 ? $"{ghz:0.00} GHz" : "—"));
                rows.Add(new TaskbarHoverRow("Uptime", hs.SystemUptimeText));

                rows.Add(new TaskbarHoverRow("", "", TaskbarHoverRowKind.Divider));
                rows.Add(new TaskbarHoverRow(gpuName, "", TaskbarHoverRowKind.Section));
                double? gpuPct = _sample.GpuPercent ?? hs.GpuUsage;
                double? gpuTemp = _sample.GpuTempC ?? (hs.GpuTemp > 0 ? hs.GpuTemp : null);
                rows.Add(new TaskbarHoverRow("Load", $"{gpuPct:0}%"));
                rows.Add(new TaskbarHoverRow("Temperature", gpuTemp is { } gt && gt > 0 ? $"{gt:0}°C" : "—"));
                rows.Add(new TaskbarHoverRow("VRAM", hs.TotalVramGb > 0 ? hs.VramDetailedSummaryText : "—"));
                string cpText = hs.GpuClockMhz > 0 && hs.GpuPowerWatts > 0 ? $"{hs.GpuClockText} · {hs.GpuPowerText}"
                    : hs.GpuClockMhz > 0 ? hs.GpuClockText
                    : hs.GpuPowerWatts > 0 ? hs.GpuPowerText
                    : "—";
                rows.Add(new TaskbarHoverRow("Clock / Power", cpText));
                return rows;
            }

            case TaskbarBlockKind.MemoryDisk:
            {
                var hs = _host.HardwareStats;
                double ramPct = _sample.RamPercent ?? hs.RamUsagePercent;
                double diskPct = _sample.DiskPercent ?? 0;

                rows.Add(new TaskbarHoverRow("MEMORY", "", TaskbarHoverRowKind.Section));
                rows.Add(new TaskbarHoverRow("Used", hs.TotalRamGb > 0 ? $"{hs.UsedRamGb:0.0} / {hs.TotalRamGb:0.0} GB ({ramPct:0}%)" : $"{ramPct:0}%"));
                rows.Add(new TaskbarHoverRow("Available", hs.TotalRamGb > 0 ? hs.RamAvailableGbText : "—"));
                string pressureDetail = hs.RamPressureText;
                if (hs.CommittedRamGb.HasValue && hs.CommitLimitGb.HasValue)
                    pressureDetail += $" · Commit {hs.RamCommittedText}";
                rows.Add(new TaskbarHoverRow("Pressure", pressureDetail));
                rows.Add(new TaskbarHoverRow("Cached", hs.CachedRamGb.HasValue ? hs.RamCachedText : "—"));

                rows.Add(new TaskbarHoverRow("", "", TaskbarHoverRowKind.Divider));
                rows.Add(new TaskbarHoverRow("DISK", "", TaskbarHoverRowKind.Section));
                rows.Add(new TaskbarHoverRow("Active", $"{diskPct:0}%"));
                rows.Add(new TaskbarHoverRow("Read / Write", $"{hs.DiskReadSpeedText} / {hs.DiskWriteSpeedText}"));
                return rows;
            }

            case TaskbarBlockKind.Network:
            {
                var hs = _host.HardwareStats;
                rows.Add(new TaskbarHoverRow(string.IsNullOrWhiteSpace(hs.NetInterfaceName) ? "NETWORK" : hs.NetInterfaceName.Trim(), "", TaskbarHoverRowKind.Section));
                var unit = TaskbarStyle.ParseNetworkUnit(S.TaskbarNetworkUnit);
                string down = TaskbarReadouts.Rate(_sample.NetDownBytesPerSecond ?? hs.NetDownloadBytesPerSec, unit);
                string up = TaskbarReadouts.Rate(_sample.NetUpBytesPerSecond ?? hs.NetUploadBytesPerSec, unit);
                rows.Add(new TaskbarHoverRow("Download", $"{down} (Peak {hs.NetPeakDownloadText})"));
                rows.Add(new TaskbarHoverRow("Upload", $"{up} (Peak {hs.NetPeakUploadText})"));
                rows.Add(new TaskbarHoverRow("Session", $"↓ {hs.NetSessionReceivedText} · ↑ {hs.NetSessionSentText}"));
                var linkParts = new List<string>(2);
                if (!string.IsNullOrWhiteSpace(hs.NetLinkSpeedText) && hs.NetLinkSpeedText != "–") linkParts.Add(hs.NetLinkSpeedText);
                if (hs.NetworkPingMs >= 0) linkParts.Add($"Ping {hs.PingText}");
                rows.Add(new TaskbarHoverRow("Link", linkParts.Count > 0 ? string.Join(" · ", linkParts) : "—"));
                return rows;
            }

            case TaskbarBlockKind.Weather:
            {
                var w = _host.WeatherInfo;
                if (w == null) return null;
                string city = !string.IsNullOrWhiteSpace(S.WeatherCity) ? S.WeatherCity : w.ResolvedCityName;
                string header = !string.IsNullOrWhiteSpace(city) ? $"{city} · {w.Condition}" : w.Condition;
                rows.Add(new TaskbarHoverRow(header, "", TaskbarHoverRowKind.Section));
                rows.Add(new TaskbarHoverRow("Now", $"{w.Temperature:0}°C"));
                rows.Add(new TaskbarHoverRow("Wind", $"{w.WindSpeed:0.0} m/s" + (w.WindGust is { } gust ? $", gusts {gust:0}" : ""), Level: Winds.Index(w.Wind.Level)));
                if (w.WindOutlook is { Level: >= WindLevel.Strong } blow)
                    rows.Add(new TaskbarHoverRow("Strong wind", blow.When, Level: Winds.Index(blow.Level)));
                if (w.DailyList.Count > 0)
                {
                    var today = w.DailyList[0];
                    string todayVal = today.RainProbability > 0
                        ? $"{today.TempRange} · Rain {today.RainProbability}%"
                        : today.TempRange;
                    rows.Add(new TaskbarHoverRow("Today", todayVal));
                }
                if (w.Uv is { } uv)
                    rows.Add(new TaskbarHoverRow("UV index", $"{uv} {AirAndUv.UvName(uv)}" + (w.UvMaxToday > uv ? $" · max {w.UvMaxToday}" : ""), Level: w.UvLevel));
                if (w.AirQuality is { } aqi)
                    rows.Add(new TaskbarHoverRow("Air quality", $"{aqi} {AirAndUv.AqiName(aqi)}", Level: w.AirLevel));
                if (w.HourlyList.Count > 0)
                {
                    var now = DateTime.Now.AddMinutes(-30);
                    var nextHours = w.HourlyList.Where(h => h.Time >= now).Take(4).ToList();
                    if (nextHours.Count == 0) nextHours = w.HourlyList.Take(4).ToList();
                    if (nextHours.Count > 0)
                    {
                        rows.Add(new TaskbarHoverRow("", "", TaskbarHoverRowKind.Divider));
                        rows.Add(new TaskbarHoverRow("NEXT HOURS", "", TaskbarHoverRowKind.Section));
                        foreach (var h in nextHours)
                        {
                            string val = h.RainProbability > 0 ? $"{h.DisplayTemp} · {h.RainProbability}% rain" : h.DisplayTemp;
                            rows.Add(new TaskbarHoverRow(h.DisplayTime, val));
                        }
                    }
                }
                return rows;
            }

            case TaskbarBlockKind.Batteries:
            {
                var devices = _host.TaskbarDeviceBatteries;
                if (devices.Count == 0) return null;
                foreach (var d in devices)
                {
                    string pct = d.Percent is { } p ? $"{p}%" : "—";
                    string state = d.Charging ? " · Charging" : d.Stale ? " · Stale" : "";
                    bool low = !d.Charging && d.Percent is <= 15;
                    rows.Add(new TaskbarHoverRow(d.Name, $"{pct}{state}", TaskbarHoverRowKind.KeyValue, Highlight: low));
                    string via = d.Via ?? "";
                    string history = _host.GetDeviceBatteryHistory(d.Key);
                    string detail = !string.IsNullOrWhiteSpace(via) && !string.IsNullOrWhiteSpace(history)
                        ? $"{via} · {history}"
                        : (!string.IsNullOrWhiteSpace(via) ? via : history);
                    if (!string.IsNullOrWhiteSpace(detail))
                        rows.Add(new TaskbarHoverRow(detail, "", TaskbarHoverRowKind.Muted));
                }
                return rows;
            }

            case TaskbarBlockKind.AiUsage:
            {
                if (_host is not MainViewModel vm) return null;
                var snaps = vm.AiUsageService.Snapshots.Where(s => s.Windows.Count > 0).ToList();
                if (snaps.Count == 0) return null;
                var active = vm.AiAgentActivityService.ActiveSessions;
                for (int i = 0; i < snaps.Count; i++)
                {
                    var s = snaps[i];
                    if (i > 0) rows.Add(new TaskbarHoverRow("", "", TaskbarHoverRowKind.Divider));
                    bool isWaiting = active.Any(a => string.Equals(a.ProviderId, s.ProviderId, StringComparison.OrdinalIgnoreCase) && a.State == AiAgentState.WaitingForInput);
                    bool isWorking = !isWaiting && active.Any(a => string.Equals(a.ProviderId, s.ProviderId, StringComparison.OrdinalIgnoreCase) && a.IsWorking);
                    rows.Add(new TaskbarHoverRow(
                        s.ProviderName.ToUpperInvariant(),
                        isWaiting ? "Waiting for input" : isWorking ? "Working" : "",
                        TaskbarHoverRowKind.Section,
                        IconKey: (S.TaskbarAiMonoIcons ? "ai-mono:" : "ai:") + s.ProviderId,
                        Status: isWaiting ? TaskbarHoverStatus.Waiting : isWorking ? TaskbarHoverStatus.Working : TaskbarHoverStatus.None));
                    foreach (var w in s.Windows)
                    {
                        int leftPct = (int)Math.Round(Math.Clamp((1.0 - w.UsedRatio) * 100.0, 0, 100));
                        string val = !string.IsNullOrEmpty(w.ResetsInText) && w.ResetsInText != "Ready"
                            ? $"{leftPct}% left · {w.ResetsInText.Replace("Renews in ", "")}"
                            : $"{leftPct}% left";
                        rows.Add(new TaskbarHoverRow(w.Label, val, TaskbarHoverRowKind.KeyValue, Highlight: leftPct <= 15));
                    }
                }
                return rows;
            }

            default:
                return null;
        }
    }
}
