using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class PerformancePolicyTests
{
    [Theory]
    [InlineData(null, PerformanceMode.Auto)]
    [InlineData("", PerformanceMode.Auto)]
    [InlineData("Auto", PerformanceMode.Auto)]
    [InlineData("Normal", PerformanceMode.Normal)]
    [InlineData("balanced", PerformanceMode.Normal)]
    [InlineData("LowResource", PerformanceMode.LowResource)]
    [InlineData("low-resource", PerformanceMode.LowResource)]
    public void ParseMode_HandlesKnownAndUnknownValues(string? raw, PerformanceMode expected)
    {
        Assert.Equal(expected, PerformancePolicy.ParseMode(raw));
    }

    [Fact]
    public void IsLowResource_RespectsExplicitModeAndAutoSignals()
    {
        Assert.True(PerformancePolicy.IsLowResource(PerformanceMode.LowResource, batterySaverOn: false, renderTier: 2));
        Assert.False(PerformancePolicy.IsLowResource(PerformanceMode.Normal, batterySaverOn: true, renderTier: 0));
        Assert.False(PerformancePolicy.IsLowResource(PerformanceMode.Auto, batterySaverOn: false, renderTier: 2));
        Assert.True(PerformancePolicy.IsLowResource(PerformanceMode.Auto, batterySaverOn: true, renderTier: 2));
        Assert.True(PerformancePolicy.IsLowResource(PerformanceMode.Auto, batterySaverOn: false, renderTier: 1));
        Assert.True(PerformancePolicy.IsLowResource(PerformanceMode.Auto, batterySaverOn: false, renderTier: 0));
    }

    [Fact]
    public void HardwarePollInterval_AdaptsToGamingStatsAndLowResource()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), PerformancePolicy.HardwarePollInterval(isGaming: true, statsVisible: false, lowResource: false));
        Assert.Equal(TimeSpan.FromSeconds(2), PerformancePolicy.HardwarePollInterval(isGaming: true, statsVisible: false, lowResource: true));
        Assert.Equal(TimeSpan.FromSeconds(1), PerformancePolicy.HardwarePollInterval(isGaming: false, statsVisible: true, lowResource: false));
        Assert.Equal(TimeSpan.FromSeconds(2), PerformancePolicy.HardwarePollInterval(isGaming: false, statsVisible: true, lowResource: true));
        Assert.Equal(TimeSpan.FromSeconds(3), PerformancePolicy.HardwarePollInterval(isGaming: false, statsVisible: false, lowResource: false));
        Assert.Equal(TimeSpan.FromSeconds(8), PerformancePolicy.HardwarePollInterval(isGaming: false, statsVisible: false, lowResource: true));
    }

    [Fact]
    public void ShouldQueryPdhGpu_SkipsWhenNvmlCoversIdleAndThrottlesOtherwise()
    {
        Assert.False(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: true, includeHeavy: false, lowResource: false, secondsSinceLastQuery: 99));
        Assert.True(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: true, includeHeavy: true, lowResource: false, secondsSinceLastQuery: 1.0));
        Assert.False(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, lowResource: false, secondsSinceLastQuery: 2.0));
        Assert.True(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, lowResource: false, secondsSinceLastQuery: 5.0));
        Assert.False(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, lowResource: true, secondsSinceLastQuery: 5.0));
        Assert.True(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, lowResource: true, secondsSinceLastQuery: 8.0));
    }

    [Fact]
    public void ShouldPingNetwork_OnlyWhenStatsOpenOrGameCapturing()
    {
        Assert.False(PerformancePolicy.ShouldPingNetwork(includeHeavy: false, capturingGame: false));
        Assert.True(PerformancePolicy.ShouldPingNetwork(includeHeavy: true, capturingGame: false));
        Assert.True(PerformancePolicy.ShouldPingNetwork(includeHeavy: false, capturingGame: true));
    }

    [Fact]
    public void ShouldCheckWindowState_SkipsWhenAlwaysVisibleAndFullscreenHideOff()
    {
        Assert.False(PerformancePolicy.ShouldCheckWindowState(hideInFullscreen: false, DockVisibilityMode.Always, privacyScreenActive: false));
        Assert.True(PerformancePolicy.ShouldCheckWindowState(hideInFullscreen: true, DockVisibilityMode.Always, privacyScreenActive: false));
        Assert.True(PerformancePolicy.ShouldCheckWindowState(hideInFullscreen: false, DockVisibilityMode.AutoHideMaximized, privacyScreenActive: false));
        Assert.True(PerformancePolicy.ShouldCheckWindowState(hideInFullscreen: false, DockVisibilityMode.Always, privacyScreenActive: true));
    }

    [Fact]
    public void PerformanceMode_IsLocalToThisPc()
    {
        Assert.Contains("PerformanceMode", SettingsTransfer.ThisPcKeys);
    }
}
