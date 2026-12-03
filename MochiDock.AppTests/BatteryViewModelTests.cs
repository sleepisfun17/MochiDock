using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>
/// The battery view model against a fake host: settings changes go through the host, a scan's readings reach the list, the chip,
/// the taskbar and (once, when low and visible) the capsule notice, and total power is sampled from the host's sensors. Each test
/// starts from a known PC (desktop or laptop), so the machine running the tests does not matter.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class BatteryViewModelTests(WpfFixture wpf)
{
    private sealed class FakeHost : IBatteryHost
    {
        public AppSettings Settings { get; } = new();
        public int Saves { get; private set; }
        public bool IsWorkstationLocked { get; set; }
        public bool IsDisplayAwake { get; set; } = true;
        public (double? CpuW, double? MemoryW, double? GpuW) Power { get; set; } = (40, null, 100);
        public bool SensorFails { get; set; }
        public double PowerAllowanceWatts => 30;
        public string? PowerAllowanceNote => null;
        public List<DeviceBatteryReading> Notices { get; } = new();

        public void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None) { change(Settings); Saves++; }
        public (double? CpuW, double? MemoryW, double? GpuW) SampleComponentPower() =>
            SensorFails ? throw new InvalidOperationException("sensor") : Power;
        public void ShowDeviceBatteryNotice(DeviceBatteryReading reading) => Notices.Add(reading);
    }

    private static DeviceBatteryReading Device(string key, int? percent, bool charging = false, BatteryDeviceKind kind = BatteryDeviceKind.Mouse) =>
        new(key, key + " name", kind, "2.4 GHz", percent, charging, Connected: true, DateTimeOffset.UtcNow);

    private static BatteryViewModel Desktop(FakeHost host)
    {
        var vm = new BatteryViewModel(host);
        vm.UpdateSystemPower(new PowerState(HasBattery: false, OnAc: true, Percent: 0));
        return vm;
    }

    [Fact]
    public void TurningDevicesOnSavesAndTellsListeners() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.EnableDeviceBatteries = false;
        var vm = Desktop(host);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        int settingsChanged = 0;
        vm.SettingsChanged += () => settingsChanged++;

        vm.EnableDevices = true;
        vm.EnableDevices = true;   // no change: no second save

        Assert.True(host.Settings.EnableDeviceBatteries);
        Assert.Equal(1, host.Saves);
        Assert.Equal(1, settingsChanged);
        Assert.Contains(nameof(BatteryViewModel.EnableDevices), changed);
    });

    [Fact]
    public void ReadingsReachTheListTheChipAndTheTaskbar() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        Assert.True(vm.ShowPowerChip);
        Assert.Equal("PSU", vm.ChipText);
        int devicesChanged = 0;
        vm.DevicesChanged += () => devicesChanged++;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.ApplyReadings(new[] { Device("mouse", 64), Device("keyboard", 38, kind: BatteryDeviceKind.Keyboard) });

        Assert.Equal(2, vm.Devices.Count);
        Assert.Equal(2, vm.TaskbarDevices.Count);
        Assert.Equal(1, devicesChanged);
        Assert.False(vm.ShowPowerChip);
        Assert.Equal("38%", vm.ChipText);   // the lowest device
        Assert.Contains(nameof(BatteryViewModel.ChipText), changed);
        Assert.Contains(nameof(BatteryViewModel.ShowPowerChip), changed);
        Assert.Empty(host.Notices);
    });

    [Fact]
    public void ALowDeviceIsAnnouncedOnceUntilItRecovers() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.EnableDeviceBatteries = true;
        var vm = Desktop(host);

        vm.ApplyReadings(new[] { Device("mouse", 12) });
        vm.ApplyReadings(new[] { Device("mouse", 11) });

        var notice = Assert.Single(host.Notices);
        Assert.Equal("mouse", notice.Key);
        Assert.True(vm.ChipLow);

        vm.ApplyReadings(new[] { Device("mouse", 80, charging: true) });
        vm.ApplyReadings(new[] { Device("mouse", 14) });
        Assert.Equal(2, host.Notices.Count);
    });

    [Fact]
    public void NoNoticeWhileTheFeatureIsOffOrTheDeviceIsHidden() => wpf.Run(() =>
    {
        var host = new FakeHost();
        host.Settings.EnableDeviceBatteries = false;
        var vm = Desktop(host);
        vm.ApplyReadings(new[] { Device("mouse", 10) });
        Assert.Empty(host.Notices);

        host.Settings.EnableDeviceBatteries = true;
        vm.SetDeviceHidden("keyboard", true);
        vm.ApplyReadings(new[] { Device("keyboard", 9, kind: BatteryDeviceKind.Keyboard) });
        Assert.Empty(host.Notices);
        Assert.Single(vm.Devices);        // hidden devices stay on the Battery page
        Assert.Empty(vm.TaskbarDevices);  // but leave the taskbar
    });

    [Fact]
    public void HidingADeviceIsCaseInsensitiveAndSavedOnce() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        vm.ApplyReadings(new[] { Device("Mouse", 64) });
        int devicesChanged = 0, settingsChanged = 0;
        vm.DevicesChanged += () => devicesChanged++;
        vm.SettingsChanged += () => settingsChanged++;

        vm.SetDeviceHidden("Mouse", true);
        vm.SetDeviceHidden("mouse", true);   // already hidden

        Assert.True(vm.IsDeviceHidden("MOUSE"));
        Assert.Empty(vm.TaskbarDevices);
        Assert.Equal(1, host.Saves);
        Assert.Equal((1, 1), (devicesChanged, settingsChanged));

        vm.SetDeviceHidden("mouse", false);
        Assert.False(vm.IsDeviceHidden("Mouse"));
        Assert.Empty(host.Settings.HiddenDeviceBatteryKeys!);
    });

    [Fact]
    public void ALaptopChipShowsTheSystemBattery() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = new BatteryViewModel(host);

        vm.UpdateSystemPower(new PowerState(HasBattery: true, OnAc: true, Percent: 72));

        Assert.True(vm.HasSystemBattery);
        Assert.False(vm.ShowPowerChip);
        Assert.Equal("Battery", vm.ChipLabel);
        Assert.Equal(72, vm.ChipPercent);
        Assert.True(vm.ChipCharging);

        vm.UpdateSystemPower(new PowerState(HasBattery: true, OnAc: false, Percent: 9));
        Assert.True(vm.ChipLow);
        Assert.False(vm.ChipCharging);
    });

    [Fact]
    public void ADesktopEstimatesPowerFromTheHostSensors() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        int sampled = 0;
        vm.PowerSampled += () => sampled++;

        vm.SamplePowerTick();
        vm.SamplePowerTick();   // within the interval: skipped
        vm.SamplePowerTick(force: true);

        Assert.Equal(2, sampled);
        Assert.Equal(2, vm.PowerSamples.Count);
        Assert.NotNull(vm.LatestPower);
        Assert.Equal(PowerSource.Estimated, vm.LatestPower!.Source);
        Assert.Equal(40, vm.LatestPower.CpuW);
        Assert.Equal(100, vm.LatestPower.GpuW);
        Assert.Equal(170, vm.LatestPower.Watts);   // CPU + GPU + the host's 30 W allowance
        Assert.NotEqual("-", vm.PowerChipText);
        Assert.True(vm.PowerChipSparkPoints.IsFrozen);
    });

    [Fact]
    public void ASensorFailureLeavesNoReadingAndDoesNotThrow() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        vm.SamplePowerTick(force: true);
        Assert.NotNull(vm.LatestPower);

        host.SensorFails = true;
        vm.SamplePowerTick(force: true);

        Assert.Null(vm.LatestPower);
        Assert.Single(vm.PowerSamples);   // the failed sample adds nothing
    });

    [Fact]
    public void SwitchingBetweenLaptopAndDesktopClearsThePowerHistory() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        vm.SamplePowerTick(force: true);
        Assert.Single(vm.PowerSamples);

        vm.UpdateSystemPower(new PowerState(HasBattery: true, OnAc: true, Percent: 90));

        Assert.Empty(vm.PowerSamples);
        Assert.Null(vm.LatestPower);
    });

    [Fact]
    public void ReplacedSettingsRefreshEveryBinding() => wpf.Run(() =>
    {
        var host = new FakeHost();
        var vm = Desktop(host);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        int settingsChanged = 0, devicesChanged = 0;
        vm.SettingsChanged += () => settingsChanged++;
        vm.DevicesChanged += () => devicesChanged++;

        vm.OnSettingsReplaced();

        Assert.Contains(string.Empty, changed);
        Assert.Equal((1, 1), (settingsChanged, devicesChanged));
        Assert.Equal(0, host.Saves);
    });
}
