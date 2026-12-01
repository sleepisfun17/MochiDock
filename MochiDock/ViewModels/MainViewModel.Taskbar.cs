using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// The taskbar readout (blocks on the left edge and beside the tray): the settings, the sampler timer and the blocks the widget draws.
public partial class MainViewModel
{
    // The sampler runs only while a CPU, GPU, memory, disk or network item is on; prayer, weather and battery blocks refresh when their own
    // data changes, with no polling. It pauses while the PC is locked or the display is off, and stops with the dock.
    private readonly DispatcherTimer _taskbarTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private TaskbarSample _taskbarSample = new();
    private IReadOnlyList<TaskbarBlock> _taskbarLeftBlocks = Array.Empty<TaskbarBlock>();
    private IReadOnlyList<TaskbarBlock> _taskbarRightBlocks = Array.Empty<TaskbarBlock>();
    private IReadOnlyList<TaskbarBlock> _taskbarBlocks = Array.Empty<TaskbarBlock>();
    private PrayerSchedule? _taskbarSchedule;
    private bool _taskbarStopped;

    /// <summary>The blocks drawn on the left side of the taskbar.</summary>
    public IReadOnlyList<TaskbarBlock> TaskbarLeftBlocks => _taskbarLeftBlocks;

    /// <summary>The blocks drawn on the right side of the taskbar (beside the tray / after task buttons).</summary>
    public IReadOnlyList<TaskbarBlock> TaskbarRightBlocks => _taskbarRightBlocks;

    /// <summary>Combined list of active taskbar blocks (Left then Right).</summary>
    public IReadOnlyList<TaskbarBlock> TaskbarBlocks => _taskbarBlocks;

    /// <summary>Raised on the dispatcher after <see cref="TaskbarLeftBlocks"/> or <see cref="TaskbarRightBlocks"/> changed.</summary>
    public event Action? TaskbarBlocksChanged;

    /// <summary>Raised on the dispatcher after taskbar monitor, placement, zone, font, colour or formatting changed.</summary>
    public event Action? TaskbarStyleChanged;

    public bool TaskbarShowCpuLoad { get => _settings.TaskbarShowCpuLoad; set => SetTaskbarOption(_settings.TaskbarShowCpuLoad, value, v => _settings.TaskbarShowCpuLoad = v); }
    public bool TaskbarShowCpuTemp { get => _settings.TaskbarShowCpuTemp; set => SetTaskbarOption(_settings.TaskbarShowCpuTemp, value, v => _settings.TaskbarShowCpuTemp = v); }
    public bool TaskbarShowGpuLoad { get => _settings.TaskbarShowGpuLoad; set => SetTaskbarOption(_settings.TaskbarShowGpuLoad, value, v => _settings.TaskbarShowGpuLoad = v); }
    public bool TaskbarShowGpuTemp { get => _settings.TaskbarShowGpuTemp; set => SetTaskbarOption(_settings.TaskbarShowGpuTemp, value, v => _settings.TaskbarShowGpuTemp = v); }
    public bool TaskbarShowMemory { get => _settings.TaskbarShowMemory; set => SetTaskbarOption(_settings.TaskbarShowMemory, value, v => _settings.TaskbarShowMemory = v); }
    public bool TaskbarShowDisk { get => _settings.TaskbarShowDisk; set => SetTaskbarOption(_settings.TaskbarShowDisk, value, v => _settings.TaskbarShowDisk = v); }
    public bool TaskbarShowUpload { get => _settings.TaskbarShowUpload; set => SetTaskbarOption(_settings.TaskbarShowUpload, value, v => _settings.TaskbarShowUpload = v); }
    public bool TaskbarShowDownload { get => _settings.TaskbarShowDownload; set => SetTaskbarOption(_settings.TaskbarShowDownload, value, v => _settings.TaskbarShowDownload = v); }
    public bool TaskbarShowPrayer { get => _settings.TaskbarShowPrayer; set => SetTaskbarOption(_settings.TaskbarShowPrayer, value, v => _settings.TaskbarShowPrayer = v); }
    public bool TaskbarShowWeatherTemp { get => _settings.TaskbarShowWeatherTemp; set => SetTaskbarOption(_settings.TaskbarShowWeatherTemp, value, v => _settings.TaskbarShowWeatherTemp = v); }
    public bool TaskbarShowWeatherWind { get => _settings.TaskbarShowWeatherWind; set => SetTaskbarOption(_settings.TaskbarShowWeatherWind, value, v => _settings.TaskbarShowWeatherWind = v); }

