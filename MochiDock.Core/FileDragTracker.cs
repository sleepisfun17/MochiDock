namespace MochiDock.Core;

public enum FileDragStep { None, Open, Close }

/// <summary>
/// Follows a drag that started in another program. The dock gets no mouse messages during it, so it looks at the pointer instead: resting on
/// the capsule (or on the open dock) shows the File shelf, and a dock that was opened this way closes when the drag moves on.
/// </summary>
public sealed class FileDragTracker
{
    /// <summary>The same rest as a normal hover: a drag that only passes by opens nothing.</summary>
    public static readonly TimeSpan Dwell = TimeSpan.FromMilliseconds(320);
    public static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(700);

    private DateTime? _overSince, _awaySince;
    private bool _openedDock;

    /// <summary>The shelf was shown for this drag.</summary>
    public bool IsShown { get; private set; }

    /// <param name="isOver">The pointer is on the capsule, or on the open dock when it is open.</param>
    public FileDragStep Look(DateTime now, bool isOver, bool isOpen)
    {
        if (isOver)
        {
            _awaySince = null;
            _overSince ??= now;
            if (IsShown || now - _overSince < Dwell) return FileDragStep.None;
            IsShown = true;
            _openedDock = !isOpen;
            return FileDragStep.Open;
        }
        _overSince = null;
        if (!IsShown) return FileDragStep.None;
        _awaySince ??= now;
        if (now - _awaySince < Grace) return FileDragStep.None;
        IsShown = false;
        _awaySince = null;
        return _openedDock && isOpen ? FileDragStep.Close : FileDragStep.None;
    }
}
