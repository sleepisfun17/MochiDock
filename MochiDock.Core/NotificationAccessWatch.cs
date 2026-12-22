namespace MochiDock.Core;

/// <summary>
/// Follows Windows' notification permission while MochiDock runs, so allowing it needs no restart. Without permission Windows does
/// not fail: it returns an empty list, which would look as if every notification had been read. So the permission is checked first.
/// </summary>
public sealed class NotificationAccessWatch
{
    public enum Step
    {
        /// <summary>Nothing changed.</summary>
        None,
        /// <summary>Just allowed: remember what is already there without announcing it, then start reading.</summary>
        Connect,
        /// <summary>Just denied: stop reading and keep what the dock shows.</summary>
        Lost
    }

    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);
    DateTimeOffset? _checkedAt;

    /// <summary>Null until Windows answered once.</summary>
    public bool? Allowed { get; private set; }

    public bool IsCheckDue(DateTimeOffset now) => _checkedAt is not { } at || now - at >= CheckEvery || now < at;

    public Step Update(bool allowed, DateTimeOffset now)
    {
        _checkedAt = now;
        bool? before = Allowed;
        Allowed = allowed;
        if (allowed) return before == true ? Step.None : Step.Connect;
        return before == false ? Step.None : Step.Lost;
    }
}
