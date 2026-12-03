using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// Device batteries, this PC's battery and total power live in BatteryViewModel; this file hosts it (IBatteryHost): the
// component power sensors and allowance, the capsule's low-battery notice and the Battery page navigation. Settings,
// UpdateSettings, IsWorkstationLocked and IsDisplayAwake are implemented by the existing public members of MainViewModel.
// The taskbar readout reads the devices through its own host members, forwarded here.
public partial class MainViewModel : IBatteryHost
{
    /// <summary>Device batteries, the header chip, total power and the power log. Created in the constructor.</summary>
    public BatteryViewModel Battery { get; }

    // The capsule notice currently shown is a device's low battery (a click opens the Battery page).
    private bool _noticeIsDevice;

    (double? CpuW, double? MemoryW, double? GpuW) IBatteryHost.SampleComponentPower() => _hardwareService.SamplePower();
    double IBatteryHost.PowerAllowanceWatts => _powerAllowance;
    string? IBatteryHost.PowerAllowanceNote => _powerAllowanceNote;

    // Silent capsule notice in the hardware-notice slot; never expands the island or touches LastActiveCardType.
    void IBatteryHost.ShowDeviceBatteryNotice(DeviceBatteryReading reading)
    {
        if (_hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
            IsNotificationInMainPill || IsPrayerArrivalVisible || IsPrayerReminderVisible || !ShouldShowNotification("Hardware")) return;
        _noticeIsAi = false; _noticeIsAgenda = false; _noticeIsGame = false; _noticeIsDevice = true; _noticeIsWeather = false; _noticeIsUpdate = false;
        _hardwareNoticeText = DeviceBatteryAlertPolicy.Text(reading);
        _hardwareNoticeUntil = DateTimeOffset.UtcNow.AddSeconds(8);
        _hardwareNoticeTimer.Stop(); _hardwareNoticeTimer.Start();
        NotifyHardwareNotice();
    }

    /// <summary>Takes the power log at startup: the allowance it adds to estimates comes from the power components list.</summary>
    public void ConfigurePowerLog(PowerLogService service)
    {
        RecomputePowerAllowance();
        Battery.ConfigurePowerLog(service);
        // First run (empty list): find the board, memory and drives in the background so the estimate reflects this PC.
        if ((_settings.PowerComponents?.Count ?? 0) == 0) _ = DetectPowerComponentsAsync();
    }

    /// <summary>Deliberate user choice (taskbar click): open Hardware → Battery.</summary>
    public void OpenBatteryModule()
    {
        SelectSystemModule("Battery");
        NavigateManually(IslandCardType.Hardware);
        ShowHardware();
    }

    IReadOnlyList<DeviceBatteryReading> ITaskbarReadoutHost.TaskbarDeviceBatteries => Battery.TaskbarDevices;
    string ITaskbarReadoutHost.GetDeviceBatteryHistory(string key) => Battery.GetDeviceHistory(key);
    void ITaskbarReadoutHost.HideDeviceBatteriesOnTaskbar() => Battery.ShowDevicesOnTaskbar = false;
    event Action? ITaskbarReadoutHost.DeviceBatteriesChanged { add => Battery.DevicesChanged += value; remove => Battery.DevicesChanged -= value; }
    event Action? ITaskbarReadoutHost.DeviceBatterySettingsChanged { add => Battery.SettingsChanged += value; remove => Battery.SettingsChanged -= value; }
}
