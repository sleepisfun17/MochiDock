using MochiDock.Core;

namespace MochiDock.Tests;

public class GameDetectionPolicyTests
{
    [Fact]
    public void IsMediaPlayingFromApp_BrowserPlayingYouTube_ReturnsTrue()
    {
        bool result = GameDetectionPolicy.IsMediaPlayingFromApp(
            isMediaPlaying: true,
            mediaAppSource: "Zen Browser",
            mediaSessionIdentity: "zen.exe",
            foregroundProcessName: "zen",
            foregroundWindowTitle: "YouTube — Zen Browser",
            isKnownGameDir: false);

        Assert.True(result);
    }

    [Fact]
    public void IsMediaPlayingFromApp_KnownGameDir_StillCountsAsGame()
    {
        bool result = GameDetectionPolicy.IsMediaPlayingFromApp(
            isMediaPlaying: true,
            mediaAppSource: "Media",
            mediaSessionIdentity: "VALORANT-Win64-Shipping.exe",
            foregroundProcessName: "VALORANT-Win64-Shipping",
            foregroundWindowTitle: "VALORANT",
            isKnownGameDir: true);

        Assert.False(result);
    }

    [Fact]
    public void IsMediaPlayingFromApp_UnrelatedForegroundApp_ReturnsFalse()
    {
        bool result = GameDetectionPolicy.IsMediaPlayingFromApp(
            isMediaPlaying: true,
            mediaAppSource: "Spotify",
            mediaSessionIdentity: "Spotify.exe",
            foregroundProcessName: "SomeGame",
            foregroundWindowTitle: "SomeGame",
            isKnownGameDir: false);

        Assert.False(result);
    }

    [Fact]
    public void ShouldDetectBorderlessFullscreen_LowFpsAndLowGpu_ReturnsFalse()
    {
        bool result = GameDetectionPolicy.ShouldDetectBorderlessFullscreen(
            isFullscreenOrBorderless: true,
            currentFps: 10,
            fpsTargetPid: 1234,
            foregroundPid: 1234,
            gpuLoad: 5f,
            isQunsBusy: false);

        Assert.False(result);
    }

    [Fact]
    public void ShouldDetectBorderlessFullscreen_RealFpsOnTargetPid_ReturnsTrue()
    {
        bool result = GameDetectionPolicy.ShouldDetectBorderlessFullscreen(
            isFullscreenOrBorderless: true,
            currentFps: 15,
            fpsTargetPid: 1234,
            foregroundPid: 1234,
            gpuLoad: 5f,
            isQunsBusy: false);

        Assert.True(result);
    }

    [Fact]
    public void ShouldDetectExclusiveFullscreen_RequiresNonExcludedNonMediaForeground()
    {
        Assert.True(GameDetectionPolicy.ShouldDetectExclusiveFullscreen(true, false, false));
        Assert.False(GameDetectionPolicy.ShouldDetectExclusiveFullscreen(true, true, false));
        Assert.False(GameDetectionPolicy.ShouldDetectExclusiveFullscreen(true, false, true));
    }

    [Theory]
    [InlineData("zen.exe", "zen")]
    [InlineData("  PotPlayer64.EXE  ", "PotPlayer64")]
    [InlineData("", "")]
    public void NormalizeProcessName_StripsExeAndWhitespace(string input, string expected)
    {
        Assert.Equal(expected, GameDetectionPolicy.NormalizeProcessName(input));
    }
}
