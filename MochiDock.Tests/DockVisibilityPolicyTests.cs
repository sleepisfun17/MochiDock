using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class DockVisibilityPolicyTests
{
    [Theory]
    [InlineData(null, DockVisibilityMode.Always)]
    [InlineData("", DockVisibilityMode.Always)]
    [InlineData("always", DockVisibilityMode.Always)]
    [InlineData("AutoHide", DockVisibilityMode.AutoHide)]
    [InlineData("auto-hide", DockVisibilityMode.AutoHide)]
    [InlineData("AutoHideMaximized", DockVisibilityMode.AutoHideMaximized)]
    [InlineData("auto-hide-maximized", DockVisibilityMode.AutoHideMaximized)]
    [InlineData("MascotOnly", DockVisibilityMode.MascotOnly)]
    [InlineData("mascot-only", DockVisibilityMode.MascotOnly)]
    [InlineData("MinimalDot", DockVisibilityMode.MinimalDot)]
    [InlineData("minimal-dot", DockVisibilityMode.MinimalDot)]
    [InlineData("dot", DockVisibilityMode.MinimalDot)]
    [InlineData("unknown", DockVisibilityMode.Always)]
    public void Parse_MapsInputsAndDefaultsToAlways(string? raw, DockVisibilityMode expected)
    {
        Assert.Equal(expected, DockVisibilityPolicy.Parse(raw));
    }

    [Fact]
    public void Normalize_ReturnsCanonicalEnumName()
    {
        Assert.Equal("AutoHideMaximized", DockVisibilityPolicy.Normalize("auto-hide-maximized"));
        Assert.Equal("Always", DockVisibilityPolicy.Normalize("invalid"));
    }

    [Theory]
    [InlineData(DockVisibilityMode.Always, false, false, false, false, false)]
    [InlineData(DockVisibilityMode.Always, false, false, true, false, false)]
    [InlineData(DockVisibilityMode.AutoHide, false, false, false, false, true)]
    [InlineData(DockVisibilityMode.AutoHide, true, false, false, false, false)]
    [InlineData(DockVisibilityMode.AutoHide, false, true, false, false, false)]
    [InlineData(DockVisibilityMode.AutoHide, false, false, false, true, false)]
    [InlineData(DockVisibilityMode.AutoHideMaximized, false, false, false, false, false)]
    [InlineData(DockVisibilityMode.AutoHideMaximized, false, false, true, false, true)]
    [InlineData(DockVisibilityMode.AutoHideMaximized, false, true, true, false, false)]
    [InlineData(DockVisibilityMode.MascotOnly, false, false, false, false, true)]
    [InlineData(DockVisibilityMode.MascotOnly, true, false, false, false, false)]
    [InlineData(DockVisibilityMode.MascotOnly, false, false, false, true, false)]
    [InlineData(DockVisibilityMode.MinimalDot, false, false, false, false, false)]
    [InlineData(DockVisibilityMode.MinimalDot, false, false, true, false, false)]
    public void ShouldHideCompactDock_EvaluatesAllModesAndOverrides(
        DockVisibilityMode mode,
        bool isExpanded,
        bool isPeeking,
        bool isForegroundMaximized,
        bool isNoticeActive,
        bool expectedHide)
    {
        Assert.Equal(
            expectedHide,
            DockVisibilityPolicy.ShouldHideCompactDock(mode, isExpanded, isPeeking, isForegroundMaximized, isNoticeActive));
    }

    [Theory]
    [InlineData(960, 0, 0, 0, 1920, true)]
    [InlineData(960, 4, 0, 0, 1920, true)]
    [InlineData(960, 5, 0, 0, 1920, false)]
    [InlineData(1920, 2, 1920, 0, 1920, true)]
    [InlineData(1919, 2, 1920, 0, 1920, false)]
    [InlineData(500, -1, 0, 0, 1920, false)]
    public void IsCursorInTopPeekZone_RespectsMonitorWorkAreaAndZoneHeight(
        double cursorX,
        double cursorY,
        double workLeft,
        double workTop,
        double workWidth,
        bool expected)
    {
        Assert.Equal(
            expected,
            DockVisibilityPolicy.IsCursorInTopPeekZone(cursorX, cursorY, workLeft, workTop, workWidth));
    }

    [Theory]
    [InlineData(DockVisibilityMode.Always, false, false)]
    [InlineData(DockVisibilityMode.AutoHide, false, false)]
    [InlineData(DockVisibilityMode.MinimalDot, false, true)]
    [InlineData(DockVisibilityMode.MinimalDot, true, false)]
    public void ShouldUseMinimalDot_OnlyWhenInMinimalDotWithoutActiveAlert(
        DockVisibilityMode mode,
        bool hasActiveAlert,
        bool expected)
    {
        Assert.Equal(expected, DockVisibilityPolicy.ShouldUseMinimalDot(mode, hasActiveAlert));
    }

    [Theory]
    [InlineData("left", 0.0)]
    [InlineData("Left", 0.0)]
    [InlineData("right", 1.0)]
    [InlineData("Right", 1.0)]
    [InlineData("center", null)]
    [InlineData("centre", null)]
    [InlineData(null, null)]
    public void PresetHorizontalRatio_ReturnsExpectedRatio(string? preset, double? expected)
    {
        Assert.Equal(expected, DockVisibilityPolicy.PresetHorizontalRatio(preset));
    }
}
