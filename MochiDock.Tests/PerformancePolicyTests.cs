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
        Assert.Equal(TimeSpan.FromSeconds(4), PerformancePolicy.HardwarePollInterval(isGaming: false, statsVisible: false, lowResource: true));
    }

    // Readings older than 5 s, or further apart, count as missing: an 8 s interval once switched every alert off without a word.
    [Fact]
    public void HardwareAlertsStillFireAtEveryPollInterval()
    {
        foreach (bool gaming in new[] { false, true })
        foreach (bool stats in new[] { false, true })
        foreach (bool low in new[] { false, true })
        {
            var interval = PerformancePolicy.HardwarePollInterval(gaming, stats, low);
            Assert.True(interval < PerformancePolicy.ReadingFreshness);

            var policy = new HardwareAlertPolicy();
            var start = DateTimeOffset.Parse("2026-12-29T00:00:00Z");
            bool fired = false;
            for (var at = start; at <= start.AddSeconds(20); at += interval + TimeSpan.FromMilliseconds(100))
                fired |= policy.Evaluate("cpu", new AlertReading(97, "test counter", at), 90, at);
            Assert.True(fired, $"No alert at {interval}");
        }
    }

    [Fact]
    public void ShouldQueryPdhGpu_OnlyWithoutNvmlOrWithStatsOpen()
    {
        Assert.False(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: true, includeHeavy: false, secondsSinceLastQuery: 99));
        Assert.True(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: true, includeHeavy: true, secondsSinceLastQuery: 1.0));
        Assert.False(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, secondsSinceLastQuery: 0.3));
        // Every poll in a game (1 s, with some timer jitter) reads the GPU load on a PC without NVML.
        Assert.True(PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable: false, includeHeavy: false, secondsSinceLastQuery: 0.98));
    }

    [Fact]
    public void ALeftoverPdhReadingNeverReplacesNvml()
    {
        Assert.False(PerformancePolicy.UsesPdhGpu(nvmlAvailable: true, includeHeavy: false));
        Assert.True(PerformancePolicy.UsesPdhGpu(nvmlAvailable: true, includeHeavy: true));
        Assert.True(PerformancePolicy.UsesPdhGpu(nvmlAvailable: false, includeHeavy: false));
    }

    [Fact]
    public void TheLyricLineKeepsMovingWhileTheDockIsCollapsed()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(50), PerformancePolicy.MediaTimelineInterval(mediaCardVisible: true, lyricLineShown: false));
        Assert.Equal(TimeSpan.FromMilliseconds(100), PerformancePolicy.MediaTimelineInterval(mediaCardVisible: false, lyricLineShown: true));
        Assert.Equal(TimeSpan.FromSeconds(1), PerformancePolicy.MediaTimelineInterval(mediaCardVisible: false, lyricLineShown: false));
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
