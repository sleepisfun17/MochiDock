using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class AudioMixerTests
{
    [Theory]
    [InlineData(-5, 0)]
    [InlineData(42, 42)]
    [InlineData(150, 100)]
    public void ClampVolumePercent_ClampsRange(int input, int expected)
    {
        Assert.Equal(expected, AudioMixer.ClampVolumePercent(input));
    }

    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.55f, 55)]
    [InlineData(1.2f, 100)]
    public void ScalarConversions_RoundTripCleanly(float scalar, int expectedPercent)
    {
        Assert.Equal(expectedPercent, AudioMixer.ScalarToPercent(scalar));
        Assert.InRange(AudioMixer.PercentToScalar(expectedPercent), 0f, 1f);
    }

    [Theory]
    [InlineData(null, "Discord.exe", false, "Discord")]
    [InlineData("@%SystemRoot%\\System32\\AudioSrv.Dll,-202", "svchost", true, "System Sounds")]
    [InlineData("@%SystemRoot%\\System32\\shell32.dll,-1", "spotify.exe", false, "spotify")]
    [InlineData("Mozilla Firefox", "firefox.exe", false, "Mozilla Firefox")]
    [InlineData("", "", false, "App")]
    public void NormalizeAppName_CleansExeAndResourceStrings(
        string? displayName, string? processName, bool isSystem, string expected)
    {
        Assert.Equal(expected, AudioMixer.NormalizeAppName(displayName, processName, isSystem));
    }

    [Fact]
    public void SortSessions_PlacesSystemSoundsLastAndSortsAlphabetically()
    {
        var input = new[]
        {
            new AppAudioSessionInfo("__system__", "System Sounds", 100, false, true),
            new AppAudioSessionInfo("spotify", "Spotify", 80, false, false),
            new AppAudioSessionInfo("discord", "Discord", 60, true, false),
        };

        var sorted = AudioMixer.SortSessions(input);
        Assert.Equal(new[] { "Discord", "Spotify", "System Sounds" }, sorted.Select(s => s.DisplayName));
    }
}
