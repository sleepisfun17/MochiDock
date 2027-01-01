using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.ViewModels;
using Key = System.Windows.Input.Key;

namespace MochiDock.Views.Cards;

/// <summary>A line of the log, or a task that was finished that day (no <see cref="Entry"/>).</summary>
public sealed record DayLogRow(string Time, string Text, DayLogEntry? Entry, string? Header, bool IsEdited)
{
    public bool IsWritten => Entry != null;
    public Visibility HeaderVisibility => Header == null ? Visibility.Collapsed : Visibility.Visible;
    public string Spoken => $"{Time} {Text}{(IsWritten ? "" : ", done")}";
}

/// <summary>The Log page of the Today card, for the day selected in its calendar.</summary>
public partial class DayLogPage
{
    private readonly DispatcherTimer _bannerTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private MainViewModel? _owner;
    private DateTime _day;
    private DayLogEntry? _editing;
    private (DateTime Day, DayLogEntry Entry)? _deleted;
    private List<DayLogRow> _rows = new();

    /// <summary>The Today button: the calendar beside this page goes there too.</summary>
    public event Action? TodayAsked;

    public DayLogPage()
    {
        InitializeComponent();
        _bannerTimer.Tick += (_, _) => { if (!Banner.IsMouseOver && !BannerButton.IsKeyboardFocused) HideBanner(); };
    }

    public void Show(MainViewModel owner, DateTime day)
    {
        if (_editing != null && _day != day.Date) CancelEdit();
        bool newDay = _day != day.Date;
        (_owner, _day) = (owner, day.Date);
        DayLabel.Text = DateDisplay.Full(_day);
        bool ahead = _day > DateTime.Today;
        Input.IsEnabled = !ahead || _editing != null;
        Controls.TextBoxHint.SetText(Input, ahead ? "Comes later" : _day == DateTime.Today ? "What did you do?" : "Add to this day");

        var done = owner.TasksDoneOn(_day);
        var rows = DayLog.On(owner.DayLog.Data, _day).Select(e => new DayLogRow(Clock(e.At), e.Text, e, null, e.Id == _editing?.Id))
            .Concat(done.Select((t, i) => new DayLogRow(Clock(t.DoneAt!.Value), t.Title, null, i > 0 ? null : _day == DateTime.Today ? "DONE TODAY" : "DONE", false))).ToList();
        EmptyText.Text = ahead ? "This day is still to come." : "Nothing written for this day. Tasks you finish show up here by themselves.";
        // Drawn again every minute and on every task: a list that did not change keeps its place and the keyboard focus.
        if (!newDay && rows.SequenceEqual(_rows)) return;
        Lines.ItemsSource = _rows = rows;
        if (newDay) Scroller.ScrollToTop();
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CopyButton.IsEnabled = rows.Count > 0;
    }

    /// <summary>The dock closed or shows another page. What was typed for a new line stays.</summary>
    public void Close()
    {
        CancelEdit();
        HideBanner();
    }

    private static string Clock(DateTime at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);
    private void Again() { if (_owner != null) Show(_owner, _day); }

    private void Today_Click(object sender, RoutedEventArgs e) => TodayAsked?.Invoke();

    private void Input_TextChanged(object sender, TextChangedEventArgs e) => AddButton.IsEnabled = !string.IsNullOrWhiteSpace(Input.Text);

