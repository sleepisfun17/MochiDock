using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// What <see cref="BatteryViewModel"/> needs from the app: the settings, whether the PC is in use, the component power sensors
/// and the fixed allowance added to them, and the capsule that shows the silent low-battery notice.
/// </summary>
public interface IBatteryHost
{
    AppSettings Settings { get; }
    void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None);
    bool IsWorkstationLocked { get; }
    bool IsDisplayAwake { get; }
    /// <summary>CPU, memory and GPU power from the hardware sensors; a null part is not available.</summary>
    (double? CpuW, double? MemoryW, double? GpuW) SampleComponentPower();
    /// <summary>The watts added to a desktop estimate for the parts no sensor covers (board, memory, drives, fans).</summary>
    double PowerAllowanceWatts { get; }
    /// <summary>What the allowance is made of, for the estimate's detail line; null for the built-in default.</summary>
    string? PowerAllowanceNote { get; }
    /// <summary>Shows the silent low-battery notice for a device, if the capsule may show one right now.</summary>
    void ShowDeviceBatteryNotice(DeviceBatteryReading reading);
}

/// <summary>
/// Wireless device batteries, this PC's battery and total power: the device list and its settings, the header chip (a battery
/// percentage, or watts with a sparkline on a desktop with no device), the power history the chip and the Battery page share,
/// and the power log. The device service polls; this view model publishes its readings on the UI thread.
/// </summary>
public sealed class BatteryViewModel : INotifyPropertyChanged
{
    // Total power is sampled on every hardware tick (1 s with Stats open, 2 s otherwise; at most once a second while a game makes
    // the tick run every 0.3 s), so the chip and the Battery page share one history that keeps running while other tabs are open.
    // The slack keeps a tick that fires a few milliseconds early from being skipped.
    private static readonly TimeSpan PowerSampleInterval = TimeSpan.FromMilliseconds(900);

    private readonly IBatteryHost _host;
    private readonly Dispatcher _dispatcher;
    private readonly DeviceBatteryAlertPolicy _alertPolicy = new();
    private readonly PowerHistory _powerHistory = new(60);
    private DeviceBatteryService? _devices;
    private PowerLogService? _powerLog;
    private bool _hasSystemBattery;
    private int _systemPercent;
    private bool _systemCharging;
    private DateTime _lastPowerSampleUtc = DateTime.MinValue;

    /// <summary>Create on the UI thread: device readings are published on the dispatcher this runs on.</summary>
    public BatteryViewModel(IBatteryHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dispatcher = Dispatcher.CurrentDispatcher;
        if (BatteryStatus.Read() is { } power) SetSystemPower(power);
    }

    private AppSettings S => _host.Settings;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>Raised on the UI thread after <see cref="Devices"/> or the hidden set changed (the taskbar readout redraws).</summary>
    public event Action? DevicesChanged;
    /// <summary>Raised when a device-battery or power-log setting changed.</summary>
    public event Action? SettingsChanged;
    /// <summary>Raised on the UI thread after each power sample.</summary>
    public event Action? PowerSampled;

    // ---- Wireless devices ----

    public ObservableCollection<DeviceBatteryReading> Devices { get; } = new();
    public string GetDeviceHistory(string key) => _devices?.GetHistorySummary(key) ?? "";

    /// <summary>Devices shown on the taskbar readout and eligible for the low-battery notice (hidden ones stay on the Battery page).</summary>
    public IReadOnlyList<DeviceBatteryReading> TaskbarDevices => DeviceBatteryVisibility.Visible(Devices, S.HiddenDeviceBatteryKeys);
    public bool IsDeviceHidden(string key) => (S.HiddenDeviceBatteryKeys ?? new()).Contains(key, StringComparer.OrdinalIgnoreCase);

    public void SetDeviceHidden(string key, bool hidden)
    {
        if (hidden == IsDeviceHidden(key)) return;
        _host.UpdateSettings(s =>
        {
            var list = s.HiddenDeviceBatteryKeys ??= new();
            if (hidden) list.Add(key); else list.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        });
        DevicesChanged?.Invoke();
        SettingsChanged?.Invoke();
    }

    public bool EnableDevices
    {
        get => S.EnableDeviceBatteries;
        set
        {
            if (S.EnableDeviceBatteries == value) return;
            _host.UpdateSettings(s => s.EnableDeviceBatteries = value);
            OnPropertyChanged();
            ApplyConfiguration();
            SettingsChanged?.Invoke();
        }
    }

    public bool ShowDevicesOnTaskbar
    {
        get => S.ShowDeviceBatteriesOnTaskbar;
        set
        {
            if (S.ShowDeviceBatteriesOnTaskbar == value) return;
            _host.UpdateSettings(s => s.ShowDeviceBatteriesOnTaskbar = value);
            OnPropertyChanged();
            SettingsChanged?.Invoke();
        }
    }

