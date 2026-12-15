using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class DeviceBatteryContainerDedupeTests
{
    [Fact]
    public void Collapse_MergesSameContainerIdEvenWhenNamesDiffer()
    {
        var cid = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var readings = new[]
        {
            new DeviceBatteryReading("bt:1", "MX Master 3S BLE", BatteryDeviceKind.Mouse, "Bluetooth", 70, false, true, now, ContainerId: cid),
            new DeviceBatteryReading("logi:1", "MX Master 3S", BatteryDeviceKind.Mouse, "USB cable", 72, true, true, now, ContainerId: cid),
        };

        var collapsed = DeviceBatteryDedupe.Collapse(readings);

        var only = Assert.Single(collapsed);
        Assert.Equal("logi:1", only.Key);
    }

    [Fact]
    public void Collapse_KeepsDistinctContainerIdsSeparateEvenWithSameName()
    {
        var now = DateTimeOffset.UtcNow;
        var readings = new[]
        {
            new DeviceBatteryReading("bt:1", "Wireless Mouse", BatteryDeviceKind.Mouse, "Bluetooth", 80, false, true, now, ContainerId: Guid.NewGuid()),
            new DeviceBatteryReading("bt:2", "Wireless Mouse", BatteryDeviceKind.Mouse, "Bluetooth", 45, false, true, now, ContainerId: Guid.NewGuid()),
        };

        var collapsed = DeviceBatteryDedupe.Collapse(readings);

        Assert.Equal(2, collapsed.Count);
    }
}
