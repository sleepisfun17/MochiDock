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
    /// <summary>True when the user chose the confirm button.</summary>
    public static bool Confirm(DialogSpec spec, Window? owner = null)
    {
        if (spec.CancelText.Length == 0) spec = spec with { CancelText = "Cancel" };
        return Show(spec, owner);
    }

    public static void Notify(string title, string message, Window? owner = null) => Show(new DialogSpec(title, message), owner);

    private static bool Show(DialogSpec spec, Window? owner)
    {
        try
        {
            var window = new MochiDialogWindow(spec);
            // Centred on a normal window such as Settings; the dock is a strip at the top edge, so a dialog for it goes mid-screen.
            if (owner is { IsVisible: true, Topmost: false })
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                window.Topmost = true;
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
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
}