    /// <summary>The plate behind the taskbar readout (stored with the device-battery settings, where it started).</summary>
    public bool ShowTaskbarBackground
    {
        get => S.ShowDeviceBatteryBackground;
        set
        {
            if (S.ShowDeviceBatteryBackground == value) return;
            _host.UpdateSettings(s => s.ShowDeviceBatteryBackground = value);
            OnPropertyChanged();
            SettingsChanged?.Invoke();
        }
    }

    /// <summary>Takes the device service (once, at startup) and starts or pauses it to match the settings and the PC's state.</summary>
    public void ConfigureDevices(DeviceBatteryService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (_devices is not null) _devices.Changed -= OnDevicesPolled;
        _devices = service;
        service.Changed += OnDevicesPolled;
        ApplyConfiguration();
    }

    /// <summary>Runs the device scan only while the feature is on and the PC is in use (unlocked, display awake).</summary>
    public void ApplyConfiguration() => _devices?.Configure(EnableDevices, _host.IsWorkstationLocked || !_host.IsDisplayAwake);

    /// <summary>Manual refresh (tray, taskbar readout, Battery page): scans now; ignored while a scan runs or the feature is off.</summary>
    public Task RefreshDevices() => _devices?.RefreshNow() ?? Task.CompletedTask;

    /// <summary>Refresh after a device arrival or removal, or a resume (debounced by the service).</summary>
    public void RequestDeviceRefresh(TimeSpan delay) => _devices?.RequestRefresh(delay);

    private void OnDevicesPolled() =>
        _dispatcher.BeginInvoke(() => ApplyReadings(_devices?.Latest ?? Array.Empty<DeviceBatteryReading>()));

    /// <summary>Publishes a scan's readings (UI thread): the list, the chip, the taskbar readout and, when due, the low-battery notice.</summary>
    public void ApplyReadings(IReadOnlyList<DeviceBatteryReading> latest)
    {
        Devices.Clear();
        foreach (var reading in latest) Devices.Add(reading);
        NotifyChip();
        DevicesChanged?.Invoke();
        // The policy always sees the readings (so it tracks which device was already announced); only the notice is gated.
        var due = _alertPolicy.Evaluate(DeviceBatteryVisibility.Visible(latest, S.HiddenDeviceBatteryKeys), DateTimeOffset.UtcNow);
        if (due is not null && EnableDevices) _host.ShowDeviceBatteryNotice(due);
    }

    // ---- This PC's battery and the header chip ----

    /// <summary>True on a laptop (Windows reports a system battery); false on a desktop.</summary>
    public bool HasSystemBattery => _hasSystemBattery;

    private BatteryChipInfo Chip => BatteryChipPolicy.Summary(_hasSystemBattery, _systemPercent, _systemCharging, Devices);
    public string ChipLabel => Chip.Label;
    public string ChipText => Chip.Text;
    public double ChipPercent => Chip.Percent ?? 0;
    public bool ChipCharging => Chip.Charging;
    public bool ChipLow => Chip.Percent is <= 15 && !Chip.Charging;
    /// <summary>The header chip shows power (watts and sparkline) instead of a percentage: a desktop with no wireless device to report.</summary>
    public bool ShowPowerChip => Chip.Percent is null;

    private void NotifyChip()
    {
        OnPropertyChanged(nameof(ChipLabel)); OnPropertyChanged(nameof(ChipText)); OnPropertyChanged(nameof(ChipPercent));
        OnPropertyChanged(nameof(ChipCharging)); OnPropertyChanged(nameof(ChipLow)); OnPropertyChanged(nameof(ShowPowerChip));
    }

    /// <summary>A power-state change from Windows (charger, percentage, battery present).</summary>
    public void UpdateSystemPower(PowerState state)
    {
        SetSystemPower(state);
        NotifyChip();
    }

    private void SetSystemPower(PowerState state)
    {
        _systemPercent = state.Percent;
        _systemCharging = state is { HasBattery: true, OnAc: true, Percent: < 100 };
        if (_hasSystemBattery == state.HasBattery) return;
        _hasSystemBattery = state.HasBattery;
        _powerHistory.Clear();   // a laptop's battery rate and a desktop's estimate are different measures
        LatestPower = null;
        _lastPowerSampleUtc = DateTime.MinValue;
        OnPropertyChanged(nameof(HasSystemBattery));
    }

    // ---- Total power ----

    /// <summary>The latest total-power reading; null before the first sample or when nothing can be read.</summary>
    public PowerReading? LatestPower { get; private set; }
    /// <summary>The recent total-power samples, oldest first (up to 60: one to two minutes).</summary>
    public IReadOnlyList<double> PowerSamples => _powerHistory.Samples();
    /// <summary>The same samples with their CPU and GPU parts, for the Battery page's stacked Power chart.</summary>
    public IReadOnlyList<PowerSample> PowerPoints => _powerHistory.Points();
    /// <summary>Slots in the power charts: the history's capacity, so they fill from the right at a fixed step.</summary>
    public int PowerSampleCapacity => _powerHistory.Capacity;
    public string PowerChipText => PowerChip.Text(LatestPower);
    public System.Windows.Media.PointCollection PowerChipSparkPoints { get; private set; } = new();