    public IReadOnlyList<TaskbarBlockKind> TaskbarBlockOrder => TaskbarReadouts.NormalizeOrder(_settings.TaskbarBlockOrder);

    public TaskbarZone GetTaskbarBlockZone(TaskbarBlockKind kind)
    {
        var map = TaskbarReadouts.ParseZones(_settings.TaskbarBlockZones);
        return TaskbarReadouts.ZoneOf(map, kind);
    }

    public void SetTaskbarBlockZone(TaskbarBlockKind kind, TaskbarZone zone)
    {
        if (GetTaskbarBlockZone(kind) == zone) return;
        _settings.TaskbarBlockZones ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _settings.TaskbarBlockZones[kind.ToString()] = TaskbarStyle.FormatZone(zone);
        SettingsService.Save(_settings);
        RefreshTaskbarBlocks();
        TaskbarStyleChanged?.Invoke();
    }

    public string TaskbarMonitor
    {
        get => _settings.TaskbarMonitor ?? "";
        set
        {
            string trimmed = value?.Trim() ?? "";
            if (string.Equals(_settings.TaskbarMonitor, trimmed, StringComparison.OrdinalIgnoreCase)) return;
            _settings.TaskbarMonitor = trimmed;
            SaveTaskbarStyle(nameof(TaskbarMonitor));
        }
    }

    public string TaskbarPlacement
    {
        get => TaskbarStyle.FormatPlacement(CurrentTaskbarPlacement);
        set
        {
            string normalized = TaskbarStyle.FormatPlacement(TaskbarStyle.ParsePlacement(value));
            if (string.Equals(_settings.TaskbarPlacement, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarPlacement = normalized;
            SaveTaskbarStyle(nameof(TaskbarPlacement));
        }
    }

    public int TaskbarOffsetPx
    {
        get => EffectiveTaskbarOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampOffset(value);
            if (_settings.TaskbarOffsetPx == clamped) return;
            _settings.TaskbarOffsetPx = clamped;
            SaveTaskbarStyle(nameof(TaskbarOffsetPx));
        }
    }

    public int TaskbarLeftOffsetPx
    {
        get => EffectiveTaskbarLeftOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampOffset(value);
            if (_settings.TaskbarLeftOffsetPx == clamped) return;
            _settings.TaskbarLeftOffsetPx = clamped;
            SaveTaskbarStyle(nameof(TaskbarLeftOffsetPx));
        }
    }

    public int TaskbarVerticalOffsetPx
    {
        get => EffectiveTaskbarVerticalOffsetPx;
        set
        {
            int clamped = TaskbarStyle.ClampVerticalOffset(value);
            if (_settings.TaskbarVerticalOffsetPx == clamped) return;
            _settings.TaskbarVerticalOffsetPx = clamped;
            SaveTaskbarStyle(nameof(TaskbarVerticalOffsetPx));
        }
    }

    public string TaskbarFontFamily
    {
        get => _settings.TaskbarFontFamily ?? "";
        set
        {
            string trimmed = value?.Trim() ?? "";
            if (string.Equals(_settings.TaskbarFontFamily, trimmed, StringComparison.Ordinal)) return;
            _settings.TaskbarFontFamily = trimmed;
            SaveTaskbarStyle(nameof(TaskbarFontFamily));
        }
    }

    public double TaskbarFontSize
    {
        get => TaskbarStyle.ClampFontSize(_settings.TaskbarFontSize);
        set
        {
            double clamped = TaskbarStyle.ClampFontSize(value);
            if (Math.Abs(_settings.TaskbarFontSize - clamped) < 0.01) return;
            _settings.TaskbarFontSize = clamped;
            SaveTaskbarStyle(nameof(TaskbarFontSize));
        }
    }

    public bool TaskbarFontBold
    {
        get => _settings.TaskbarFontBold;
        set
        {
            if (_settings.TaskbarFontBold == value) return;
            _settings.TaskbarFontBold = value;
            SaveTaskbarStyle(nameof(TaskbarFontBold));
        }
    }

    public int TaskbarBlockSpacing
    {
        get => TaskbarStyle.ClampBlockSpacing(_settings.TaskbarBlockSpacing);
        set
        {
            int clamped = TaskbarStyle.ClampBlockSpacing(value);
            if (_settings.TaskbarBlockSpacing == clamped) return;
            _settings.TaskbarBlockSpacing = clamped;
            SaveTaskbarStyle(nameof(TaskbarBlockSpacing));
        }
    }

