using System.IO;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// The network usage totals (<see cref="NetworkUsageLedger"/>, one row per local day, kept forever) in %LocalAppData%\MochiDock\NetworkUsage.json.
/// Readings come from the Stats sampler; saves are queued and atomic like the other JSON stores and happen every five minutes, on suspend,
/// when the session ends and on exit. An unreadable file is preserved by <see cref="AtomicJsonStore"/> and the totals start empty.
/// </summary>
public sealed class NetworkUsageService
{
    public static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions Json = new();

    private readonly string _path;
    private readonly object _gate = new();
    private readonly NetworkUsageLedger _ledger;
    private Task _pending = Task.CompletedTask;
    private DateTimeOffset _lastSave = DateTimeOffset.UtcNow;
    private bool _dirty;

    public event Action<string>? PersistenceError;

    public NetworkUsageService(string? path = null)
    {
        _path = path ?? Path.Combine(AppDataPaths.Local, "NetworkUsage.json");
        var loaded = AtomicJsonStore.Load(_path, () => new List<NetworkUsageDay>()).Value ?? new List<NetworkUsageDay>();
        _ledger = new NetworkUsageLedger(loaded);
    }

    public string FilePath => _path;

    /// <summary>Feeds one reading of the primary adapter's counters (see <see cref="NetworkUsageLedger.Observe"/>) and saves when <see cref="SaveEvery"/> has passed.</summary>
    public NetworkUsageObservation Observe(string adapterId, long rawReceived, long rawSent, double maxBytesPerSecond = 0)
    {
        var now = DateTimeOffset.UtcNow;
        NetworkUsageObservation result;
        lock (_gate)
        {
            result = _ledger.Observe(adapterId, rawReceived, rawSent, now, DateOnly.FromDateTime(DateTime.Now), maxBytesPerSecond);
            if (result == NetworkUsageObservation.Counted) _dirty = true;
        }
        if (_dirty && now - _lastSave >= SaveEvery) Save(now);
        return result;
    }

    /// <summary>Forgets the last reading (the adapter changed, or counting should start over), so the next reading adds nothing.</summary>
    public void ResetBaseline() { lock (_gate) _ledger.ResetBaseline(); }

    /// <summary>Runs <paramref name="read"/> on the ledger under the lock.</summary>
    public T Read<T>(Func<NetworkUsageLedger, T> read) { lock (_gate) return read(_ledger); }

    /// <summary>Drops all totals (the Settings reset button) and saves.</summary>
    public void Clear()
    {
        lock (_gate) { _ledger.Clear(); _dirty = true; }
        Save(DateTimeOffset.UtcNow);
    }

    /// <summary>Saves now (suspend, session end, exit) when anything changed, and returns the queued write.</summary>
    public Task FlushAsync()
    {
        if (_dirty) Save(DateTimeOffset.UtcNow);
        lock (_gate) return _pending;
    }

    private void Save(DateTimeOffset now)
    {
        lock (_gate)
        {
            _lastSave = now;
            _dirty = false;
            string snapshot = JsonSerializer.Serialize(_ledger.Days, Json);
            _pending = _pending.ContinueWith(_ =>
            {
                try { AtomicJsonStore.SaveJson(_path, snapshot); }
                catch (Exception ex) { PersistenceError?.Invoke(ex.Message); }
            }, TaskScheduler.Default);
        }
    }
}
