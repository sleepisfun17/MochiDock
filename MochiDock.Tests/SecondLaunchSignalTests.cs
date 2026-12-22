using MochiDock.Services;

namespace MochiDock.Tests;

public sealed class SecondLaunchSignalTests
{
    private readonly string _name = "Local\\MochiDockTest-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void WithoutARunningCopyNothingIsSent() => Assert.False(SecondLaunchSignal.TrySend(_name));

    [Fact]
    public void AClosedCopyIsNeverSignaled()
    {
        for (int i = 0; i < 200; i++)
        {
            var running = new SecondLaunchSignal(_name);
            running.Listen(() => { });
            running.Dispose();
            Assert.False(SecondLaunchSignal.TrySend(_name));
        }
    }

    [Fact]
    public void EverySecondStartReachesTheRunningCopy()
    {
        using var opened = new SemaphoreSlim(0);
        using (var running = new SecondLaunchSignal(_name))
        {
            Assert.True(SecondLaunchSignal.TrySend(_name));   // still starting: kept until it listens
            running.Listen(() => opened.Release());
            Assert.True(opened.Wait(TimeSpan.FromSeconds(10)));
            Assert.True(SecondLaunchSignal.TrySend(_name));
            Assert.True(opened.Wait(TimeSpan.FromSeconds(10)));
        }
        Assert.False(SecondLaunchSignal.TrySend(_name));   // closed again
    }
}
