namespace MochiDock.Core;

/// <summary>
/// Changes the master volume so that Windows shows its own volume popup. Windows shows it only for the volume keys, whose
/// step is not exact, so one key press opens the popup and the exact level is set right after it. While the popup is up
/// it follows every level that is set, so a fast scroll needs a new key press only now and then.
/// </summary>
public sealed class VolumePopupScroller(
    Func<float> getLevel, Func<bool> isMuted, Action<float> setLevel, Action<bool> pressVolumeKey, Func<long> clock, Func<int, Task> delay)
{
    /// <summary>The popup goes away about a second after the last key, so a longer scroll presses one again before that.</summary>
    public const int KeyEveryMs = 500;
    /// <summary>How long to wait for the key to change the level before the exact one is set anyway. It took 16 to 40 ms when measured.</summary>
    public const int KeyTimeoutMs = 250;
    private const int PollMs = 5;
    /// <summary>The volume down key mutes the speakers when it reaches 0, so close to it the up key opens the popup.</summary>
    private const float LowestForDownKey = 5f;

    private readonly object _gate = new();
    private long? _lastKeyAt;
    private float _target;
    private volatile bool _pending;

    /// <summary>True between a key press and the exact level: the level is a passing one and should not be shown.</summary>
    public bool IsPending => _pending;   // no lock: read on Windows' audio threads

    /// <summary>The running change, for tests.</summary>
    public Task Settled { get; private set; } = Task.CompletedTask;

    /// <summary>Moves the volume by a number of percent points and returns the new level.</summary>
    public float Scroll(float delta)
    {
        lock (_gate)
        {
            float current = _pending ? _target : getLevel();
            float target = Math.Clamp(current + delta, 0f, 100f);
            if (_pending) { _target = target; return target; }

            long now = clock();
            bool popupIsUp = _lastKeyAt is long last && now - last < KeyEveryMs;
            // The up key would unmute the speakers, and without a change there is nothing to show.
            if (popupIsUp || target == current || isMuted())
            {
                setLevel(target);
                return target;
            }

            _target = target;
            _pending = true;
            _lastKeyAt = now;
            pressVolumeKey(target > current || current <= LowestForDownKey);
            Settled = SetExactLevelAfterKeyAsync(current, now);
            return target;
        }
    }

    private async Task SetExactLevelAfterKeyAsync(float before, long pressedAt)
    {
        try
        {
            do await delay(PollMs).ConfigureAwait(false);
            while (getLevel() == before && clock() - pressedAt < KeyTimeoutMs);
        }
        finally
        {
            lock (_gate)
            {
                _pending = false;
                setLevel(_target);
            }
        }
    }
}
