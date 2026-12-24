namespace MochiDock.Core;

/// <summary>
/// Thins out a per-frame callback to at most a given number of updates per second. Updates are due on a fixed grid and a late one does not
/// move the next, so the remainder carries over: a plain "skip if under 16 ms" gives only 45 updates per second on a 280 Hz monitor.
/// The caller supplies the time in seconds from any clock that only moves forward.
/// </summary>
public sealed class FrameLimiter(int updatesPerSecond)
{
    // A frame this little early still counts, so a 60 Hz monitor's own jitter does not drop frames. The grid keeps the average at the limit.
    private const double Tolerance = 0.002;

    private readonly double _period = 1.0 / updatesPerSecond;
    private double _last;
    private double _due;

    /// <summary>Starts over: the next frame updates at once, and its elapsed time counts from <paramref name="now"/>.</summary>
    public void Restart(double now) { _last = now; _due = double.NegativeInfinity; }   // the grid starts at that first update

    /// <summary>True when this frame should update; <paramref name="elapsed"/> is then the time since the last update, skipped frames included.</summary>
    public bool TryStep(double now, out double elapsed)
    {
        elapsed = 0;
        if (now < _due - Tolerance) return false;
        elapsed = now - _last;
        _last = now;
        _due += _period;
        if (_due <= now) _due = now + _period;   // a slow monitor or a stall: updates that were missed are not made up for
        return true;
    }
}
