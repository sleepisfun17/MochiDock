using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class DesktopCompanionTests
{
    [Theory]
    [InlineData(null, CompanionSize.Medium)]
    [InlineData("", CompanionSize.Medium)]
    [InlineData("small", CompanionSize.Small)]
    [InlineData("SMALL", CompanionSize.Small)]
    [InlineData("large", CompanionSize.Large)]
    [InlineData("Medium", CompanionSize.Medium)]
    [InlineData("unknown", CompanionSize.Medium)]
    public void ParseSize_NormalizesAndDefaults(string? input, CompanionSize expected)
    {
        Assert.Equal(expected, DesktopCompanion.ParseSize(input));
    }

    [Fact]
    public void MascotDimensions_PreserveExpectedSizes()
    {
        Assert.Equal((56, 49), DesktopCompanion.MascotDimensions(CompanionSize.Small));
        Assert.Equal((76, 66), DesktopCompanion.MascotDimensions(CompanionSize.Medium));
        Assert.Equal((96, 83), DesktopCompanion.MascotDimensions(CompanionSize.Large));
    }

    [Fact]
    public void OverflowPadding_ScalesWithCompanionSize()
    {
        Assert.Equal((22, 26, 22, 16), DesktopCompanion.OverflowPadding(CompanionSize.Small));
        Assert.Equal((30, 34, 30, 20), DesktopCompanion.OverflowPadding(CompanionSize.Medium));
        Assert.Equal((38, 42, 38, 24), DesktopCompanion.OverflowPadding(CompanionSize.Large));
    }

    [Fact]
    public void DefaultPosition_PlacesAtBottomRightWithMargin()
    {
        var primary = new CompanionRect(0, 0, 1920, 1040);
        var (x, y) = DesktopCompanion.DefaultPosition(primary, 104, 92, marginPx: 28);
        Assert.Equal(1920 - 104 - 28, x);
        Assert.Equal(1040 - 92 - 28, y);
    }

    [Fact]
    public void ClampToMonitors_KeepsInBoundsAndPicksNearestMonitor()
    {
        var primary = new CompanionRect(0, 0, 1920, 1040);
        var secondary = new CompanionRect(1920, 0, 1920, 1040);
        var monitors = new[] { primary, secondary };

        // Inside secondary stays on secondary
        var (x1, y1) = DesktopCompanion.ClampToMonitors(2500, 300, 104, 92, monitors, primary);
        Assert.Equal((2500, 300), (x1, y1));

        // Off top-left of primary clamps to primary margin
        var (x2, y2) = DesktopCompanion.ClampToMonitors(-100, -50, 104, 92, monitors, primary, marginPx: 8);
        Assert.Equal((8, 8), (x2, y2));

        // Off bottom-right of secondary clamps to secondary margin
        var (x3, y3) = DesktopCompanion.ClampToMonitors(4000, 1200, 104, 92, monitors, primary, marginPx: 8);
        Assert.Equal((3840 - 104 - 8, 1040 - 92 - 8), (x3, y3));

        // Disconnected secondary falls back to primary
        var (x4, y4) = DesktopCompanion.ClampToMonitors(2500, 300, 104, 92, new[] { primary }, primary, marginPx: 8);
        Assert.Equal((1920 - 104 - 8, 300), (x4, y4));
    }

    [Theory]
    [InlineData(100, 100, 103, 103, false)] // distance ~4.24 < 5
    [InlineData(100, 100, 105, 100, true)]  // distance 5 >= 5
    [InlineData(100, 100, 104, 104, true)]  // distance ~5.65 >= 5
    public void IsDragGesture_RespectsThreshold(int sx, int sy, int cx, int cy, bool expected)
    {
        Assert.Equal(expected, DesktopCompanion.IsDragGesture(sx, sy, cx, cy, thresholdPx: 5));
    }

    [Theory]
    [InlineData(true, false, false, false, true, true)]
    [InlineData(false, false, false, false, true, false)]
    [InlineData(true, true, false, false, true, false)]
    [InlineData(true, false, true, false, true, false)]
    [InlineData(true, false, false, true, true, false)]
    [InlineData(true, false, false, false, false, false)]
    public void ShouldShow_EnforcesAllVisibilityGuards(
        bool enabled, bool gaming, bool fullscreen, bool locked, bool awake, bool expected)
    {
        Assert.Equal(expected, DesktopCompanion.ShouldShow(enabled, gaming, fullscreen, locked, awake));
    }

    [Fact]
    public void ShouldPlaceBubbleBelow_FlipsNearTop()
    {
        Assert.True(DesktopCompanion.ShouldPlaceBubbleBelow(mascotTopPx: 40, bubbleHeightPx: 50, monitorWorkTopPx: 0));
        Assert.False(DesktopCompanion.ShouldPlaceBubbleBelow(mascotTopPx: 200, bubbleHeightPx: 50, monitorWorkTopPx: 0));
    }

    [Fact]
    public void BubbleLayout_CentresTheBubbleAndTailOnTheMascot()
    {
        var (left, tailX) = DesktopCompanion.BubbleLayout(1000, 200, 0, 1920, 8, 12, 7);
        Assert.Equal(900, left);
        Assert.Equal(100, tailX);
    }

    [Fact]
    public void BubbleLayout_NearTheLeftEdgeKeepsTheBubbleOnScreenAndPointsTheTailAtTheMascot()
    {
        var (left, tailX) = DesktopCompanion.BubbleLayout(60, 200, 0, 1920, 8, 12, 7);
        Assert.Equal(8, left);
        Assert.Equal(52, tailX);

        // Mascot almost at the edge: the tail stops at the straight part of the edge, past the corner.
        (left, tailX) = DesktopCompanion.BubbleLayout(5, 200, 0, 1920, 8, 12, 7);
        Assert.Equal(8, left);
        Assert.Equal(19, tailX);
    }

    [Fact]
    public void BubbleLayout_NearTheRightEdgeKeepsTheBubbleOnScreenAndPointsTheTailAtTheMascot()
    {
        var (left, tailX) = DesktopCompanion.BubbleLayout(1880, 200, 0, 1920, 8, 12, 7);
        Assert.Equal(1712, left);
        Assert.Equal(168, tailX);

        (left, tailX) = DesktopCompanion.BubbleLayout(1918, 200, 0, 1920, 8, 12, 7);
        Assert.Equal(1712, left);
        Assert.Equal(181, tailX);
    }

    [Fact]
    public void BubbleLayout_ABubbleNarrowerThanTheMascotStaysCentred()
    {
        var (left, tailX) = DesktopCompanion.BubbleLayout(500, 40, 0, 1920, 8, 12, 7);
        Assert.Equal(480, left);
        Assert.Equal(20, tailX);

        // Too narrow for a straight edge past both corners: the tail sits in the middle.
        (left, tailX) = DesktopCompanion.BubbleLayout(500, 30, 0, 1920, 8, 12, 7);
        Assert.Equal(485, left);
        Assert.Equal(15, tailX);
    }

    [Fact]
    public void CompanionSpeech_PettingLinesAndTruncateWork()
    {
        Assert.Equal("Hehe~", CompanionSpeech.PettingLine(MascotKind.Mochi, dizzy: false, index: 0));
        Assert.Equal("Purr~", CompanionSpeech.PettingLine(MascotKind.Kuro, dizzy: false, index: 0));
        Assert.Equal("Nya~", CompanionSpeech.PettingLine(MascotKind.Shiro, dizzy: false, index: 1));
        Assert.Equal("Whoa, spinning~!", CompanionSpeech.PettingLine(MascotKind.Mochi, dizzy: true, index: -3));

        Assert.Equal("Hello · World", CompanionSpeech.Truncate("  Hello\r\nWorld  ", 50));
        string longText = new string('a', 120);
        string truncated = CompanionSpeech.Truncate(longText, 20);
        Assert.Equal(20, truncated.Length);
        Assert.EndsWith("…", truncated);
    }

    [Fact]
    public void SettingsTransfer_MarksCompanionCoordinatesLocalOnly()
    {
        Assert.Contains("CompanionLeft", SettingsTransfer.LocalOnlyKeys);
        Assert.Contains("CompanionTop", SettingsTransfer.LocalOnlyKeys);
    }
}
