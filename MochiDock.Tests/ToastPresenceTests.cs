using MochiDock.Core;

namespace MochiDock.Tests;

public class ToastPresenceTests
{
    [Fact]
    public void ReportsOnlyTrackedToastsThatLeftActionCenterOnce()
    {
        var presence = new ToastPresence();
        presence.Track(1);
        presence.Track(2);

        Assert.Empty(presence.TakeRemoved(new uint[] { 1, 2, 3 }));
        Assert.Equal(new uint[] { 2 }, presence.TakeRemoved(new uint[] { 1, 3 }));
        Assert.Empty(presence.TakeRemoved(new uint[] { 1 }));
        Assert.Equal(1, presence.Count);
    }

    [Fact]
    public void ClearingActionCenterReportsEveryTrackedToast()
    {
        var presence = new ToastPresence();
        presence.Track(7);
        presence.Track(8);

        Assert.Equal(new uint[] { 7, 8 }, presence.TakeRemoved(Array.Empty<uint>()).OrderBy(x => x));
        Assert.Equal(0, presence.Count);
    }

    [Fact]
    public void NothingTrackedReportsNothing() => Assert.Empty(new ToastPresence().TakeRemoved(Array.Empty<uint>()));
}
