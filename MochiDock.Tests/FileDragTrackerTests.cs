using MochiDock.Core;

namespace MochiDock.Tests;

public class FileDragTrackerTests
{
    private static readonly DateTime Start = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime At(int ms) => Start.AddMilliseconds(ms);

    [Fact]
    public void ADragThatPassesByOpensNothing()
    {
        var drag = new FileDragTracker();
        Assert.Equal(FileDragStep.None, drag.Look(At(0), true, false));
        Assert.Equal(FileDragStep.None, drag.Look(At(300), true, false));
        Assert.Equal(FileDragStep.None, drag.Look(At(310), false, false));
        Assert.Equal(FileDragStep.None, drag.Look(At(400), true, false));   // the rest starts again
        Assert.False(drag.IsShown);
    }

    [Fact]
    public void RestingOpensOnceAndMovingOnCloses()
    {
        var drag = new FileDragTracker();
        drag.Look(At(0), true, false);
        Assert.Equal(FileDragStep.Open, drag.Look(At(320), true, false));
        Assert.Equal(FileDragStep.None, drag.Look(At(400), true, true));
        Assert.Equal(FileDragStep.None, drag.Look(At(500), false, true));
        Assert.Equal(FileDragStep.None, drag.Look(At(900), true, true));    // back in time
        Assert.Equal(FileDragStep.None, drag.Look(At(1000), false, true));
        Assert.Equal(FileDragStep.Close, drag.Look(At(1700), false, true));
        Assert.False(drag.IsShown);
        drag.Look(At(2000), true, false);
        Assert.Equal(FileDragStep.Open, drag.Look(At(2320), true, false));
    }

    [Fact]
    public void ADockThatWasAlreadyOpenStaysOpen()
    {
        var drag = new FileDragTracker();
        drag.Look(At(0), true, true);
        Assert.Equal(FileDragStep.Open, drag.Look(At(320), true, true));
        drag.Look(At(400), false, true);
        Assert.Equal(FileDragStep.None, drag.Look(At(1200), false, true));
        Assert.False(drag.IsShown);
    }
}