    /// <summary>
    /// Total power. A laptop on battery: the measured discharge rate (whole-machine draw). Everything else (a desktop, or a laptop
    /// on AC where the rate is the charge rate): an estimate from the CPU, GPU and memory sensors plus the host's allowance.
    /// Null when nothing can be read. Also called from the power log's timer.
    /// </summary>
    private PowerReading? SamplePower()
    {
        bool laptop = _hasSystemBattery;
        var (cpu, memory, gpu) = _host.SampleComponentPower();
        var status = laptop ? BatteryStatus.Read() : null;
        int? rate = laptop ? BatteryPowerReader.ReadRateMilliwatts() : null;
        return PowerSampler.Choose(laptop, status?.OnAc ?? false, rate, cpu, gpu, memory, DateTimeOffset.UtcNow, _host.PowerAllowanceWatts, _host.PowerAllowanceNote);
    }

    /// <summary>Samples total power if the last sample is older than the interval, or right away when <paramref name="force"/> is set (UI thread).</summary>
    public void SamplePowerTick(bool force = false)
    {
        var now = DateTime.UtcNow;
        if (!force && now - _lastPowerSampleUtc < PowerSampleInterval) return;
        _lastPowerSampleUtc = now;
        // A sensor or driver failure must never take the hardware tick down: the chip just shows "-".
        PowerReading? reading;
        try { reading = SamplePower(); }
        catch (Exception ex) { reading = null; AppLog.Warn("Power", ex); }
        ApplyPowerReading(reading);
    }

    private int _powerSampleRunning;

    /// <summary>
    /// Same as <see cref="SamplePowerTick"/> but reads the sensors (NVML, energy meter, battery rate) on a pool thread and
    /// applies the result on the UI thread, so the hardware tick never blocks on a slow driver. One sample at a time.
    /// </summary>
    public void RequestPowerSample(bool force = false)
    {
        var now = DateTime.UtcNow;
        if (!force && now - _lastPowerSampleUtc < PowerSampleInterval) return;
        if (Interlocked.CompareExchange(ref _powerSampleRunning, 1, 0) != 0) return;
        _lastPowerSampleUtc = now;
        _ = Task.Run(() =>
        {
            PowerReading? reading;
            try { reading = SamplePower(); }
            catch (Exception ex) { reading = null; AppLog.Warn("Power", ex); }
            App.BeginOnUI(() =>
            {
                Volatile.Write(ref _powerSampleRunning, 0);
                ApplyPowerReading(reading);
            });
        });
    }

    private void ApplyPowerReading(PowerReading? reading)
    {
        LatestPower = reading;
        if (LatestPower != null) _powerHistory.Add(LatestPower.Watts, LatestPower.CpuW, LatestPower.GpuW);
        if (ShowPowerChip || PowerSampled != null)
        {
            var points = new System.Windows.Media.PointCollection();
            foreach (var (x, y) in PowerChip.SparkPoints(_powerHistory.Samples(), _powerHistory.Capacity)) points.Add(new System.Windows.Point(x, y));
            points.Freeze();
            PowerChipSparkPoints = points;
            OnPropertyChanged(nameof(PowerChipSparkPoints));
        }
        OnPropertyChanged(nameof(LatestPower));
        OnPropertyChanged(nameof(PowerChipText));
        PowerSampled?.Invoke();
    }

    // ---- Power log ----

    public bool EnablePowerLogging
    {
        get => S.EnablePowerLogging;
        set
        {
            if (S.EnablePowerLogging == value) return;
            _host.UpdateSettings(s => s.EnablePowerLogging = value);
            OnPropertyChanged();
            ApplyPowerLogConfiguration();
            SettingsChanged?.Invoke();
        }
    }

    /// <summary>The power log (session energy and history) for the Battery page; null before the app finished starting.</summary>
    public PowerLogService? PowerLog => _powerLog;

    /// <summary>Takes the power log (once, at startup) and starts or stops it to match the setting.</summary>
    public void ConfigurePowerLog(PowerLogService service)
    {
        _powerLog = service ?? throw new ArgumentNullException(nameof(service));
        ApplyPowerLogConfiguration();
    }

    private void ApplyPowerLogConfiguration() => _powerLog?.Configure(EnablePowerLogging, SamplePower);

    /// <summary>Settings were imported or reloaded: refresh every binding and re-apply the device scan and the power log.</summary>
    public void OnSettingsReplaced()
    {
        OnPropertyChanged(string.Empty);
        ApplyConfiguration();
        ApplyPowerLogConfiguration();
        SettingsChanged?.Invoke();
        DevicesChanged?.Invoke();   // the hidden set may have changed
    }
}
