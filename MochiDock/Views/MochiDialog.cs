using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>
/// Shows <see cref="MochiDialogWindow"/> in place of the Windows message box. If the themed window cannot be shown (for example
/// while the app is shutting down), the Windows message box is used, so a message is never lost. Call on the UI thread.
/// The "already running" and startup-error boxes in App.xaml.cs stay native: they can appear before the app's resources load.
/// </summary>
public static class MochiDialog
{
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    // Less room than this under the dock: the pop-up may cover the dock instead of being squeezed.
    private const double MinHeightUnderDock = 360;
    private static int _open;
    private static Window? _current;

    /// <summary>A pop-up is up. The dock stays open meanwhile: moving to the pop-up must not count as leaving it.</summary>
    public static bool IsOpen => _open > 0;

    /// <summary>
    /// What the dock goes behind when it puts itself back on top, which it does every few seconds: the open pop-up, or nothing.
    /// Both are top-most windows and Windows draws the one raised last on top, so the dock used to bury its own pop-up.
    /// </summary>
    public static IntPtr DockInsertAfter() => InsertAfter(_current);

    public static IntPtr InsertAfter(Window? popup)
    {
        if (popup is not { IsVisible: true, Topmost: true }) return HWND_TOPMOST;
        IntPtr handle = new WindowInteropHelper(popup).Handle;
        if (handle == IntPtr.Zero) return HWND_TOPMOST;
        SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        return handle;
    }

    /// <summary>The tallest a growing pop-up may be: the room under the dock, or the whole screen when that is too little.</summary>
    public static double MaxHeightUnder(double dockBottom, Rect area)
    {
        double room = area.Bottom - dockBottom;
        return room >= MinHeightUnderDock ? Math.Min(room, area.Height) : area.Height;
    }

    /// <summary>True when the user chose the confirm button.</summary>
    public static bool Confirm(DialogSpec spec, Window? owner = null)
    {
        if (spec.CancelText.Length == 0) spec = spec with { CancelText = "Cancel" };
        return Show(spec, owner);
    }

    public static void Notify(string title, string message, Window? owner = null) => Show(new DialogSpec(title, message), owner);

    private static bool Show(DialogSpec spec, Window? owner)
    {
        var previous = _current;
        _open++;
        try
        {
            return ShowWindow(spec, owner);
        }
        finally
        {
            _open--;
            _current = previous;
        }
    }

    private static bool ShowWindow(DialogSpec spec, Window? owner)
    {
        try
        {
            double scale = 1.0;
            if (owner?.DataContext is ViewModels.MainViewModel ownerVm)
                scale = ownerVm.EffectiveInterfaceScalePercent / 100.0;
            else if (System.Windows.Application.Current?.MainWindow?.DataContext is ViewModels.MainViewModel mainVm)
                scale = mainVm.EffectiveInterfaceScalePercent / 100.0;

            var window = new MochiDialogWindow(spec, scale);
            // Centred on a normal window such as Settings; just under the open dock when the dock asks; otherwise mid-screen.
            if (owner is { IsVisible: true, Topmost: false })
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                if (WorkArea(owner) is { } area) FitTo(window, area);
            }
            else
            {
                window.Topmost = true;
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                if (owner?.FindName("ExpandedBorder") is FrameworkElement { IsVisible: true, ActualHeight: > 0 } dock)
                    PlaceUnder(window, dock);
            }
            _current = window;
            return window.ShowDialog() == true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Window", ex);
            var buttons = spec.CancelText.Length > 0 ? MessageBoxButton.OKCancel : MessageBoxButton.OK;
            string text = spec.Message;
            var lines = spec.PlainLines.Take(12).ToList();
            if (lines.Count > 0) text += "\n\n" + string.Join("\n", lines);
            if (spec.Note.Length > 0) text += "\n\n" + spec.Note;
            var fallback = spec.DefaultCancel ? MessageBoxResult.Cancel : MessageBoxResult.OK;
            return System.Windows.MessageBox.Show(text, spec.Title, buttons, MessageBoxImage.None, fallback) == MessageBoxResult.OK;
        }
    }

    private static void PlaceUnder(Window window, FrameworkElement dock)
    {
        if (PresentationSource.FromVisual(dock)?.CompositionTarget is not { } target) return;
        var pixels = dock.PointToScreen(new System.Windows.Point(dock.ActualWidth / 2, dock.ActualHeight));
        var anchor = target.TransformFromDevice.Transform(pixels);
        if (Window.GetWindow(dock) is not { } host) return;
        if (WorkArea(host) is not { } area) return;
        if (!double.IsInfinity(window.MaxHeight)) window.MaxHeight = MaxHeightUnder(anchor.Y, area);

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = Math.Clamp(anchor.X - window.Width / 2, area.Left, Math.Max(area.Left, area.Right - window.Width));
        window.Top = anchor.Y;
        // The height follows the text, so it is only known once laid out: lift the window if it would hang off the screen.
        window.SizeChanged += (_, e) => window.Top = Math.Max(area.Top, Math.Min(anchor.Y, area.Bottom - e.NewSize.Height));
    }

    /// <summary>The working area of the screen <paramref name="host"/> is on, in its own units.</summary>
    private static Rect? WorkArea(Window host)
    {
        if (PresentationSource.FromVisual(host)?.CompositionTarget is not { } target) return null;
        if (MultiMonitorHelper.FromHandle(new WindowInteropHelper(host).Handle)?.WorkingArea is not { } screen) return null;
        return new Rect(target.TransformFromDevice.Transform(new System.Windows.Point(screen.Left, screen.Top)),
            target.TransformFromDevice.Transform(new System.Windows.Point(screen.Right, screen.Bottom)));
    }

    // A window that grows with its text (MaxHeight set) may be taller than the owner it is centered on: keep all of it on the screen.
    private static void FitTo(Window window, Rect area)
    {
        if (double.IsInfinity(window.MaxHeight)) return;
        window.MaxHeight = area.Height;
        window.Loaded += (_, _) => window.Top = Math.Max(area.Top, Math.Min(window.Top, area.Bottom - window.ActualHeight));
    }
}
