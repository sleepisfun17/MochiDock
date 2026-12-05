using System;
using System.IO;
using System.Threading.Tasks;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// The daily activity ledger in %LocalAppData%\MochiDock\Activity.json (focus minutes, tasks done, messages, pets, the mascot's
/// faces, habit ticks and the Room's unlocked accessories). It stays on this PC: it is not part of the settings export. Saves are
/// queued and atomic like the other JSON stores; an unreadable file is preserved by <see cref="AtomicJsonStore"/> and the ledger
/// starts empty. Days older than <see cref="ActivityLedger.KeepDays"/> are dropped on load and on each change.
/// </summary>
public sealed class ActivityStore
{
    private readonly string _path;
    private readonly QueuedJsonWriter _writer = new();

    public ActivityLedger Ledger { get; }
    public event Action<string>? PersistenceError;

    public ActivityStore(string? path = null)
    {
        _path = path ?? Path.Combine(AppDataPaths.Local, "Activity.json");
        Ledger = AtomicJsonStore.Load(_path, () => new ActivityLedger()).Value ?? new ActivityLedger();
        Ledger.Days ??= new(StringComparer.Ordinal);
        Ledger.UnlockedAccessories ??= new();
        Ledger.Prune(DateTime.Now);
    }

    /// <summary>Changes the ledger and queues a save.</summary>
    public void Change(Action<ActivityLedger> change)
    {
        change(Ledger);
        Ledger.Prune(DateTime.Now);
        _writer.Enqueue(_path, Ledger, msg => PersistenceError?.Invoke(msg));
    }

    public Task FlushAsync() => _writer.FlushAsync();
}
