using MochiDock.Core;
using static MochiDock.Core.GameCaptureAction;
using static MochiDock.Core.GameCaptureState;

public class GameSessionPolicyTests
{
    static GameCaptureAction Decide(GameCaptureState state, bool front, bool allowed = true, bool alive = true, bool same = true, double minutesAway = 1) =>
        GameSessionPolicy.Decide(state, front, allowed, alive, same, TimeSpan.FromMinutes(minutesAway));

    [Fact]
    public void AltTabPausesAndComingBackResumes()
    {
        Assert.Equal(Start, Decide(Idle, front: true));
        Assert.Equal(None, Decide(Running, front: true));
        Assert.Equal(Pause, Decide(Running, front: false));
        Assert.Equal(None, Decide(Paused, front: false));
        Assert.Equal(Resume, Decide(Paused, front: true));
    }

    [Fact]
    public void ClosingTheGameEndsTheSessionFromTheFrontAndFromTheBackground()
    {
        Assert.Equal(Close, Decide(Running, front: false, alive: false));
        Assert.Equal(Close, Decide(Paused, front: false, alive: false));
    }

    [Fact]
    public void ALongTimeAwayOrALockedPcEndsAWaitingSessionQuietly()
    {
        Assert.Equal(None, Decide(Paused, front: false, minutesAway: 29.9));
        Assert.Equal(CloseQuietly, Decide(Paused, front: false, minutesAway: 30));
        Assert.Equal(Replace, Decide(Paused, front: true, minutesAway: 30));
        Assert.Equal(CloseQuietly, Decide(Paused, front: false, allowed: false));
        Assert.Equal(CloseQuietly, Decide(Paused, front: true, allowed: false));
    }

    [Fact]
    public void AnotherGameStartsItsOwnSession() => Assert.Equal(Replace, Decide(Paused, front: true, same: false));

    [Fact]
    public void NothingStartsWhileCapturingIsNotAllowed()
    {
        Assert.Equal(None, Decide(Idle, front: true, allowed: false));
        Assert.Equal(None, Decide(Idle, front: false));
        Assert.Equal(Close, Decide(Running, front: true, allowed: false));
    }

    [Fact]
    public void HeldMessagesWaitAFewSecondsOnlyWhileTheGameIsStillOpen()
    {
        Assert.True(GameSessionPolicy.MissedCardDue(false, TimeSpan.Zero));
        Assert.False(GameSessionPolicy.MissedCardDue(true, TimeSpan.FromSeconds(4.9)));
        Assert.True(GameSessionPolicy.MissedCardDue(true, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void OneRecorderKeepsBothHalvesOfAPausedSession()
    {
        var started = new DateTime(2026, 12, 27, 20, 0, 0);
        var recorder = new GameSessionRecorder(started);
        void Play(int frames) { for (int i = 0; i < frames; i++) { recorder.CountFrame("game"); recorder.AddFrame(10); } }
        Play(4000);
        Assert.Null(recorder.Build());   // 40 seconds: too short on its own
        Assert.False(recorder.AddFrame(120_000));   // the time away is not a frame
        Play(4000);
        var record = recorder.Build("game", "The Game")!;
        Assert.Equal(80, record.Seconds, 0.1);
        Assert.Equal(8000, record.Frames);
        Assert.Equal(started, record.StartedAt);
        Assert.Equal(100, record.MinFps, 0.5);
        Assert.Equal("The Game", record.Game);
        Assert.Equal("game", recorder.Build("browser", "A page")!.Game);
    }
}
