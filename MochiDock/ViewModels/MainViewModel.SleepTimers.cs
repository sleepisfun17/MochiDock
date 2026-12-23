using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>Keep awake and the music sleep timer (command box and Controls tab). Neither is saved: both end when MochiDock closes.</summary>
public partial class MainViewModel
{
    private DateTimeOffset? _awakeUntil, _musicOffAt;
    private DispatcherTimer? _sleepTimerTick;

    /// <summary>One of the two started, was changed or ended.</summary>
    public event Action? SleepTimersChanged;

    public DateTime? AwakeUntil => _awakeUntil?.LocalDateTime;
    public DateTime? MusicOffAt => _musicOffAt?.LocalDateTime;
    public TimeSpan? AwakeLeft => _awakeUntil - DateTimeOffset.UtcNow;
    public TimeSpan? MusicLeft => _musicOffAt - DateTimeOffset.UtcNow;

    /// <summary>Keeps the PC and its display on for this long; zero lets them sleep again. False when Windows refused.</summary>
    public bool KeepAwake(TimeSpan length)
    {
        bool on = length > TimeSpan.Zero;
        if (!KeepAwakeService.Set(on) && on) return false;
        _awakeUntil = on ? DateTimeOffset.UtcNow + length : null;
        RunSleepTimers();
        return true;
    }

    /// <summary>Pauses what is playing after this long; zero forgets it.</summary>
    public void PauseMusicIn(TimeSpan length)
    {
        _musicOffAt = length > TimeSpan.Zero ? DateTimeOffset.UtcNow + length : null;
        RunSleepTimers();
    }

    private void RunSleepTimers()
    {
        if (_awakeUntil == null && _musicOffAt == null) _sleepTimerTick?.Stop();
        else
        {
            if (_sleepTimerTick == null)
            {
                _sleepTimerTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                _sleepTimerTick.Tick += (_, _) => TickSleepTimers(DateTimeOffset.UtcNow);
            }
            _sleepTimerTick.Start();
        }
        SleepTimersChanged?.Invoke();
    }

    private void TickSleepTimers(DateTimeOffset now)
    {
        if (_musicOffAt is { } off && off <= now)
        {
            PauseMusicIn(TimeSpan.Zero);
            if (now - off < SleepTimers.PauseWithin) UiAsync.Fire(_mediaService.PauseAllAsync, "SleepTimers");
        }
        if (_awakeUntil <= now) KeepAwake(TimeSpan.Zero);
    }

    internal void StopSleepTimers()
    {
        _sleepTimerTick?.Stop();
        if (_awakeUntil != null) KeepAwakeService.Set(false);
        _awakeUntil = _musicOffAt = null;
    }
}
