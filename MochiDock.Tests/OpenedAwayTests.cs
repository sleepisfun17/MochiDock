using MochiDock.Core;

namespace MochiDock.Tests;

public class OpenedAwayTests
{
    private static readonly IntPtr Browser = 1, Taskbar = 2, Mail = 3, Dock = 9;
    private static readonly TimeSpan Later = TimeSpan.FromSeconds(3);

    private static OpenedAwayStep Look(OpenedAway watch, TimeSpan since, IntPtr front, bool pressed = false, bool over = false, bool open = true) =>
        watch.Look(since, open, over, pressed, front, Dock);

    [Fact]
    public void AClickInTheWindowThatWasAlreadyInFrontCloses()
    {
        var watch = new OpenedAway(Browser);
        Assert.Equal(OpenedAwayStep.Wait, Look(watch, Later, Browser));
        Assert.Equal(OpenedAwayStep.Close, Look(watch, Later, Browser, pressed: true));
    }

    [Fact]
    public void AnotherWindowInFrontClosesButTheTaskbarOfTheClickDoesNot()
    {
        var watch = new OpenedAway(Browser);
        Assert.Equal(OpenedAwayStep.Wait, Look(watch, TimeSpan.FromMilliseconds(100), Taskbar));
        Assert.Equal(OpenedAwayStep.Wait, Look(watch, Later, Taskbar));
        Assert.Equal(OpenedAwayStep.Wait, Look(watch, Later, IntPtr.Zero));
        Assert.Equal(OpenedAwayStep.Wait, Look(watch, Later, Dock));
        Assert.Equal(OpenedAwayStep.Close, Look(watch, Later, Mail));
    }

    [Fact]
    public void OnTheDockTheUsualRulesTakeOver()
    {
        var watch = new OpenedAway(Browser);
        Assert.Equal(OpenedAwayStep.Stop, Look(watch, Later, Browser, pressed: true, over: true));
        Assert.Equal(OpenedAwayStep.Stop, Look(watch, Later, Browser, pressed: true, open: false));
    }
}