    public bool TaskbarStableWidth
    {
        get => _settings.TaskbarStableWidth;
        set
        {
            if (_settings.TaskbarStableWidth == value) return;
            _settings.TaskbarStableWidth = value;
            SaveTaskbarStyle(nameof(TaskbarStableWidth));
        }
    }

    public string TaskbarLabelColor
    {
        get => TaskbarStyle.NormalizeHexColor(_settings.TaskbarLabelColor);
        set
        {
            string normalized = TaskbarStyle.NormalizeHexColor(value);
            if (string.Equals(_settings.TaskbarLabelColor, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarLabelColor = normalized;
            SaveTaskbarStyle(nameof(TaskbarLabelColor));
        }
    }

    public string TaskbarValueColor
    {
        get => TaskbarStyle.NormalizeHexColor(_settings.TaskbarValueColor);
        set
        {
            string normalized = TaskbarStyle.NormalizeHexColor(value);
            if (string.Equals(_settings.TaskbarValueColor, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarValueColor = normalized;
            SaveTaskbarStyle(nameof(TaskbarValueColor));
        }
    }

    public string TaskbarNetworkArrows
    {
        get => TaskbarStyle.FormatArrowStyle(TaskbarStyle.ParseArrowStyle(_settings.TaskbarNetworkArrows));
        set
        {
            string normalized = TaskbarStyle.FormatArrowStyle(TaskbarStyle.ParseArrowStyle(value));
            if (string.Equals(_settings.TaskbarNetworkArrows, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarNetworkArrows = normalized;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarNetworkArrows));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public string TaskbarNetworkUnit
    {
        get => TaskbarStyle.FormatNetworkUnit(TaskbarStyle.ParseNetworkUnit(_settings.TaskbarNetworkUnit));
        set
        {
            string normalized = TaskbarStyle.FormatNetworkUnit(TaskbarStyle.ParseNetworkUnit(value));
            if (string.Equals(_settings.TaskbarNetworkUnit, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarNetworkUnit = normalized;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarNetworkUnit));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public bool TaskbarSwapNetworkLines
    {
        get => _settings.TaskbarSwapNetworkLines;
        set
        {
            if (_settings.TaskbarSwapNetworkLines == value) return;
            _settings.TaskbarSwapNetworkLines = value;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarSwapNetworkLines));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public bool TaskbarCompactLabels
    {
        get => _settings.TaskbarCompactLabels;
        set
        {
            if (_settings.TaskbarCompactLabels == value) return;
            _settings.TaskbarCompactLabels = value;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarCompactLabels));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public int TaskbarRefreshSeconds
    {
        get => TaskbarStyle.ClampRefreshSeconds(_settings.TaskbarRefreshSeconds);
        set
        {
            int clamped = TaskbarStyle.ClampRefreshSeconds(value);
            if (_settings.TaskbarRefreshSeconds == clamped) return;
            _settings.TaskbarRefreshSeconds = clamped;
            SettingsService.Save(_settings);
            ApplyTaskbarRefreshInterval();
            OnPropertyChanged(nameof(TaskbarRefreshSeconds));
        }
    }

    public string TaskbarBatteryLayout
    {
        get => TaskbarStyle.FormatBatteryLayout(TaskbarStyle.ParseBatteryLayout(_settings.TaskbarBatteryLayout));
        set
        {
            string normalized = TaskbarStyle.FormatBatteryLayout(TaskbarStyle.ParseBatteryLayout(value));
            if (string.Equals(_settings.TaskbarBatteryLayout, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarBatteryLayout = normalized;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarBatteryLayout));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public string TaskbarPrayerDisplay
    {
        get => TaskbarStyle.FormatPrayerDisplay(TaskbarStyle.ParsePrayerDisplay(_settings.TaskbarPrayerDisplay));
        set
        {
            string normalized = TaskbarStyle.FormatPrayerDisplay(TaskbarStyle.ParsePrayerDisplay(value));
            if (string.Equals(_settings.TaskbarPrayerDisplay, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarPrayerDisplay = normalized;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarPrayerDisplay));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public int TaskbarPrayerApproachMinutes
    {
        get => TaskbarStyle.ClampPrayerWindowMinutes(_settings.TaskbarPrayerApproachMinutes);
        set
        {
            int clamped = TaskbarStyle.ClampPrayerWindowMinutes(value);
            if (_settings.TaskbarPrayerApproachMinutes == clamped) return;
            _settings.TaskbarPrayerApproachMinutes = clamped;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarPrayerApproachMinutes));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public int TaskbarPrayerElapsedMinutes
    {
        get => TaskbarStyle.ClampPrayerWindowMinutes(_settings.TaskbarPrayerElapsedMinutes);
        set
        {
            int clamped = TaskbarStyle.ClampPrayerWindowMinutes(value);
            if (_settings.TaskbarPrayerElapsedMinutes == clamped) return;
            _settings.TaskbarPrayerElapsedMinutes = clamped;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarPrayerElapsedMinutes));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public string TaskbarWeatherIcon
    {
        get => TaskbarStyle.FormatWeatherIconStyle(TaskbarStyle.ParseWeatherIconStyle(_settings.TaskbarWeatherIcon));
        set
        {
            string normalized = TaskbarStyle.FormatWeatherIconStyle(TaskbarStyle.ParseWeatherIconStyle(value));
            if (string.Equals(_settings.TaskbarWeatherIcon, normalized, StringComparison.Ordinal)) return;
            _settings.TaskbarWeatherIcon = normalized;
            SettingsService.Save(_settings);
            OnPropertyChanged(nameof(TaskbarWeatherIcon));
            RefreshTaskbarBlocks();
            TaskbarStyleChanged?.Invoke();
        }
    }

    public TaskbarPlacementMode CurrentTaskbarPlacement => TaskbarStyle.ParsePlacement(_settings.TaskbarPlacement);
    public int EffectiveTaskbarOffsetPx => TaskbarStyle.ClampOffset(_settings.TaskbarOffsetPx);
    public int EffectiveTaskbarLeftOffsetPx => TaskbarStyle.ClampOffset(_settings.TaskbarLeftOffsetPx);
    public int EffectiveTaskbarVerticalOffsetPx => TaskbarStyle.ClampVerticalOffset(_settings.TaskbarVerticalOffsetPx);

    public TaskbarAppearance CurrentTaskbarAppearance => new()
    {
        FontFamily = _settings.TaskbarFontFamily ?? "",
        FontSize = TaskbarStyle.ClampFontSize(_settings.TaskbarFontSize),
        Bold = _settings.TaskbarFontBold,
        LabelColorHex = TaskbarStyle.NormalizeHexColor(_settings.TaskbarLabelColor),
        ValueColorHex = TaskbarStyle.NormalizeHexColor(_settings.TaskbarValueColor),
        BlockSpacing = TaskbarStyle.ClampBlockSpacing(_settings.TaskbarBlockSpacing),
        StableWidth = _settings.TaskbarStableWidth,
        BatteryLayout = TaskbarStyle.ParseBatteryLayout(_settings.TaskbarBatteryLayout),
    };

    public void MoveTaskbarBlock(TaskbarBlockKind kind, int delta)
    {
        var next = TaskbarReadouts.MoveBlock(TaskbarBlockOrder, kind, delta);
        if (next.SequenceEqual(TaskbarBlockOrder)) return;
        _settings.TaskbarBlockOrder = next.Select(k => k.ToString()).ToList();
        SettingsService.Save(_settings);
        OnPropertyChanged(nameof(TaskbarBlockOrder));
        RefreshTaskbarBlocks();
        TaskbarStyleChanged?.Invoke();
    }

    private void SaveTaskbarStyle(string propertyName)
    {
        SettingsService.Save(_settings);
        OnPropertyChanged(propertyName);
        TaskbarStyleChanged?.Invoke();
    }

    private void SetTaskbarOption(bool current, bool value, Action<bool> assign, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (current == value) return;
        assign(value);
        SettingsService.Save(_settings);
        OnPropertyChanged(name);
        ApplyTaskbarSampler();
        RefreshTaskbarBlocks();
    }

    /// <summary>Which items are on, their block order, zone, formatting and alert thresholds.</summary>
    private TaskbarOptions BuildTaskbarOptions() => new()
    {
        CpuLoad = _settings.TaskbarShowCpuLoad,
        CpuTemp = _settings.TaskbarShowCpuTemp,
        GpuLoad = _settings.TaskbarShowGpuLoad,
        GpuTemp = _settings.TaskbarShowGpuTemp,
        Memory = _settings.TaskbarShowMemory,
        Disk = _settings.TaskbarShowDisk,
        Upload = _settings.TaskbarShowUpload,
        Download = _settings.TaskbarShowDownload,
        Prayer = _settings.TaskbarShowPrayer && _settings.EnablePrayerTimes,
        WeatherTemp = _settings.TaskbarShowWeatherTemp && _settings.ShowWeatherTab,
        WeatherWind = _settings.TaskbarShowWeatherWind && _settings.ShowWeatherTab,
        Batteries = _settings.EnableDeviceBatteries && _settings.ShowDeviceBatteriesOnTaskbar,
        BlockOrder = TaskbarReadouts.NormalizeOrder(_settings.TaskbarBlockOrder),
        BlockZones = TaskbarReadouts.ParseZones(_settings.TaskbarBlockZones),
        NetworkArrows = TaskbarStyle.ParseArrowStyle(_settings.TaskbarNetworkArrows),
        NetworkUnit = TaskbarStyle.ParseNetworkUnit(_settings.TaskbarNetworkUnit),
        SwapNetworkLines = _settings.TaskbarSwapNetworkLines,
        CompactLabels = _settings.TaskbarCompactLabels,
        BatteryLayout = TaskbarStyle.ParseBatteryLayout(_settings.TaskbarBatteryLayout),
        PrayerDisplay = TaskbarStyle.ParsePrayerDisplay(_settings.TaskbarPrayerDisplay),
        WeatherIconStyle = TaskbarStyle.ParseWeatherIconStyle(_settings.TaskbarWeatherIcon),
        PrayerWarnMinutes = TaskbarStyle.ClampPrayerWindowMinutes(_settings.TaskbarPrayerApproachMinutes),
        PrayerElapsedMinutes = TaskbarStyle.ClampPrayerWindowMinutes(_settings.TaskbarPrayerElapsedMinutes),
        CpuAlert = _settings.CpuAlertThreshold,
        GpuAlert = _settings.GpuAlertThreshold,
        TempAlert = _settings.GpuTempHotThreshold,
        CpuTempAlert = _settings.CpuTempHotThreshold,
        GpuTempAlert = _settings.GpuTempHotThreshold,
    };

    /// <summary>Builds Left and Right preview blocks using live data when present and sample values for unavailable items.</summary>
    public (IReadOnlyList<TaskbarBlock> Left, IReadOnlyList<TaskbarBlock> Right) BuildTaskbarPreview(TaskbarSnapshot sampleFallback)
    {
        var options = BuildTaskbarOptions();
        var live = BuildLiveTaskbarSnapshot(options);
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
            WeatherGlyph = !string.IsNullOrWhiteSpace(live.WeatherGlyph) ? live.WeatherGlyph : sampleFallback.WeatherGlyph,
            WeatherCondition = !string.IsNullOrWhiteSpace(live.WeatherCondition) ? live.WeatherCondition : sampleFallback.WeatherCondition,
            Batteries = live.Batteries.Count > 0 ? live.Batteries : sampleFallback.Batteries,
        };
        return TaskbarReadouts.BuildSplit(merged, options);
    }

    private void ApplyTaskbarRefreshInterval() =>
        _taskbarTimer.Interval = TimeSpan.FromSeconds(TaskbarStyle.ClampRefreshSeconds(_settings.TaskbarRefreshSeconds));

    /// <summary>Hooks the data the prayer, weather and battery blocks follow, and the sampler timer. Called once from the constructor.</summary>
    private void InitializeTaskbar()
    {
        ApplyTaskbarRefreshInterval();
        _taskbarTimer.Tick += (_, _) => TaskbarTick();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CurrentPrayerSchedule)) { HookTaskbarSchedule(); RefreshTaskbarBlocks(); }
            else if (e.PropertyName == nameof(WeatherInfo)) RefreshTaskbarBlocks();
        };
        DeviceBatteriesChanged += RefreshTaskbarBlocks;
        DeviceBatterySettingsChanged += RefreshTaskbarBlocks;
        SettingsChanged += _ => { ApplyTaskbarRefreshInterval(); ApplyTaskbarSampler(); RefreshTaskbarBlocks(); };
        HookTaskbarSchedule();
        ApplyTaskbarSampler();
        RefreshTaskbarBlocks();
    }

    private void HookTaskbarSchedule()
    {
        if (ReferenceEquals(_taskbarSchedule, CurrentPrayerSchedule)) return;
        if (_taskbarSchedule != null) _taskbarSchedule.PropertyChanged -= OnTaskbarScheduleChanged;
        _taskbarSchedule = CurrentPrayerSchedule;
        if (_taskbarSchedule != null) _taskbarSchedule.PropertyChanged += OnTaskbarScheduleChanged;
    }

    private bool _taskbarPrayerUnderOneMinute;

    private void OnTaskbarScheduleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PrayerSchedule.NextPrayer)
            or nameof(PrayerSchedule.CountdownText)
            or nameof(PrayerSchedule.CurrentPrayerElapsedText)
            or nameof(PrayerSchedule.IsDaytime))
        {
            RefreshTaskbarBlocks();
            return;
        }
        if (e.PropertyName == nameof(PrayerSchedule.CountdownFullText))
        {
            bool underOne = CurrentPrayerSchedule?.NextPrayerInstant is not null
                && CurrentPrayerSchedule.TimeUntilNextPrayer is var rem
                && rem > TimeSpan.Zero
                && rem < TimeSpan.FromMinutes(1);
            if (underOne != _taskbarPrayerUnderOneMinute)
            {
                _taskbarPrayerUnderOneMinute = underOne;
                RefreshTaskbarBlocks();
            }
        }
    }

    /// <summary>Starts or stops the sampler timer: it runs only while a sampled item is on and the PC is in use (not locked, display on).</summary>
    private void ApplyTaskbarSampler()
    {
        var options = BuildTaskbarOptions();
        bool wanted = options.NeedsSampler && !_taskbarStopped && !_isWorkstationLocked && _displayAwake;
        if (wanted && !_taskbarTimer.IsEnabled)
        {
            _hardwareService.ResetTaskbarSampling();
            _taskbarTimer.Start();
            TaskbarTick();
        }
        else if (!wanted)
        {
            _taskbarTimer.Stop();
            if (!options.NeedsSampler) _taskbarSample = new TaskbarSample();
        }
    }

    private void TaskbarTick()
    {
        try
        {
            var options = BuildTaskbarOptions();
            if (!options.NeedsSampler || _taskbarStopped) { _taskbarTimer.Stop(); return; }
            _taskbarSample = _hardwareService.SampleTaskbar(options.Needs);
            RefreshTaskbarBlocks();
        }
        catch (Exception ex) { AppLog.Warn("Taskbar", ex); }
    }

    private TaskbarSnapshot BuildLiveTaskbarSnapshot(TaskbarOptions options) => new()
    {
        CpuPercent = _taskbarSample.CpuPercent, CpuTempC = _taskbarSample.CpuTempC, CpuTempMeasured = _taskbarSample.CpuTempMeasured,
        GpuPercent = _taskbarSample.GpuPercent, GpuTempC = _taskbarSample.GpuTempC,
        RamPercent = _taskbarSample.RamPercent, DiskPercent = _taskbarSample.DiskPercent,
        NetDownBytesPerSecond = _taskbarSample.NetDownBytesPerSecond, NetUpBytesPerSecond = _taskbarSample.NetUpBytesPerSecond,
        PrayerName = CurrentPrayerSchedule?.NextPrayer?.Name ?? "",
        PrayerTime = CurrentPrayerSchedule?.NextPrayer?.FormattedTime ?? "",
        PrayerRemaining = CurrentPrayerSchedule?.NextPrayerInstant is not null ? CurrentPrayerSchedule.TimeUntilNextPrayer : null,
        CurrentPrayerName = CurrentPrayerSchedule?.CurrentPrayer?.Name ?? "",
        CurrentPrayerTime = CurrentPrayerSchedule?.CurrentPrayer?.FormattedTime ?? "",
        CurrentPrayerElapsed = CurrentPrayerSchedule?.CurrentPrayerInstant is not null ? CurrentPrayerSchedule.TimeSinceCurrentPrayer : null,
        WeatherTempC = _weatherInfo?.Temperature,
        WindMetersPerSecond = _weatherInfo?.WindSpeed,
        WeatherGlyph = ResolveTaskbarWeatherGlyph(),
        WeatherCondition = _weatherInfo?.Condition ?? "",
        Batteries = options.Batteries
            ? TaskbarDeviceBatteries.Select(r => new TaskbarBattery(Views.Cards.DeviceBatteryRowConverter.Glyph(r.Kind), r.Name, r.Via, r.Percent, r.Charging, r.Stale, r.ReadAtUtc)).ToArray()
            : Array.Empty<TaskbarBattery>(),
    };

    private string ResolveTaskbarWeatherGlyph()
    {
        if (_weatherInfo is null) return "";
        bool isNight = _weatherInfo.IsDay is { } isDay
            ? !isDay
            : (CurrentPrayerSchedule is { } ps && !string.IsNullOrEmpty(ps.TimeZoneId)
                ? !ps.IsDaytime
                : (DateTime.Now.Hour < 6 || DateTime.Now.Hour >= 18));
        return TaskbarReadouts.ResolveWeatherGlyph(_weatherInfo.IconKind, _weatherInfo.WeatherIcon, isNight);
    }

    /// <summary>Rebuilds Left and Right blocks from the latest data and raises <see cref="TaskbarBlocksChanged"/> only when either side differs.</summary>
    public void RefreshTaskbarBlocks()
    {
        var options = BuildTaskbarOptions();
        var snapshot = BuildLiveTaskbarSnapshot(options);
        var (left, right) = TaskbarReadouts.BuildSplit(snapshot, options);
        if (left.SequenceEqual(_taskbarLeftBlocks) && right.SequenceEqual(_taskbarRightBlocks)) return;
        _taskbarLeftBlocks = left;
        _taskbarRightBlocks = right;
        _taskbarBlocks = left.Concat(right).ToArray();
        TaskbarBlocksChanged?.Invoke();
    }

    /// <summary>A left click on a taskbar block: open the matching card (Stats on the CPU, Memory or Network module, Prayer, Weather, or the Battery page).</summary>
    public void OpenTaskbarBlock(TaskbarBlockKind kind)
    {
        switch (kind)
        {
            case TaskbarBlockKind.System: OpenStatsModule("CPU"); break;
            case TaskbarBlockKind.MemoryDisk: OpenStatsModule("Memory"); break;
            case TaskbarBlockKind.Network: OpenStatsModule("Network"); break;
            case TaskbarBlockKind.Prayer: ShowPrayer(); break;
            case TaskbarBlockKind.Weather: ShowWeather(); break;
            case TaskbarBlockKind.Batteries: OpenBatteryModule(); break;
        }
    }

    /// <summary>Hides every item in <paramref name="kind"/> from the taskbar readout.</summary>
    public void HideTaskbarBlock(TaskbarBlockKind kind)
    {
        switch (kind)
        {
            case TaskbarBlockKind.System:
                _settings.TaskbarShowCpuLoad = false;
                _settings.TaskbarShowCpuTemp = false;
                _settings.TaskbarShowGpuLoad = false;
                _settings.TaskbarShowGpuTemp = false;
                OnPropertyChanged(nameof(TaskbarShowCpuLoad));
                OnPropertyChanged(nameof(TaskbarShowCpuTemp));
                OnPropertyChanged(nameof(TaskbarShowGpuLoad));
                OnPropertyChanged(nameof(TaskbarShowGpuTemp));
                break;
            case TaskbarBlockKind.MemoryDisk:
                _settings.TaskbarShowMemory = false;
                _settings.TaskbarShowDisk = false;
                OnPropertyChanged(nameof(TaskbarShowMemory));
                OnPropertyChanged(nameof(TaskbarShowDisk));
                break;
            case TaskbarBlockKind.Network:
                _settings.TaskbarShowUpload = false;
                _settings.TaskbarShowDownload = false;
                OnPropertyChanged(nameof(TaskbarShowUpload));
                OnPropertyChanged(nameof(TaskbarShowDownload));
                break;
            case TaskbarBlockKind.Prayer:
                _settings.TaskbarShowPrayer = false;
                OnPropertyChanged(nameof(TaskbarShowPrayer));
                break;
            case TaskbarBlockKind.Weather:
                _settings.TaskbarShowWeatherTemp = false;
                _settings.TaskbarShowWeatherWind = false;
                OnPropertyChanged(nameof(TaskbarShowWeatherTemp));
                OnPropertyChanged(nameof(TaskbarShowWeatherWind));
                break;
            case TaskbarBlockKind.Batteries:
                ShowDeviceBatteriesOnTaskbar = false;
                return;
        }

        SettingsService.Save(_settings);
        ApplyTaskbarSampler();
        RefreshTaskbarBlocks();
        TaskbarStyleChanged?.Invoke();
    }

    private void OpenStatsModule(string module)
    {
        SelectSystemModule(module);
        NavigateManually(IslandCardType.Hardware);
        ShowHardware();
    }

    private void StopTaskbarSampler()
    {
        _taskbarStopped = true;
        _taskbarTimer.Stop();
    }

    /// <summary>Builds rich, live-updating hover card content for a taskbar block from existing in-memory telemetry and schedules.</summary>
    public TaskbarHoverInfo? BuildTaskbarHoverInfo(TaskbarBlockKind kind, IReadOnlyList<TaskbarBlock> shownBlocks) =>
        TaskbarReadouts.BuildDetailedHoverInfo(kind, shownBlocks, BuildRichHoverRows(kind));

    private IReadOnlyList<TaskbarHoverRow>? BuildRichHoverRows(TaskbarBlockKind kind)
    {
        var rows = new List<TaskbarHoverRow>();
        switch (kind)
        {
            case TaskbarBlockKind.Prayer:
            {
                var ps = CurrentPrayerSchedule;
                if (ps == null || string.IsNullOrEmpty(ps.TimeZoneId)) return null;

                if (ps.NextPrayer is { } next)
                {
                    string daySuffix = string.IsNullOrEmpty(ps.NextPrayerDayText) ? "" : $" {ps.NextPrayerDayText}";
                    rows.Add(new TaskbarHoverRow($"{next.Name} ({next.FormattedTime}{daySuffix})", ps.CountdownFullText, TaskbarHoverRowKind.KeyValue, Highlight: true));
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

                var footerParts = new[] { ps.City, ps.HijriDate, ps.QiblaBearingText }
                    .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, "Qibla unavailable", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (footerParts.Length > 0)
                    rows.Add(new TaskbarHoverRow(string.Join(" · ", footerParts), "", TaskbarHoverRowKind.Muted));
                return rows;
            }

            case TaskbarBlockKind.System:
            {
                var hs = HardwareStats;
                double? cpuPct = _taskbarSample.CpuPercent ?? hs.CpuUsage;
                double? cpuTemp = _taskbarSample.CpuTempC ?? (hs.CpuTemp > 0 ? hs.CpuTemp : null);
                bool cpuMeasured = _taskbarSample.CpuTempC.HasValue ? _taskbarSample.CpuTempMeasured : hs.IsCpuTempMeasured;
                string cpuName = !string.IsNullOrWhiteSpace(hs.CpuName) && hs.CpuName != "CPU" ? hs.CpuName.Trim() : _hardwareService.DetectedCpuName;
                string gpuName = !string.IsNullOrWhiteSpace(hs.GpuName) && hs.GpuName != "GPU" ? hs.GpuName.Trim() : _hardwareService.DetectedGpuName;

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
                double? gpuPct = _taskbarSample.GpuPercent ?? hs.GpuUsage;
                double? gpuTemp = _taskbarSample.GpuTempC ?? (hs.GpuTemp > 0 ? hs.GpuTemp : null);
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
                var hs = HardwareStats;
                double ramPct = _taskbarSample.RamPercent ?? hs.RamUsagePercent;
                double diskPct = _taskbarSample.DiskPercent ?? 0;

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
                var hs = HardwareStats;
                rows.Add(new TaskbarHoverRow(string.IsNullOrWhiteSpace(hs.NetInterfaceName) ? "NETWORK" : hs.NetInterfaceName.Trim(), "", TaskbarHoverRowKind.Section));
                string down = _taskbarSample.NetDownBytesPerSecond is { } d ? HardwareStats.FormatRate(d) : hs.FormattedDownloadSpeed;
                string up = _taskbarSample.NetUpBytesPerSecond is { } u ? HardwareStats.FormatRate(u) : hs.FormattedUploadSpeed;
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
                var w = _weatherInfo;
                if (w == null) return null;
                string header = !string.IsNullOrWhiteSpace(w.ResolvedCityName) ? $"{w.ResolvedCityName} · {w.Condition}" : w.Condition;
                rows.Add(new TaskbarHoverRow(header, "", TaskbarHoverRowKind.Section));
                rows.Add(new TaskbarHoverRow("Now", $"{w.Temperature:0}°C · Wind {w.WindSpeed:0.0} m/s"));
                if (w.DailyList.Count > 0)
                {
                    var today = w.DailyList[0];
                    string todayVal = today.RainProbability > 0
                        ? $"{today.TempRange} · Rain {today.RainProbability}%"
                        : today.TempRange;
                    rows.Add(new TaskbarHoverRow("Today", todayVal));
                }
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
                var devices = TaskbarDeviceBatteries;
                if (devices.Count == 0) return null;
                foreach (var d in devices)
                {
                    string pct = d.Percent is { } p ? $"{p}%" : "—";
                    string state = d.Charging ? " · Charging" : d.Stale ? " · Stale" : "";
                    bool low = !d.Charging && d.Percent is <= 15;
                    rows.Add(new TaskbarHoverRow(d.Name, $"{pct}{state}", TaskbarHoverRowKind.KeyValue, Highlight: low));
                    string via = d.Via ?? "";
                    string history = GetDeviceBatteryHistory(d.Key);
                    string detail = !string.IsNullOrWhiteSpace(via) && !string.IsNullOrWhiteSpace(history)
                        ? $"{via} · {history}"
                        : (!string.IsNullOrWhiteSpace(via) ? via : history);
                    if (!string.IsNullOrWhiteSpace(detail))
                        rows.Add(new TaskbarHoverRow(detail, "", TaskbarHoverRowKind.Muted));
                }
                return rows;
            }

            default:
                return null;
        }
    }
}
