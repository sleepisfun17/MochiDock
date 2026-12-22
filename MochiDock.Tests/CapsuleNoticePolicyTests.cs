using MochiDock.Core;

namespace MochiDock.Tests;

public class CapsuleNoticePolicyTests
{
    [Theory]
    [InlineData(CapsuleNoticeKind.None, true)]
    [InlineData(CapsuleNoticeKind.HardwareAlert, true)]
    [InlineData(CapsuleNoticeKind.SustainedHeat, true)]
    [InlineData(CapsuleNoticeKind.Welcome, false)]
    [InlineData(CapsuleNoticeKind.AiUsage, false)]
    [InlineData(CapsuleNoticeKind.Agenda, false)]
    [InlineData(CapsuleNoticeKind.GameStats, false)]
    [InlineData(CapsuleNoticeKind.DeviceBattery, false)]
    [InlineData(CapsuleNoticeKind.Weather, false)]
    [InlineData(CapsuleNoticeKind.Update, false)]
    [InlineData(CapsuleNoticeKind.Download, false)]
    public void OnlyTheHardwareFamilyNeedsHardwareAlerts(CapsuleNoticeKind kind, bool needs) =>
        Assert.Equal(needs, CapsuleNoticePolicy.NeedsHardwareAlerts(kind));

    [Fact]
    public void TurningHardwareAlertsOffDropsOnlyTheHardwareFamily()
    {
        var dropped = Enum.GetValues<CapsuleNoticeKind>().Where(CapsuleNoticePolicy.IsHardwareAlert).ToArray();
        Assert.Equal(new[] { CapsuleNoticeKind.None, CapsuleNoticeKind.HardwareAlert, CapsuleNoticeKind.SustainedHeat }, dropped);
    }

    [Fact]
    public void OnlyWhatTheUserStartedAndFastingIgnoreTheHardwareMute()
    {
        var kinds = Enum.GetValues<CapsuleNoticeKind>().Where(CapsuleNoticePolicy.IgnoresHardwareMute);
        Assert.Equal([CapsuleNoticeKind.Download, CapsuleNoticeKind.Fasting, CapsuleNoticeKind.Timer, CapsuleNoticeKind.PhoneText], kinds);
    }

    [Theory]
    [InlineData(CapsuleNoticeKind.HardwareAlert, "Open Stats")]
    [InlineData(CapsuleNoticeKind.SustainedHeat, "Open Stats")]
    [InlineData(CapsuleNoticeKind.GameStats, "Open Stats")]
    [InlineData(CapsuleNoticeKind.None, "Open Stats")]
    [InlineData(CapsuleNoticeKind.DeviceBattery, "Open Battery")]
    [InlineData(CapsuleNoticeKind.AiUsage, "Open AI Usage")]
    [InlineData(CapsuleNoticeKind.Weather, "Open Weather")]
    [InlineData(CapsuleNoticeKind.Agenda, "Open Today")]
    [InlineData(CapsuleNoticeKind.Timer, "Open Focus")]
    [InlineData(CapsuleNoticeKind.FxRate, "Open FX rates")]
    [InlineData(CapsuleNoticeKind.LowDisk, "Open Drives")]
    [InlineData(CapsuleNoticeKind.Download, "Open Downloads")]
    [InlineData(CapsuleNoticeKind.Welcome, "Hover or click to explore MochiDock")]
    public void TheToolTipNamesWhereAClickGoes(CapsuleNoticeKind kind, string expected) =>
        Assert.Equal(expected, CapsuleNoticePolicy.ToolTip(kind, canInstallUpdate: false));

    [Fact]
    public void TheUpdateToolTipDependsOnWhetherThisCopyCanInstall()
    {
        Assert.Equal("Click to update MochiDock", CapsuleNoticePolicy.ToolTip(CapsuleNoticeKind.Update, canInstallUpdate: true));
        Assert.Equal("Click to view update details", CapsuleNoticePolicy.ToolTip(CapsuleNoticeKind.Update, canInstallUpdate: false));
    }
}
