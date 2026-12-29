namespace MochiDock.Controls;

/// <summary>
/// Whether endless animations may run at all: not while the PC is locked or the display is off, when nobody can see them. Set by the main
/// window; XAML triggers bind to <see cref="IsRunning"/> and controls listen to <see cref="IsRunningChanged"/>. UI thread only.
/// </summary>
public static class MotionPause
{
    private static bool _locked;
    private static bool _displayOff;
    private static bool _lowResource;

    public static bool IsRunning { get; private set; } = true;
    /// <summary>True while Low-Resource Mode is active (reduces shadows, eye tracking, and idle animations).</summary>
    public static bool IsLowResource { get; private set; }
    /// <summary>True when decorative looping animations (like compact EQ bars) may run.</summary>
    public static bool IsDecorativeRunning => IsRunning && !IsLowResource;

    /// <summary>Raised when <see cref="IsRunning"/> changes. The name also tells WPF bindings to the static property to update.</summary>
    public static event EventHandler? IsRunningChanged;
    /// <summary>Raised when <see cref="IsLowResource"/> changes.</summary>
    public static event EventHandler? IsLowResourceChanged;
    /// <summary>Raised when <see cref="IsDecorativeRunning"/> changes.</summary>
    public static event EventHandler? IsDecorativeRunningChanged;

    public static void SetLocked(bool locked) { _locked = locked; Update(); }

    public static void SetDisplayAwake(bool awake) { _displayOff = !awake; Update(); }

    public static void SetLowResource(bool lowResource)
    {
        if (_lowResource == lowResource) return;
        bool wasDecorative = IsDecorativeRunning;
        _lowResource = lowResource;
        IsLowResource = lowResource;
        IsLowResourceChanged?.Invoke(null, EventArgs.Empty);
        if (wasDecorative != IsDecorativeRunning) IsDecorativeRunningChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void Update()
    {
        bool running = !_locked && !_displayOff;
        if (running == IsRunning) return;
        bool wasDecorative = IsDecorativeRunning;
        IsRunning = running;
        IsRunningChanged?.Invoke(null, EventArgs.Empty);
        if (wasDecorative != IsDecorativeRunning) IsDecorativeRunningChanged?.Invoke(null, EventArgs.Empty);
    }
}
