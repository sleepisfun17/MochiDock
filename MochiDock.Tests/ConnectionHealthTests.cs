using MochiDock.Core;

namespace MochiDock.Tests;

public class ConnectionHealthTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Feeds rounds of 3 s each (S = reached, F = failed) and returns every announced change with its round index.</summary>
    static List<(int Round, ConnectionChange Change)> Run(ConnectionHealthTracker tracker, string rounds, int startRound = 0)
    {
        var changes = new List<(int, ConnectionChange)>();
        for (int i = 0; i < rounds.Length; i++)
        {
            var change = tracker.Observe(T0.AddSeconds(3 * (startRound + i)), rounds[i] == 'S');
            if (change.Kind != ConnectionChangeKind.None) changes.Add((startRound + i, change));
        }
        return changes;
    }

    [Fact]
    public void ThreeFailedRoundsInARowAreALostConnection()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "SSSFFF");
        Assert.Single(changes);
        Assert.Equal((5, ConnectionChangeKind.Lost), (changes[0].Round, changes[0].Change.Kind));
        Assert.Equal(ConnectionState.Offline, tracker.State);
    }

    [Fact]
    public void ABlipOfTwoFailedRoundsAnnouncesNothing()
    {
        var tracker = new ConnectionHealthTracker();
        Assert.Empty(Run(tracker, "SSSFFSSSSSSSS"));
        Assert.Equal(ConnectionState.Online, tracker.State);
    }

    [Fact]
    public void ItIsBackAfterThreeGoodRoundsAndSaysHowLongItWasDown()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "SSFFFFFFFSSS");   // fails at rounds 2..8, good again from 9
        Assert.Equal([ConnectionChangeKind.Lost, ConnectionChangeKind.Restored], changes.Select(c => c.Change.Kind));
        Assert.Equal(11, changes[1].Round);
        Assert.Equal(TimeSpan.FromSeconds(3 * 11 - 3 * 2), changes[1].Change.Downtime);   // from the first failed round to the third good one
        Assert.Equal(ConnectionState.Online, tracker.State);
    }

    [Fact]
    public void TwoGoodRoundsInTheMiddleOfAnOutageDoNotRestore()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "SFFFSSFFFSSS");
        Assert.Equal([ConnectionChangeKind.Lost, ConnectionChangeKind.Restored], changes.Select(c => c.Change.Kind));
        Assert.Equal(11, changes[1].Round);
    }

    [Fact]
    public void OfflineFromTheStartIsNotAnAnnouncedLoss()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "FFFFFFSSS");   // no Wi-Fi yet when the app starts, then it connects
        Assert.Empty(changes);
        Assert.Equal(ConnectionState.Online, tracker.State);
    }

    [Fact]
    public void ScatteredTimeoutsAreUnstableAndOnlyWarnOnceInTheCooldown()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "SSFSFSFSFSSS");   // four failures in twelve rounds, never three in a row
        Assert.Equal([ConnectionChangeKind.Unstable], changes.Select(c => c.Change.Kind));
        Assert.Equal(ConnectionState.Unstable, tracker.State);

        // It settles, then turns unstable again a few minutes later: still inside the cooldown, so no second warning.
        Assert.Empty(Run(tracker, "SSSSSSSSSS", 12));
        Assert.Equal(ConnectionState.Online, tracker.State);
        Assert.Empty(Run(tracker, "FSFSFSFS", 22));
        Assert.Equal(ConnectionState.Unstable, tracker.State);
    }

    [Fact]
    public void AnUnstableWarningCanComeAgainAfterTheCooldown()
    {
        var tracker = new ConnectionHealthTracker();
        Assert.Single(Run(tracker, "SSFSFSFSFSSS"));
        Run(tracker, new string('S', 12), 12);
        int later = 12 + 12 + (int)(ConnectionHealthTracker.UnstableCooldown.TotalSeconds / 3);
        Assert.Single(Run(tracker, "FSFSFSFS", later));
    }

    [Fact]
    public void TheOutageFailuresDoNotMakeTheRestoredConnectionLookUnstable()
    {
        var tracker = new ConnectionHealthTracker();
        var changes = Run(tracker, "SSFFFFFFSSSSSS");
        Assert.DoesNotContain(changes, c => c.Change.Kind == ConnectionChangeKind.Unstable);
        Assert.Equal(ConnectionState.Online, tracker.State);
    }

    [Fact]
    public void ResetForgetsEverythingSoTheRoundsAfterSleepAreNotAnAlarm()
    {
        var tracker = new ConnectionHealthTracker();
        Run(tracker, "SSSS");
        tracker.Reset();
        Assert.Equal(ConnectionState.Unknown, tracker.State);
        Assert.Empty(Run(tracker, "FFFFSSS", 10));
    }

    [Theory]
    [InlineData(ConnectionChangeKind.Lost, 0, "Internet connection lost")]
    [InlineData(ConnectionChangeKind.Restored, 42, "Back online · was down 42 s")]
    [InlineData(ConnectionChangeKind.Restored, 185, "Back online · was down 3 min 5 s")]
    [InlineData(ConnectionChangeKind.Restored, 600, "Back online · was down 10 min")]
    [InlineData(ConnectionChangeKind.Restored, 3720, "Back online · was down 1 h 2 min")]
    [InlineData(ConnectionChangeKind.Unstable, 0, "Connection unstable · pings are timing out")]
    public void NoticeWords(ConnectionChangeKind kind, int seconds, string expected) =>
        Assert.Equal(expected, ConnectionNotices.Text(new ConnectionChange(kind, TimeSpan.FromSeconds(seconds))));

    [Theory]
    [InlineData(false, ConnectionState.Online, "Offline")]
    [InlineData(true, ConnectionState.Offline, "No internet")]
    [InlineData(true, ConnectionState.Unstable, "Unstable")]
    [InlineData(true, ConnectionState.Online, "Connected")]
    [InlineData(true, ConnectionState.Unknown, "Connected")]
    public void TheNetworkPageStatusLine(bool adapter, ConnectionState state, string expected) =>
        Assert.Equal(expected, ConnectionNotices.StatusText(adapter, state));
}
