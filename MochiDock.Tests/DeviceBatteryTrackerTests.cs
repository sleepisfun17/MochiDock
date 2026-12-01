using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class DeviceBatteryTrackerTests
{
    private static DeviceBatteryReading MakeReading(int? pct, bool charging = false, bool connected = true) =>
        new("ms:1", "Mouse", BatteryDeviceKind.Mouse, "2.4 GHz", pct, charging, connected, DateTimeOffset.UtcNow);

    [Fact]
    public void SanitizePercent_DropsUnfilledZeroOnFreshOrHighDevice_AllowsRealDrain()
    {
        Assert.Null(DeviceBatteryTracker.SanitizePercent(0, charging: false, connected: true, previousPercent: null));
        Assert.Null(DeviceBatteryTracker.SanitizePercent(0, charging: false, connected: true, previousPercent: 60));
        Assert.Equal(0, DeviceBatteryTracker.SanitizePercent(0, charging: false, connected: true, previousPercent: 5));
        Assert.Equal(0, DeviceBatteryTracker.SanitizePercent(0, charging: true, connected: true, previousPercent: null));
    }

    [Fact]
    public void ProcessReadings_TracksChargeAndAwakeTimeIgnoringSleepGaps()
    {
        var tracker = new DeviceBatteryTracker();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        // Charging sets LastChargedUtc and resets awake time
        tracker.ProcessReadings(new[] { MakeReading(95, charging: true) }, t0);
        // Unplugged 1 minute later -> starts awake tracking
        tracker.ProcessReadings(new[] { MakeReading(95, charging: false) }, t0.AddMinutes(1));
        // 3 minutes later (within MaxAwakeStepSeconds=300) -> accumulates 180s
        tracker.ProcessReadings(new[] { MakeReading(94, charging: false) }, t0.AddMinutes(4));
        // 2 hours later (sleep gap > 300s) -> ignored for awake time
        tracker.ProcessReadings(new[] { MakeReading(94, charging: false) }, t0.AddHours(2).AddMinutes(4));

        var entry = tracker.GetEntry("ms:1");
        Assert.NotNull(entry);
        Assert.Equal(180, entry!.AwakeSeconds);
        Assert.Equal(t0.AddMinutes(1), entry.LastChargedUtc);
        Assert.Equal(94, entry.LastKnownPercent);

        string summary = tracker.FormatSummary("ms:1", t0.AddHours(2).AddMinutes(4));
        Assert.Equal("Charged 2h ago · 3m awake", summary);
    }

    [Fact]
    public void ProcessReadings_DetectsRechargeJumpWhileUnseen()
    {
        var tracker = new DeviceBatteryTracker();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        tracker.ProcessReadings(new[] { MakeReading(20) }, t0);
        tracker.ProcessReadings(new[] { MakeReading(100) }, t0.AddHours(1));

        var entry = tracker.GetEntry("ms:1");
        Assert.NotNull(entry);
        Assert.Equal(t0.AddHours(1), entry!.LastChargedUtc);
        Assert.Equal(0, entry.AwakeSeconds);
    }

    [Fact]
    public void SerializeAndLoadJson_RoundTripsHistory()
    {
        var tracker = new DeviceBatteryTracker();
        var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        tracker.ProcessReadings(new[] { MakeReading(80, charging: true) }, t0);
        tracker.ProcessReadings(new[] { MakeReading(80, charging: false) }, t0.AddMinutes(1));
        tracker.ProcessReadings(new[] { MakeReading(79, charging: false) }, t0.AddMinutes(3));

        string json = tracker.Serialize();
        var restored = new DeviceBatteryTracker();
        restored.LoadJson(json);

        var entry = restored.GetEntry("ms:1");
        Assert.NotNull(entry);
        Assert.Equal(120, entry!.AwakeSeconds);
        Assert.Equal(79, entry.LastKnownPercent);
    }

    [Fact]
    public void FormatTimeHelpers_FormatMinutesHoursDaysCleanly()
    {
        var now = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("Just charged", DeviceBatteryTracker.FormatTimeSinceCharge(now.AddMinutes(-1), now));
        Assert.Equal("15m ago", DeviceBatteryTracker.FormatTimeSinceCharge(now.AddMinutes(-15), now));
        Assert.Equal("5h ago", DeviceBatteryTracker.FormatTimeSinceCharge(now.AddHours(-5), now));
        Assert.Equal("3d ago", DeviceBatteryTracker.FormatTimeSinceCharge(now.AddDays(-3), now));

        Assert.Equal("", DeviceBatteryTracker.FormatAwakeTime(30));
        Assert.Equal("12m", DeviceBatteryTracker.FormatAwakeTime(720));
        Assert.Equal("4h 15m", DeviceBatteryTracker.FormatAwakeTime(4 * 3600 + 15 * 60));
        Assert.Equal("1d 6h", DeviceBatteryTracker.FormatAwakeTime(30 * 3600));
    }
}
