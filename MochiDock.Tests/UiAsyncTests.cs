using MochiDock.Services;

namespace MochiDock.Tests;

/// <summary>An async click or key handler must never end the app: failures are logged, cancellation is silent.</summary>
[Collection("AppLog")]
public sealed class UiAsyncTests
{
    static List<AppLog.LogEntry> Logged(string area) => AppLog.Recent().Where(e => e.Area == area).ToList();

    [Fact]
    public async Task FailureIsLoggedAsAnErrorAndNotThrown()
    {
        string area = "UiAsyncTest-" + Guid.NewGuid().ToString("N")[..8];
        await UiAsync.RunAsync(async () => { await Task.Yield(); throw new InvalidOperationException("player went away"); }, area, "PlayPause_Click");

        var entry = Assert.Single(Logged(area));
        Assert.Equal("ERROR", entry.Level);
        Assert.Contains("player went away", entry.Message);
        Assert.Contains("PlayPause_Click", entry.Message);
    }

    [Fact]
    public async Task SynchronousFailureBeforeTheFirstAwaitIsCaughtToo()
    {
        string area = "UiAsyncTest-" + Guid.NewGuid().ToString("N")[..8];
        await UiAsync.RunAsync(() => throw new System.Runtime.InteropServices.COMException("clipboard busy"), area);
        Assert.Single(Logged(area));
    }

    [Fact]
    public async Task CancellationIsSilent()
    {
        string area = "UiAsyncTest-" + Guid.NewGuid().ToString("N")[..8];
        await UiAsync.RunAsync(() => Task.FromCanceled(new CancellationToken(true)), area);
        await UiAsync.RunAsync(() => throw new OperationCanceledException(), area);
        Assert.Empty(Logged(area));
    }

    [Fact]
    public async Task SuccessfulWorkRunsOnceAndLogsNothing()
    {
        string area = "UiAsyncTest-" + Guid.NewGuid().ToString("N")[..8];
        int runs = 0;
        await UiAsync.RunAsync(async () => { await Task.Yield(); runs++; }, area);
        Assert.Equal(1, runs);
        Assert.Empty(Logged(area));
    }
}
