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

    [Theory]
    [InlineData(false, 0, 170)]
    [InlineData(false, 8, 170)]
    [InlineData(true, 0, 170)]
    [InlineData(true, 2, 170)]
    [InlineData(true, 4, 222)]
    [InlineData(true, 6, 278)]
    [InlineData(true, 10, 290)]
    public void PreferredCardHeight_GrowsUpToMaxAndClamps(bool mixerOpen, int sessionCount, double expected)
    {
        Assert.Equal(expected, AudioMixer.PreferredCardHeight(mixerOpen, sessionCount));
    }

    [Fact]
    public void SelectNextCycleDevice_CyclesAllWhenEmptyAndOnlySelectedWhenConfigured()
    {
        var devices = new List<(string Id, bool IsDefault)>
        {
            ("spk", true),
            ("mon", false),
            ("hdp", false),
        };

        // Empty filter -> cycles through all devices
        Assert.Equal("mon", AudioMixer.SelectNextCycleDevice(devices, Array.Empty<string>()));

        // Subset filter -> skips "mon" and jumps straight to "hdp"
        Assert.Equal("hdp", AudioMixer.SelectNextCycleDevice(devices, new[] { "spk", "hdp" }));

        // Default is outside the filter -> jumps to the first selected device
        Assert.Equal("mon", AudioMixer.SelectNextCycleDevice(devices, new[] { "mon", "hdp" }));

        // Only 1 device selected and it's already default -> returns null (no-op)
        Assert.Null(AudioMixer.SelectNextCycleDevice(devices, new[] { "spk" }));

        // Only 1 device selected and it's not default -> switches to it
        Assert.Equal("hdp", AudioMixer.SelectNextCycleDevice(devices, new[] { "hdp" }));

        // Selected devices are disconnected -> falls back to cycling all connected devices
        Assert.Equal("mon", AudioMixer.SelectNextCycleDevice(devices, new[] { "missing-1", "missing-2" }));
    }
}
