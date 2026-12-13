using MochiDock.Core;

namespace MochiDock.Tests;

public class TaskbarFitTests
{
    [Fact]
    public void ComputeFreeSpans_CenteredIconsWithWidgetsAndTray_ComputesExactFreeSpans()
    {
        // 1600px wide taskbar, Widgets at [8..128], centered icons at [400..1200], clock/tray at [1450..1592]
        var spans = TaskbarLayout.ComputeFreeSpans(
            rtl: false,
            taskbarLeft: 0,
            taskbarRight: 1600,
            trayLeft: 1450,
            trayRight: 1592,
            gapPx: 10,
            widgetsButton: (8, 128),
            taskButtons: (400, 1200));

        // Left: from 128+10=138 to 400-10=390 => 252
        Assert.Equal(252, spans.LeftFreePx);
        // Right: from 1200+10=1210 to 1450-10=1440 => 230
        Assert.Equal(230, spans.RightFreePx);
    }

    [Fact]
    public void ComputeFreeSpans_IconsCoverWholeBar_ReturnsZero()
    {
        var spans = TaskbarLayout.ComputeFreeSpans(
            rtl: false,
            taskbarLeft: 0,
            taskbarRight: 1280,
            trayLeft: 1180,
            trayRight: 1272,
            gapPx: 8,
            widgetsButton: (8, 100),
            taskButtons: (90, 1185));

        Assert.Equal(0, spans.LeftFreePx);
        Assert.Equal(0, spans.RightFreePx);
    }

    [Fact]
    public void ComputeFreeSpans_RtlTaskbar_MirrorsSides()
    {
        var spans = TaskbarLayout.ComputeFreeSpans(
            rtl: true,
            taskbarLeft: 0,
            taskbarRight: 1600,
            trayLeft: 8,
            trayRight: 150,
            gapPx: 10,
            widgetsButton: (1470, 1592),
            taskButtons: (400, 1200));

        // Left zone (on right edge): from 1200+10=1210 to 1470-10=1460 => 250
        Assert.Equal(250, spans.LeftFreePx);
        // Right zone (beside tray on left): from 150+10=160 to 400-10=390 => 230
        Assert.Equal(230, spans.RightFreePx);
    }

    [Fact]
    public void FitBlocks_ShrinksStepByStepAndHidesWhenTooNarrow()
    {
        // 3 blocks: full = 300px (100/block), compact = 210px (70/block)
        static int Measure(int count, bool compact) => count * (compact ? 70 : 100);

        // Step 1: fits as-is
        var s1 = TaskbarLayout.FitBlocks(320, 3, preferCompactLabels: false, Measure);
        Assert.Equal(new TaskbarFitResult(3, false, false), s1);

        // Step 2: fits with compact labels
        var s2 = TaskbarLayout.FitBlocks(220, 3, preferCompactLabels: false, Measure);
        Assert.Equal(new TaskbarFitResult(3, true, false), s2);

        // Step 3: drops trailing blocks (2 * 70 = 140 <= 150)
        var s3 = TaskbarLayout.FitBlocks(150, 3, preferCompactLabels: false, Measure);
        Assert.Equal(new TaskbarFitResult(2, true, false), s3);

        // Step 4: hides when even 1 compact block (70) doesn't fit
        var s4 = TaskbarLayout.FitBlocks(50, 3, preferCompactLabels: false, Measure);
        Assert.Equal(new TaskbarFitResult(0, true, true), s4);
    }

    [Fact]
    public void FitBlocks_AppliesHysteresisWhenExpandingBack()
    {
        static int Measure(int count, bool compact) => count * (compact ? 70 : 100);

        // Previously shrunk to 2 compact blocks; available is 215px (barely > 210px, but < 210 + 12 hysteresis)
        var stayShrunk = TaskbarLayout.FitBlocks(215, 3, preferCompactLabels: false, Measure, previousBlockCount: 2, previousCompact: true, hysteresisPx: 12);
        Assert.Equal(2, stayShrunk.BlockCount);

        // Once available reaches 222px (>= 210 + 12), it expands back to 3 compact blocks
        var expand = TaskbarLayout.FitBlocks(222, 3, preferCompactLabels: false, Measure, previousBlockCount: 2, previousCompact: true, hysteresisPx: 12);
        Assert.Equal(3, expand.BlockCount);
    }
}
