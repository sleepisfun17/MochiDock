using MochiDock.Core;
using Step = MochiDock.Core.NotificationAccessWatch.Step;

public class NotificationAccessWatchTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AllowingItLaterConnectsOnce()
    {
        var watch = new NotificationAccessWatch();
        Assert.Null(watch.Allowed);
        Assert.Equal(Step.Lost, watch.Update(false, T0));
        Assert.Equal(Step.None, watch.Update(false, T0.AddSeconds(5)));
        Assert.Equal(Step.Connect, watch.Update(true, T0.AddSeconds(10)));
        Assert.True(watch.Allowed);
        Assert.Equal(Step.None, watch.Update(true, T0.AddSeconds(15)));
        Assert.Equal(Step.Lost, watch.Update(false, T0.AddSeconds(20)));
        Assert.Equal(Step.Connect, watch.Update(true, T0.AddSeconds(25)));
    }

    [Fact]
    public void AllowedFromTheStartConnectsAtOnce() => Assert.Equal(Step.Connect, new NotificationAccessWatch().Update(true, T0));

    [Fact]
    public void WindowsIsAskedEveryFewSeconds()
    {
        var watch = new NotificationAccessWatch();
        Assert.True(watch.IsCheckDue(T0));
        watch.Update(true, T0);
        Assert.False(watch.IsCheckDue(T0.AddSeconds(4)));
        Assert.True(watch.IsCheckDue(T0.AddSeconds(5)));
        Assert.True(watch.IsCheckDue(T0.AddHours(-1)));   // the clock was set back
    }
}
