using MochiDock.Core;

public class FrameLimiterTests
{
    [Theory]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(280)]
    public void UpdatesCloseToTheLimitAndNeverAbove(int refreshRate)
    {
        const int seconds = 20;
        var limiter = new FrameLimiter(60);
        limiter.Restart(0);
        int updates = 0;
        double total = 0, last = 0;
        for (int frame = 1; frame <= refreshRate * seconds; frame++)
        {
            double now = frame / (double)refreshRate;
            if (!limiter.TryStep(now, out double elapsed)) { Assert.Equal(0, elapsed); continue; }
            updates++;
            total += elapsed;
            last = now;
        }
        Assert.InRange(updates / (double)seconds, 59, 60);
        Assert.Equal(last, total, 9);                            // no time is lost with the skipped frames
        Assert.InRange(refreshRate * seconds / (double)refreshRate - last, 0, 1 / 60.0);
    }

    [Fact]
    public void JitterOnA60HzMonitorDropsNoFrames()
    {
        var limiter = new FrameLimiter(60);
        limiter.Restart(0);
        var random = new Random(7);
        int updates = 0;
        for (int frame = 1; frame <= 600; frame++)
            if (limiter.TryStep(frame / 60.0 + (random.NextDouble() - 0.5) * 0.002, out _)) updates++;
        Assert.Equal(600, updates);
    }

    [Fact]
    public void AfterAStallMissedUpdatesAreNotMadeUpFor()
    {
        var limiter = new FrameLimiter(60);
        limiter.Restart(0);
        Assert.True(limiter.TryStep(0.004, out _));
        Assert.True(limiter.TryStep(5, out double stalled));
        Assert.Equal(4.996, stalled, 9);
        Assert.False(limiter.TryStep(5.004, out _));
        Assert.False(limiter.TryStep(5.008, out _));
        Assert.True(limiter.TryStep(5.017, out double next));
        Assert.Equal(0.017, next, 9);
    }

    [Fact]
    public void RestartUpdatesOnTheNextFrameWithoutTheIdleTime()
    {
        var limiter = new FrameLimiter(60);
        limiter.Restart(0);
        limiter.TryStep(0.01, out _);
        limiter.Restart(100);
        Assert.True(limiter.TryStep(100.004, out double elapsed));
        Assert.Equal(0.004, elapsed, 9);
    }
}
