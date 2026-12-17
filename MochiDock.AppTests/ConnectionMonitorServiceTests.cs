using MochiDock.Core;
using MochiDock.Services;
using Xunit;

namespace MochiDock.AppTests;

public sealed class ConnectionMonitorServiceTests
{
    private static readonly IReadOnlyList<string> Hosts = ["1.1.1.1", "8.8.8.8"];

    private sealed class Fixture
    {
        public bool PingWorks = true, WindowsTestWorks = true;
        public int WindowsTestCalls;
        public DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);
        public readonly List<ConnectionChange> Changes = new();
        public readonly ConnectionMonitorService Service;

        public Fixture()
        {
            Service = new ConnectionMonitorService(() => Hosts,
                ping: _ => Task.FromResult<PingAnswer?>(PingWorks ? new PingAnswer(20, "1.1.1.1") : null),
                confirm: () => { WindowsTestCalls++; return Task.FromResult(WindowsTestWorks); },
                clock: () => Now);
            Service.Changed += Changes.Add;
        }

        public async Task Rounds(int count)
        {
            for (int i = 0; i < count; i++) { await Service.RoundAsync(); Now = Now.AddSeconds(3); }
        }
    }

    [Fact]
    public async Task ALostConnectionIsAnnouncedOnceAndItsReturnAfterwards()
    {
        var f = new Fixture();
        await f.Rounds(3);
        f.PingWorks = false; f.WindowsTestWorks = false;
        await f.Rounds(4);
        f.PingWorks = true; f.WindowsTestWorks = true;
        await f.Rounds(4);
        Assert.Equal([ConnectionChangeKind.Lost, ConnectionChangeKind.Restored], f.Changes.Select(c => c.Kind));
        Assert.Equal(ConnectionState.Online, f.Service.State);
    }

    [Fact]
    public async Task APingBlockingNetworkIsNotALostConnectionWhenWindowsCanReachItsTestPage()
    {
        var f = new Fixture();
        await f.Rounds(3);
        f.PingWorks = false;   // pings are blocked, the web works
        await f.Rounds(10);
        Assert.Empty(f.Changes);
        Assert.Equal(ConnectionState.Online, f.Service.State);
    }

    [Fact]
    public async Task TheWindowsTestIsNotAskedEveryRound()
    {
        var f = new Fixture();
        await f.Rounds(1);
        f.PingWorks = false;
        await f.Rounds(10);   // 30 s of rounds
        Assert.InRange(f.WindowsTestCalls, 1, 4);
    }

    [Fact]
    public async Task ARoundThatEndsAfterAResetIsNotCounted()
    {
        var gate = new TaskCompletionSource<PingAnswer?>();
        var changes = new List<ConnectionChange>();
        var service = new ConnectionMonitorService(() => Hosts, ping: _ => gate.Task, confirm: () => Task.FromResult(false));
        service.Changed += changes.Add;
        var round = service.RoundAsync();
        service.Reset();
        gate.SetResult(null);
        await round;
        Assert.Equal(ConnectionState.Unknown, service.State);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task StopEndsTheLoopAndForgetsTheState()
    {
        var f = new Fixture();
        await f.Rounds(3);
        Assert.Equal(ConnectionState.Online, f.Service.State);
        f.Service.Start();
        Assert.True(f.Service.IsRunning);
        f.Service.Stop();
        Assert.False(f.Service.IsRunning);
        Assert.Equal(ConnectionState.Unknown, f.Service.State);
    }
}
