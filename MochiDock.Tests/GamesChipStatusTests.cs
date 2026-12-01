using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class GamesChipStatusTests
{
    [Fact]
    public void Format_ShowsPinnedWhenNoGameAndPinned()
    {
        var (text, tip) = GamesChipStatus.Format("", "", 0, isPinned: true);
        Assert.Equal("Pinned", text);
        Assert.Contains("pinned", tip, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Format_ShowsIdleWhenNoGameAndNotPinned()
    {
        var (text, tip) = GamesChipStatus.Format("", "", 0, isPinned: false);
        Assert.Equal("Idle", text);
        Assert.Contains("Waiting for a game", tip);
    }

    [Fact]
    public void Format_ShowsFpsAndTitleWhenGameRunningWithFps()
    {
        var (text, tip) = GamesChipStatus.Format("valorant.exe", "VALORANT", 240, isPinned: true);
        Assert.Equal("240 FPS", text);
        Assert.Equal("VALORANT · 240 FPS", tip);
    }

    [Fact]
    public void Format_FallsBackToProcessNameAndRunningWhenFpsZero()
    {
        var (text, tip) = GamesChipStatus.Format("eldenring.exe", "", 0, isPinned: false);
        Assert.Equal("Running", text);
        Assert.Equal("eldenring.exe · Running", tip);
    }
}
