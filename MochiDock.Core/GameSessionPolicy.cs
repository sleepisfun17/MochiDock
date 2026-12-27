using System;
using System.Collections.Generic;

namespace MochiDock.Core;

public enum GameCaptureState { Idle, Running, Paused }

public enum GameCaptureAction
{
    None,
    /// <summary>A new session starts.</summary>
    Start,
    /// <summary>The game is still open but no longer in front (Alt+Tab): the session waits.</summary>
    Pause,
    /// <summary>The same game is back in front: the session goes on.</summary>
    Resume,
    /// <summary>The game was closed: the session is over and its summary may be shown.</summary>
    Close,
    /// <summary>The session is over but nothing pops up (left in the background too long, or the PC locked meanwhile).</summary>
    CloseQuietly,
    /// <summary>Another game came to the front: the waiting session is stored quietly and a new one starts.</summary>
    Replace,
}

/// <summary>
/// Decides when a game session starts, waits and ends. A game counts as played while it is in front; switching away only pauses
/// its session as long as its process is alive, so one evening of play is one session and Alt+Tab shows no summary.
/// </summary>
public static class GameSessionPolicy
{
    /// <summary>A game left in the background this long has ended its session.</summary>
    public static readonly TimeSpan MaxAway = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Messages held during the game are shown this long after switching away, so a quick Alt+Tab shows nothing and a game that is
    /// closing gets one card instead of two.
    /// </summary>
    public static readonly TimeSpan MissedCardDelay = TimeSpan.FromSeconds(5);

    /// <param name="inFront">A game is in front now.</param>
    /// <param name="allowed">Capturing is possible: not locked, the display is on and a setting needs it.</param>
    /// <param name="gameAlive">The process of the current session's game is still running.</param>
    /// <param name="sameGame">The game in front is the one of the current session.</param>
    public static GameCaptureAction Decide(GameCaptureState state, bool inFront, bool allowed, bool gameAlive, bool sameGame, TimeSpan away)
    {
        switch (state)
        {
            case GameCaptureState.Running:
                if (!allowed) return GameCaptureAction.Close;
                if (inFront) return GameCaptureAction.None;
                return gameAlive ? GameCaptureAction.Pause : GameCaptureAction.Close;
            case GameCaptureState.Paused:
                if (!allowed || away >= MaxAway) return inFront && allowed ? GameCaptureAction.Replace : GameCaptureAction.CloseQuietly;
                if (inFront) return sameGame ? GameCaptureAction.Resume : GameCaptureAction.Replace;
                return gameAlive ? GameCaptureAction.None : GameCaptureAction.Close;
            default:
                return inFront && allowed ? GameCaptureAction.Start : GameCaptureAction.None;
        }
    }

    /// <summary>Whether the card with the held messages may be shown now, after a game left the front.</summary>
    public static bool MissedCardDue(bool paused, TimeSpan away) => !paused || away >= MissedCardDelay;
}

/// <summary>
/// The numbers of one session, kept while its frame capture is stopped and started again around an Alt+Tab. Thread-safe: the frame
/// capture, the ping and the poll timer all write to it.
/// </summary>
public sealed class GameSessionRecorder
{
    private readonly object _lock = new();
    private readonly GameSessionStats _stats = new();
    private readonly GameSessionTimeline _timeline = new();
    private readonly PingStats _pings = new();
    private readonly Dictionary<string, long> _framesByGame = new(StringComparer.OrdinalIgnoreCase);
    private readonly DateTime _startedAt;

    public GameSessionRecorder(DateTime? startedAt = null) => _startedAt = startedAt ?? DateTime.Now;

    /// <summary>Counts a presented frame for the process that drew it.</summary>
    public void CountFrame(string process)
    {
        if (process.Length == 0) return;
        lock (_lock) _framesByGame[process] = _framesByGame.GetValueOrDefault(process) + 1;
    }

    /// <summary>Adds one frame time. Returns false when it was ignored (a pause, or not a frame time).</summary>
    public bool AddFrame(double frameMs)
    {
        lock (_lock)
        {
            if (!_stats.Add(frameMs)) return false;
            _timeline.AddFrame(frameMs);
            return true;
        }
    }

    /// <summary>Records one ping result (ms, or null when no answer came back).</summary>
    public void AddPing(double? pingMs)
    {
        lock (_lock) { _pings.Add(pingMs); _timeline.AddPing(pingMs); }
    }

    /// <summary>
    /// The finished session's record: the game that produced the most frames, or null when the session was too short or no
    /// frames were captured (for example when the game blocks ETW), so no numbers are shown instead of wrong ones.
    /// </summary>
    public GameSessionRecord? Build(string activeProcess = "", string activeTitle = "")
    {
        lock (_lock)
        {
            var result = _stats.Result();
            if (result == null) return null;
            string process = "";
            long most = 0;
            foreach (var pair in _framesByGame) if (pair.Value > most) { most = pair.Value; process = pair.Key; }
            string game = string.Equals(process, activeProcess, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(activeTitle)
                ? activeTitle : process;
            if (string.IsNullOrWhiteSpace(game)) game = "Game";
            if (game.Length > 60) game = game[..59].TrimEnd() + "…";
            var record = GameSessionRecord.From(game, _startedAt, result);
            record.ApplyPing(_pings.Result());
            record.ApplyTimeline(_timeline);
            return record;
        }
    }
}
