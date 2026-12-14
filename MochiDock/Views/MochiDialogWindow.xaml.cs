using System.Windows;
using System.Windows.Input;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>What a themed dialog shows. An empty <paramref name="CancelText"/> makes it a notice with one button.</summary>
/// <param name="DefaultCancel">Enter means Cancel: for actions that cannot be undone.</param>
public sealed record DialogSpec(
    string Title,
    string Message,
    string ConfirmText = "OK",
    string CancelText = "",
    bool DefaultCancel = false,
    string ListTitle = "",
    IReadOnlyList<string>? List = null,
    string Note = "");

/// <summary>MochiDock's own message and confirmation window, in the current theme. Open it through <see cref="MochiDialog"/>.</summary>
public partial class MochiDialogWindow : Window
{
    private readonly DialogSpec _spec;

    public MochiDialogWindow(DialogSpec spec)
    {
        InitializeComponent();
        _spec = spec;
        Title = spec.Title;
        TitleText.Text = spec.Title;
        MessageText.Text = spec.Message;
        MessageText.Visibility = spec.Message.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (spec.List is { Count: > 0 })
        {
            ListTitle.Text = spec.ListTitle;
            ListItems.ItemsSource = spec.List;
            ListPanel.Visibility = Visibility.Visible;
        }
        if (spec.Note.Length > 0) { NoteText.Text = spec.Note; NoteText.Visibility = Visibility.Visible; }

        ConfirmButton.Content = spec.ConfirmText;
        bool hasCancel = spec.CancelText.Length > 0;
        CancelButton.Content = spec.CancelText;
        CancelButton.Visibility = hasCancel ? Visibility.Visible : Visibility.Collapsed;
        ConfirmButton.IsDefault = !(hasCancel && spec.DefaultCancel);
        CancelButton.IsDefault = hasCancel && spec.DefaultCancel;
        ConfirmButton.IsCancel = !hasCancel;   // Esc closes a notice

        // Ctrl+C copies the text, as the Windows message box does: error messages are often passed on.
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => CopyText()));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Copy, Key.C, ModifierKeys.Control));
        ContentRendered += (_, _) => { Activate(); (ConfirmButton.IsDefault ? ConfirmButton : CancelButton).Focus(); };
        ThemeService.ApplyToElement((FrameworkElement)Content);
    }

    private void CopyText()
    {
        string text = string.Join(Environment.NewLine, new[] { _spec.Title, _spec.Message }
            .Concat(_spec.List ?? Array.Empty<string>()).Append(_spec.Note).Where(s => s.Length > 0));
        try { System.Windows.Clipboard.SetText(text); }
        catch (Exception ex) { AppLog.Warn("Window", ex); }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
