using MochiDock.Core;

namespace MochiDock.Tests;

public class QuickControlsPolicyTests
{
    [Theory]
    [InlineData(QuickRadioStatus.On, true)]
    [InlineData(QuickRadioStatus.Off, true)]
    [InlineData(QuickRadioStatus.Unavailable, false)]
    [InlineData(QuickRadioStatus.Denied, false)]
    public void CanToggle_OnlyForARadioWindowsLetsUsChange(QuickRadioStatus status, bool expected) =>
        Assert.Equal(expected, QuickControlsPolicy.CanToggle(status));

    [Theory]
    [InlineData(QuickRadioStatus.On, "On")]
    [InlineData(QuickRadioStatus.Off, "Off")]
    [InlineData(QuickRadioStatus.Unavailable, "Not available")]
    [InlineData(QuickRadioStatus.Denied, "Blocked by Windows")]
    public void RadioStatusText_NamesEveryState(QuickRadioStatus status, string expected) =>
        Assert.Equal(expected, QuickControlsPolicy.RadioStatusText(status));

    [Fact]
    public void RadioLabel_UsesTheProductNames()
    {
        Assert.Equal("Wi-Fi", QuickControlsPolicy.RadioLabel(QuickRadioKind.WiFi));
        Assert.Equal("Bluetooth", QuickControlsPolicy.RadioLabel(QuickRadioKind.Bluetooth));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(49.5, 50)]
    [InlineData(100, 100)]
    [InlineData(250, 100)]
    [InlineData(double.NaN, 0)]
    public void ClampBrightness_KeepsAWholePercentInRange(double value, int expected) =>
        Assert.Equal(expected, QuickControlsPolicy.ClampBrightness(value));

    [Fact]
    public void BrightnessText_ShowsPercentOrTheMissingDisplay()
    {
        Assert.Equal("60%", QuickControlsPolicy.BrightnessText(60));
        Assert.Equal("100%", QuickControlsPolicy.BrightnessText(140));
        Assert.Equal("No built-in display", QuickControlsPolicy.BrightnessText(null));
    }

    [Fact]
    public void BrightnessHint_PointsExternalMonitorsToPowerToys()
    {
        Assert.Contains("PowerToys", QuickControlsPolicy.BrightnessHint(60));
        Assert.Contains("PowerToys", QuickControlsPolicy.BrightnessHint(null));
    }

    [Fact]
    public void HeaderTab_Controls_IsRegisteredAndOptIn()
    {
        var d = HeaderTabOrder.DescriptorOf(HeaderTabId.QuickControls);
        Assert.Equal("Controls", d.Label);
        Assert.Equal("ShowQuickControlsTab", d.SettingPropertyName);
        Assert.True(HeaderTabOrder.TryParse("Controls", out var id));
        Assert.Equal(HeaderTabId.QuickControls, id);
    }
}
