using System;
using System.IO;
using System.Threading.Tasks;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// The daily activity ledger in %LocalAppData%\MochiDock\Activity.json (focus minutes, tasks done, messages, pets, the mascot's
/// faces, habit ticks and the Room's unlocked accessories). It is not part of the settings export, and only the habit ticks can be linked with other PCs. Saves are
/// queued and atomic like the other JSON stores; an unreadable file is preserved by <see cref="AtomicJsonStore"/> and the ledger
/// starts empty. Days older than <see cref="ActivityLedger.KeepDays"/> are dropped on load and on each change.
/// </summary>
public sealed class ActivityStore
{
    private readonly string _path;
    private readonly QueuedJsonWriter _writer = new();
    private bool _dirty;

    public ActivityLedger Ledger { get; }
    public JsonLoadStatus LoadStatus { get; }
    public event Action<string>? PersistenceError;

    public ActivityStore(string? path = null)
    {
        _path = path ?? Path.Combine(AppDataPaths.Local, "Activity.json");
        var loaded = AtomicJsonStore.Load(_path, () => new ActivityLedger());
        (Ledger, LoadStatus) = (loaded.Value ?? new ActivityLedger(), loaded.Status);
        Ledger.Days ??= new(StringComparer.Ordinal);
        Ledger.UnlockedAccessories ??= new();
        Ledger.Prune(DateTime.Now);
    }

    /// <summary>Changes the ledger and queues a save.</summary>
    public void Change(Action<ActivityLedger> change)
    {
        change(Ledger);
        Ledger.Prune(DateTime.Now);
        _dirty = false;
        _writer.Enqueue(_path, Ledger, msg => PersistenceError?.Invoke(msg));
    }

    /// <summary>Changes the ledger without queuing a save yet; <see cref="SaveIfDirty"/> or <see cref="FlushAsync"/> writes it later.</summary>
    public void ChangeQuietly(Action<ActivityLedger> change)
    {
        change(Ledger);
        Ledger.Prune(DateTime.Now);
        _dirty = true;
    }

    /// <summary>Queues a save if there are unqueued quiet changes.</summary>
    public void SaveIfDirty()
    {
        if (!_dirty) return;
        _dirty = false;
        _writer.Enqueue(_path, Ledger, msg => PersistenceError?.Invoke(msg));
    }

    public Task FlushAsync()
    {
        SaveIfDirty();
        return _writer.FlushAsync();
    }

    /// <summary>Saves what is waiting; false when that failed.</summary>
    public Task<bool> SavedAsync()
    {
        SaveIfDirty();
        return _writer.SavedAsync();
    }
}
