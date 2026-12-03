namespace MochiDock.Core;

/// <summary>
/// Remembers which Windows toasts a dock item was made from, and reports the ones that left Action Center since the last
/// check (the user opened the message in the app, dismissed the toast or cleared Action Center), so the dock item can go too.
/// Not thread-safe: the notification poll loop is its only user.
/// </summary>
public sealed class ToastPresence
{
    private readonly HashSet<uint> _tracked = new();

    public int Count => _tracked.Count;

    public void Track(uint toastId) => _tracked.Add(toastId);

    /// <summary>The tracked toasts missing from <paramref name="currentIds"/>; they are forgotten once reported.</summary>
    public IReadOnlyList<uint> TakeRemoved(IEnumerable<uint> currentIds)
    {
        if (_tracked.Count == 0) return Array.Empty<uint>();
        var current = currentIds as ISet<uint> ?? new HashSet<uint>(currentIds);
        var removed = _tracked.Where(id => !current.Contains(id)).ToList();
        foreach (var id in removed) _tracked.Remove(id);
        return removed;
    }
}
