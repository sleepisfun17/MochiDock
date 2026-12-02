using System.Windows.Threading;
using MochiDock.Core;

namespace MochiDock.Services;

public enum PomodoroState
{
    Stopped,
    Working,
    Break,
    Paused
}

public class PomodoroService
{
    private readonly DispatcherTimer _timer;
    private readonly PomodoroClock _clock;

    public event Action? Tick;
    public event Action? StateChanged;
    public event Action<PomodoroState>? Completed;

    public PomodoroState State => (PomodoroState)_clock.State;
    public TimeSpan RemainingTime => _clock.RemainingTime;
    public TimeSpan TotalDuration => _clock.TotalDuration;
    public bool IsActive => _clock.IsActive;
    public bool IsRunning => _clock.IsRunning;

    public string FormattedTime => $"{RemainingTime:mm\\:ss}";
    public double ProgressPercentage => TotalDuration.TotalSeconds > 0
        ? Math.Clamp((1.0 - (RemainingTime.TotalSeconds / TotalDuration.TotalSeconds)) * 100.0, 0, 100)
        : 0;

    public PomodoroService(Func<DateTimeOffset>? clock = null)
    {
        _clock = new PomodoroClock(clock);
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _timer.Tick += Timer_Tick;
    }

    public void StartWork(int minutes = 25)
    {
        _clock.StartWork(minutes);
        _timer.Start();
        StateChanged?.Invoke();
    }

    public void StartBreak(int minutes = 5)
    {
        _clock.StartBreak(minutes);
        _timer.Start();
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        if (_clock.Pause())
        {
            _timer.Stop();
            StateChanged?.Invoke();
        }
    }

    public void Resume()
    {
        if (_clock.Resume())
        {
            _timer.Start();
            StateChanged?.Invoke();
        }
    }

    public void TogglePlayPause()
    {
        if (IsRunning) Pause();
        else if (State == PomodoroState.Paused) Resume();
        else StartWork(25);
    }

    public void Reset()
    {
        _timer.Stop();
        _clock.Reset();
        StateChanged?.Invoke();
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_clock.Tick() is { } finishedPhase)
        {
            _timer.Stop();
            StateChanged?.Invoke();
            Completed?.Invoke((PomodoroState)finishedPhase);
        }
        else if (IsRunning)
        {
            Tick?.Invoke();
        }
    }
}
