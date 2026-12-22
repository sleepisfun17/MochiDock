using MochiDock.Core;

namespace MochiDock.Tests;

public class ScreenAndMicTests
{
    [Fact]
    public void TheBoxBecomesPixels()
    {
        // A 4K display at 150 %: the view is 2560 × 1440 units.
        (int, int, int, int)? Box(double x1, double y1, double x2, double y2) => ScreenSelection.ToPixels(x1, y1, x2, y2, 2560, 1440, 3840, 2160);
        Assert.Equal((150, 300, 300, 150), Box(100, 200, 300, 300));
        Assert.Equal((150, 300, 300, 150), Box(300, 300, 100, 200));      // dragged the other way
        Assert.Equal((0, 0, 3840, 2160), Box(-50, -50, 9999, 9999));      // the pointer left the display
        Assert.Null(Box(100, 100, 100, 100));                              // a click
        Assert.Null(Box(100, 100, 400, 103));
        Assert.Null(Box(3000, 100, 3300, 400));                            // all of it outside
        Assert.Null(ScreenSelection.ToPixels(0, 0, 100, 100, 0, 0, 3840, 2160));
    }

    [Fact]
    public void TheRestingClockHasRoomBesideMochi()
    {
        Assert.Equal(125, CapsuleWidths.ForClock(10, 14));
        Assert.Equal(148, CapsuleWidths.ForClock(37.2, 14));   // "22:27": a fixed 125 cut its last digit off
    }

    [Fact]
    public void MutedMeansEveryDefaultMicrophone()
    {
        Assert.Null(MicMute.Combine([]));
        Assert.True(MicMute.Combine([true]));
        Assert.True(MicMute.Combine([true, true]));
        Assert.False(MicMute.Combine([true, false]));   // one still hears the user
        Assert.Equal("Microphone muted", MicMute.NoticeText(true));
        Assert.NotEqual(MicMute.NoticeText(true), MicMute.NoticeText(null));
    }

    [Theory]
    [InlineData(MicMute.DefaultHotkey, ScreenSelection.DefaultHotkey)]
    public void TheNewShortcutsAreValidAndDifferent(string mic, string screen)
    {
        Assert.True(HotkeyParser.TryParse(mic, out var a, out _));
        Assert.True(HotkeyParser.TryParse(screen, out var b, out _));
        Assert.Equal((mic, screen), (a.Text, b.Text));
        Assert.NotEqual(a.VirtualKey, b.VirtualKey);
    }
}
