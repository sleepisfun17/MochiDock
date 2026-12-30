using System.Windows;
using System.Windows.Input;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>What a themed dialog shows. An empty <paramref name="CancelText"/> makes it a notice with one button.</summary>
/// <param name="DefaultCancel">Enter means Cancel: for actions that cannot be undone.</param>
/// <param name="Releases">Release notes to list instead of <paramref name="List"/>. The window then grows with them, up to the screen's height.</param>
public sealed record DialogSpec(
    string Title,
    string Message,
    string ConfirmText = "OK",
    string CancelText = "",
    bool DefaultCancel = false,
    string ListTitle = "",
    IReadOnlyList<string>? List = null,
    string Note = "",
    IReadOnlyList<MochiDock.Core.ReleaseNotes>? Releases = null)
{
    /// <summary>The list as plain lines, for copying and for the Windows message box.</summary>
    public IEnumerable<string> PlainLines => (List ?? Array.Empty<string>()).Concat(
        (Releases ?? Array.Empty<MochiDock.Core.ReleaseNotes>()).SelectMany(r => r.Changes.Select(c => "• " + c.Lead + c.Text).Prepend(r.Version)));
}

/// <summary>MochiDock's own message and confirmation window, in the current theme. Open it through <see cref="MochiDialog"/>.</summary>
public partial class MochiDialogWindow : Window
{
    // Release notes with more changes than this get the wider window.
    private const int WideAboveChanges = 4;
    private const double BaseWidth = 452;
    private const double WideWidth = 580;
    private readonly DialogSpec _spec;

    public MochiDialogWindow(DialogSpec spec, double interfaceScale = 1.0)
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
        double targetWidth = BaseWidth;
        if (spec.Releases is { Count: > 0 } releases)
        {
            ListTitle.Text = spec.ListTitle;
            ReleaseList.ItemsSource = releases.Select(r => new ReleaseEntry(r, ShowVersion: releases.Count > 1)).ToList();
            ListPanel.Visibility = Visibility.Visible;
            // No fixed height: the list takes what the text needs, and scrolls only when the window reaches MaxHeight.
            ListScroller.MaxHeight = double.PositiveInfinity;
            MaxHeight = SystemParameters.WorkArea.Height;
            if (releases.Sum(r => r.Changes.Count) > WideAboveChanges) targetWidth = WideWidth;
        }
        double scale = Math.Clamp(interfaceScale, 0.8, 2.0);
        if (Math.Abs(scale - 1.0) > 0.001)
        {
            DialogScaleRoot.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
            Width = Math.Min(Math.Round(targetWidth * scale), SystemParameters.WorkArea.Width);
        }
        else
        {
            Width = targetWidth;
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

    /// <summary>One release in the list. The version is only written out when the update brings more than one.</summary>
    private sealed record ReleaseEntry(MochiDock.Core.ReleaseNotes Release, bool ShowVersion)
    {
        public string Version => Release.Version;
        public IReadOnlyList<MochiDock.Core.ReleaseChangeGroup> Groups { get; } = Release.Brief().Groups;
    }

    private void CopyText()
    {
        string text = string.Join(Environment.NewLine, new[] { _spec.Title, _spec.Message }
            .Concat(_spec.PlainLines).Append(_spec.Note).Where(s => s.Length > 0));
        try { System.Windows.Clipboard.SetText(text); }
        catch (Exception ex) { AppLog.Warn("Window", ex); }
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