    private void Input_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Submit();
        else if (e.Key == Key.Escape && _editing != null) { CancelEdit(); Again(); }
        else return;
        e.Handled = true;
    }

    private void Add_Click(object sender, RoutedEventArgs e) => Submit();

    private void Submit()
    {
        string text = Input.Text;
        if (_owner is not { } owner || string.IsNullOrWhiteSpace(text)) return;
        if (_editing is { } entry)
        {
            CancelEdit();
            owner.PutDayLog(_day, entry with { Text = text });
        }
        else
        {
            owner.WriteDayLog(_day, text);
            Input.Text = "";
        }
        Again();
        if (!owner.DayLog.IsSaved) ShowBanner("Could not save. It is kept until MochiDock closes.", null);
    }

    private void BeginEdit(DayLogEntry entry)
    {
        _editing = entry;
        _deleted = null;
        if (_owner != null) _owner.IsEditingInDock = true;
        ShowBanner($"Editing · {Clock(entry.At)}", "Cancel", stays: true);
        AddButton.Content = "Save";
        Input.Text = entry.Text;
        Again();
        Input.Focus();
        Input.CaretIndex = Input.Text.Length;
    }

    private void CancelEdit()
    {
        if (_editing == null) return;
        _editing = null;
        if (_owner != null) _owner.IsEditingInDock = false;
        AddButton.Content = "+ Add";
        Input.Text = "";
        HideBanner();
    }

    private void Delete(DayLogEntry entry)
    {
        if (_editing?.Id == entry.Id) CancelEdit();
        _owner?.DeleteDayLog(_day, entry);
        Again();
        if (_editing != null) return;   // another line is being edited: its banner stays
        _deleted = (_day, entry);
        ShowBanner($"Deleted \u201C{entry.Text.ReplaceLineEndings(" ")}\u201D", "Undo");
    }

    // ---- The line above the box ---------------------------------------------------------------------------------------

    private void ShowBanner(string text, string? button, bool stays = false)
    {
        BannerText.Text = text;
        BannerButton.Content = button;
        BannerButton.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
        Banner.Visibility = Visibility.Visible;
        _bannerTimer.Stop();
        if (!stays) _bannerTimer.Start();
    }

    private void HideBanner()
    {
        _bannerTimer.Stop();
        _deleted = null;
        Banner.Visibility = Visibility.Collapsed;
    }

    private void Banner_Click(object sender, RoutedEventArgs e)
    {
        if (_editing != null) CancelEdit();
        else if (_deleted is { } deleted)
        {
            HideBanner();
            _owner?.PutDayLog(deleted.Day, deleted.Entry);
        }
        Again();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        string text = DayLog.Markdown(_day, _rows.Select(r => r.Entry).OfType<DayLogEntry>(), _rows.Where(r => !r.IsWritten).Select(r => r.Text));
        bool copied = Copy(text);
        if (_editing == null) { _deleted = null; ShowBanner(copied ? "Copied this day" : "Another app is using the clipboard. Try again.", null); }
    }

    private static bool Copy(string text)
    {
        try { System.Windows.Clipboard.SetDataObject(text, true); return true; }
        catch (Exception ex) { Services.AppLog.Warn("DayLog", ex); return false; }
    }

    // ---- A line's menu --------------------------------------------------------------------------------------------------

    private static DayLogEntry? EntryOf(object sender) => (sender as FrameworkElement)?.DataContext is DayLogRow { Entry: { } entry } ? entry : null;

    private void Menu_Click(object sender, RoutedEventArgs e) => OpenMenu(sender, PlacementMode.Bottom);

    private void Row_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => e.Handled = OpenMenu(sender, PlacementMode.MousePoint);

    private void Row_LeftClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || EntryOf(sender) is not { } entry) return;
        BeginEdit(entry);
        e.Handled = true;
    }

    private void Row_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, sender) || EntryOf(sender) is not { } entry) return;
        if (e.Key is Key.Enter or Key.Space) BeginEdit(entry);
        else if (e.Key == Key.Delete) Delete(entry);
        else return;
        e.Handled = true;
    }

    private bool OpenMenu(object sender, PlacementMode placement)
    {
        if (EntryOf(sender) is not { } entry) return false;
        var itemStyle = (Style)FindResource("ModernTrayMenuItemStyle");
        var menu = new ContextMenu { Style = (Style)FindResource("ModernTrayMenuStyle"), PlacementTarget = (UIElement)sender, Placement = placement };
        void Add(string name, Action action)
        {
            var item = new MenuItem { Header = name, Style = itemStyle };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Edit", () => BeginEdit(entry));
        Add("Copy", () => Copy(entry.Text));
        Add("Delete", () => Delete(entry));
        menu.IsOpen = true;
        return true;
    }
}
