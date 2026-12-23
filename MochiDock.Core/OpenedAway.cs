namespace MochiDock.Core;

public enum OpenedAwayStep { Wait, Stop, Close }

/// <summary>
/// A click on a taskbar readout opens the dock while the pointer is somewhere else and another window keeps the keyboard. The dock then gets
/// no "mouse left" and no "lost the focus", so until the pointer reaches it, a click elsewhere or another window coming to the front closes it.
/// </summary>
public sealed class OpenedAway(IntPtr foreground)
{
    /// <summary>The click itself can bring the taskbar to the front a moment later. That is not the user going elsewhere.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

    private IntPtr _foreground = foreground;

    /// <param name="isOpen">Expanded and not pinned.</param>
    /// <param name="isPointerOver">From here on, the pointer leaving the dock closes it as usual.</param>
    /// <param name="wasPressed">A mouse button went down since the last look.</param>
    public OpenedAwayStep Look(TimeSpan sinceOpened, bool isOpen, bool isPointerOver, bool wasPressed, IntPtr foreground, IntPtr dock)
    {
        if (!isOpen || isPointerOver) return OpenedAwayStep.Stop;
        if (wasPressed) return OpenedAwayStep.Close;
        if (foreground == IntPtr.Zero || foreground == dock || foreground == _foreground) return OpenedAwayStep.Wait;
        if (sinceOpened >= Settle) return OpenedAwayStep.Close;
        _foreground = foreground;
        return OpenedAwayStep.Wait;
    }
}
