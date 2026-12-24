namespace MochiDock.Controls;

/// <summary>
/// Whether endless animations may run at all: not while the PC is locked or the display is off, when nobody can see them. Set by the main
/// window; XAML triggers bind to <see cref="IsRunning"/> and controls listen to <see cref="IsRunningChanged"/>. UI thread only.
/// </summary>
public static class MotionPause
{
    private static bool _locked;
    private static bool _displayOff;

    public static bool IsRunning { get; private set; } = true;

    /// <summary>Raised when <see cref="IsRunning"/> changes. The name also tells WPF bindings to the static property to update.</summary>
    public static event EventHandler? IsRunningChanged;

    public static void SetLocked(bool locked) { _locked = locked; Update(); }

    public static void SetDisplayAwake(bool awake) { _displayOff = !awake; Update(); }

    private static void Update()
    {
        bool running = !_locked && !_displayOff;
        if (running == IsRunning) return;
        IsRunning = running;
        IsRunningChanged?.Invoke(null, EventArgs.Empty);
    }
}
