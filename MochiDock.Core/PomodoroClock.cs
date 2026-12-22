namespace MochiDock.Core;

public enum PomodoroPhase
{
    Stopped,
    Working,
    Break,
    Paused
}

/// <summary>Deadline-based Pomodoro timer logic (free of UI timer drift and sleep skew).</summary>
public sealed class PomodoroClock
{
    private readonly Func<DateTimeOffset> _clock;
    private TimeSpan _remainingTime = TimeSpan.FromMinutes(25);
    private TimeSpan _totalDuration = TimeSpan.FromMinutes(25);
    private PomodoroPhase _state = PomodoroPhase.Stopped;
    private PomodoroPhase _previousRunningState = PomodoroPhase.Working;
    private DateTimeOffset? _endsAtUtc;

    public PomodoroClock(Func<DateTimeOffset>? clock = null)
    {
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public PomodoroPhase State => _state;
    public TimeSpan RemainingTime => RefreshRemaining();
    public TimeSpan TotalDuration => _totalDuration;
    /// <summary>A focus session that is running or paused (not a break).</summary>
    public bool IsWork => _state == PomodoroPhase.Working || (_state == PomodoroPhase.Paused && _previousRunningState == PomodoroPhase.Working);
    /// <summary>How much of the current session has passed, without the pauses.</summary>
    public TimeSpan Elapsed => IsActive ? _totalDuration - RefreshRemaining() : TimeSpan.Zero;

    private int _defaultMinutes = FocusLengths.DefaultFocus;
    /// <summary>The length the timer shows and starts with when nothing runs.</summary>
    public int DefaultMinutes
    {
        get => _defaultMinutes;
        set
        {
            _defaultMinutes = Math.Max(1, value);
            if (_state == PomodoroPhase.Stopped) Reset();
        }
    }

    public bool IsActive => _state != PomodoroPhase.Stopped;
    public bool IsRunning => _state == PomodoroPhase.Working || _state == PomodoroPhase.Break;

    private TimeSpan RefreshRemaining()
    {
        if (IsRunning && _endsAtUtc.HasValue)
        {
            var rem = _endsAtUtc.Value - _clock();
            _remainingTime = rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }
        return _remainingTime;
    }

    public void StartWork(int minutes = 25)
    {
        _totalDuration = TimeSpan.FromMinutes(Math.Max(1, minutes));
        _remainingTime = _totalDuration;
        _state = PomodoroPhase.Working;
        _previousRunningState = PomodoroPhase.Working;
        _endsAtUtc = _clock() + _totalDuration;
    }

    public void StartBreak(int minutes = 5)
    {
        _totalDuration = TimeSpan.FromMinutes(Math.Max(1, minutes));
        _remainingTime = _totalDuration;
        _state = PomodoroPhase.Break;
        _previousRunningState = PomodoroPhase.Break;
        _endsAtUtc = _clock() + _totalDuration;
    }

    public bool Pause()
    {
        if (!IsRunning) return false;
        _remainingTime = RefreshRemaining();
        _endsAtUtc = null;
        _previousRunningState = _state;
        _state = PomodoroPhase.Paused;
        return true;
    }

    public bool Resume()
    {
        if (_state != PomodoroPhase.Paused) return false;
        _state = _previousRunningState;
        _endsAtUtc = _clock() + _remainingTime;
        return true;
    }

    public void Reset()
    {
        _endsAtUtc = null;
        _state = PomodoroPhase.Stopped;
        _remainingTime = _totalDuration = TimeSpan.FromMinutes(_defaultMinutes);
    }

    /// <summary>Advances state against the current clock. Returns the completed phase when the deadline has elapsed, else null.</summary>
    public PomodoroPhase? Tick()
    {
        if (!IsRunning) return null;
        var rem = RefreshRemaining();
        if (rem > TimeSpan.Zero) return null;

        var finished = _state;
        _endsAtUtc = null;
        _state = PomodoroPhase.Stopped;
        _remainingTime = TimeSpan.Zero;
        return finished;
    }
}
