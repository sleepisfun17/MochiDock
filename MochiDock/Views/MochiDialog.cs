using System.Windows;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>
/// Shows <see cref="MochiDialogWindow"/> in place of the Windows message box. If the themed window cannot be shown (for example
/// while the app is shutting down), the Windows message box is used, so a message is never lost. Call on the UI thread.
/// The "already running" and startup-error boxes in App.xaml.cs stay native: they can appear before the app's resources load.
/// </summary>
public static class MochiDialog
{
    private static int _open;

    /// <summary>A pop-up is up. The dock stays open meanwhile: moving to the pop-up must not count as leaving it.</summary>
    public static bool IsOpen => _open > 0;

    /// <summary>True when the user chose the confirm button.</summary>
    public static bool Confirm(DialogSpec spec, Window? owner = null)
    {
        if (spec.CancelText.Length == 0) spec = spec with { CancelText = "Cancel" };
        return Show(spec, owner);
    }

    public static void Notify(string title, string message, Window? owner = null) => Show(new DialogSpec(title, message), owner);

    private static bool Show(DialogSpec spec, Window? owner)
    {
        _open++;
        try
        {
            return ShowWindow(spec, owner);
        }
        finally
        {
            _open--;
        }
    }

    private static bool ShowWindow(DialogSpec spec, Window? owner)
    {
        try
        {
            var window = new MochiDialogWindow(spec);
            // Centred on a normal window such as Settings; just under the open dock when the dock asks; otherwise mid-screen.
            if (owner is { IsVisible: true, Topmost: false })
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                window.Topmost = true;
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                if (owner?.FindName("ExpandedBorder") is FrameworkElement { IsVisible: true, ActualHeight: > 0 } dock)
                    PlaceUnder(window, dock);
            }
            return window.ShowDialog() == true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Window", ex);
            var buttons = spec.CancelText.Length > 0 ? MessageBoxButton.OKCancel : MessageBoxButton.OK;
            string text = spec.Message;
            if (spec.List is { Count: > 0 }) text += "\n\n" + string.Join("\n", spec.List);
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
        if (MultiMonitorHelper.FromHandle(new System.Windows.Interop.WindowInteropHelper(host).Handle)?.WorkingArea is not { } screen) return;
        var topLeft = target.TransformFromDevice.Transform(new System.Windows.Point(screen.Left, screen.Top));
        var bottomRight = target.TransformFromDevice.Transform(new System.Windows.Point(screen.Right, screen.Bottom));

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = Math.Clamp(anchor.X - window.Width / 2, topLeft.X, Math.Max(topLeft.X, bottomRight.X - window.Width));
        window.Top = anchor.Y;
        // The height follows the text, so it is only known once laid out: lift the window if it would hang off the screen.
        window.SizeChanged += (_, e) => window.Top = Math.Max(topLeft.Y, Math.Min(anchor.Y, bottomRight.Y - e.NewSize.Height));
    }
}
