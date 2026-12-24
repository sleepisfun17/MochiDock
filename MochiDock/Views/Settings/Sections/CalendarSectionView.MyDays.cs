using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;
using Button = System.Windows.Controls.Button;

namespace MochiDock.Views.Settings.Sections;

/// <summary>My days: the user's own days off, recommended leave days and work days, the code for another PC, and the shared folder.</summary>
public partial class CalendarSectionView
{
    private MainViewModel? _myDaysOwner;
    private string? _editingDay;

    private void LoadMyDays()
    {
        if (!ReferenceEquals(_myDaysOwner, ViewModel))
        {
            DetachMyDays();
            _myDaysOwner = ViewModel;
            if (_myDaysOwner != null) _myDaysOwner.PropertyChanged += MyDaysOwnerChanged;
        }
        ShowMyDays();
        ShowMyDaysLink();
    }

    private void DetachMyDays()
    {
        if (_myDaysOwner != null) _myDaysOwner.PropertyChanged -= MyDaysOwnerChanged;
        _myDaysOwner = null;
    }

    private void MyDaysOwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.OwnDays)) ShowMyDays();
        else if (e.PropertyName == nameof(MainViewModel.MyDaysLinkStatus)) ShowMyDaysLink();
    }

    // The coming ones, nearest first; what is over is only counted.
    internal void ShowMyDays()
    {
        MyDaysPanel.Children.Clear();
        var all = ViewModel?.OwnDays ?? [];
        var coming = all.Select(d => (Day: d, Next: MyDays.NextOrNow(d, DateTime.Today))).Where(x => x.Next != null).OrderBy(x => x.Next!.Value.From).ToList();
        foreach (var (day, _) in coming) MyDaysPanel.Children.Add(MyDayRow(day));
        if (MyDaysPanel.Children.Count > 0) ((Grid)MyDaysPanel.Children[0]).Margin = new Thickness(0);
        int over = all.Count - coming.Count;
        MyDaysEmptyText.Text = over > 0 ? $"{over} more {(over == 1 ? "is" : "are")} over." : all.Count == 0 ? "None yet. You can also right-click a day in the Today calendar." : "";
        MyDaysEmptyText.Visibility = MyDaysEmptyText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CopyDaysBtn.IsEnabled = all.Count > 0;
        if (_editingDay != null && all.All(d => d.Id != _editingDay)) StopEditingDay();
    }

    private Grid MyDayRow(MyDay day)
    {
        var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new TextBlock { Style = (Style)FindResource("CardCaptionText"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var name = new Run(day.Name) { FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextElement.ForegroundProperty, day.Kind switch { MyDay.Off => "IslandNegativeBrush", MyDay.Leave => "IslandOrangeBrush", _ => "IslandInkBrush" });
        text.Inlines.Add(name);
        text.Inlines.Add(new LineBreak());
        int taken = day.Taken.Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
        text.Inlines.Add(new Run(MyDayText.Dates(day) + " · " + MyDayText.Kind(day.Kind) + (taken > 0 ? ", taking it" : "")));
        row.Children.Add(text);
        Button Button(string content, string tip, int column, RoutedEventHandler click)
        {
            var button = new Button { Content = content, ToolTip = tip, Style = (Style)FindResource("ActionButton"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{tip}: {day.Name}");
            button.Click += click;
            Grid.SetColumn(button, column);
            row.Children.Add(button);
            return button;
        }
        Button("Edit", "Edit this day", 1, (_, _) => EditDay(day));
        Button("×", "Remove this day", 2, (_, _) => ViewModel?.ChangeMyDays(days => MyDays.Delete(days, day.Id, DateTimeOffset.UtcNow)));
        return row;
    }

    private string DayKind => (DayKindCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? MyDay.Off;

    private void EditDay(MyDay day)
    {
        _editingDay = day.Id;
        DayNameBox.Text = day.Name;
        DayKindCombo.SelectedItem = DayKindCombo.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == day.Kind);
        DayDatesBox.Text = (day.From == day.To ? day.From : day.From + " ~ " + day.To).Replace('-', '/');
        DayYearlyCheck.IsChecked = day.Yearly;
        AddDayBtn.Content = "Save";
        CancelDayBtn.Visibility = Visibility.Visible;
        DayNameBox.Focus();
    }

    private void StopEditingDay()
    {
        _editingDay = null;
        DayNameBox.Text = DayDatesBox.Text = "";
        DayYearlyCheck.IsChecked = false;
        AddDayBtn.Content = "Add";
        CancelDayBtn.Visibility = Visibility.Collapsed;
    }

    private void CancelDay_Click(object sender, RoutedEventArgs e) => StopEditingDay();

    private void DayDates_Changed(object sender, RoutedEventArgs e)
    {
        if (AddDayBtn == null) return;   // still being built
        bool empty = string.IsNullOrWhiteSpace(DayDatesBox.Text);
        var dates = MyDayInput.Parse(DayDatesBox.Text, DateTime.Today);
        // Editing changes one entry, so it takes one date or range.
        bool ok = dates != null && (_editingDay == null || dates.Count == 1);
        AddDayBtn.IsEnabled = ok;
        bool yearly = DayYearlyCheck.IsChecked == true;
        DayDatesHint.Text = empty ? "Month first: 12/29 - 1/3, or several: 2027/1/16, 2027/2/20"
            : dates == null ? "Not a date yet. Month first: 12/29 - 1/3"
            : !ok ? "Enter one date or range while editing."
            : string.Join(", ", dates.Take(4).Select(d => MyDayText.Dates(d.From, d.To, yearly))) + (dates.Count > 4 ? $" and {dates.Count - 4} more" : "");
    }

    private void AddDay_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null || MyDayInput.Parse(DayDatesBox.Text, DateTime.Today) is not { } dates) return;
        string kind = DayKind, name = MyDays.CleanName(DayNameBox.Text, kind);
        bool yearly = DayYearlyCheck.IsChecked == true;
        string? id = _editingDay;
        var now = DateTimeOffset.UtcNow;
        ViewModel.ChangeMyDays(days =>
        {
            var list = days.ToList();
            foreach (var (from, to) in dates)
            {
                var day = list.FirstOrDefault(d => d.Id == id) ?? new MyDay();
                list = MyDays.Set(list, day with { Name = name, Kind = kind, From = MyDays.Format(from), To = MyDays.Format(to), Yearly = yearly, Taken = kind == MyDay.Leave ? day.Taken : "", Deleted = false }, now);
            }
            return list;
        });
        StopEditingDay();
    }

    // ---- The same days on another PC ----

    private void CopyDays_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        try
        {
            System.Windows.Clipboard.SetText(MyDays.ToCode(ViewModel.OwnDays));
            ShowCodeText("Copied. Press Paste code here on the other PC.");
        }
        catch (System.Runtime.InteropServices.ExternalException ex) { AppLog.Warn("MyDays", ex); ShowCodeText("The clipboard is busy. Try again."); }
    }

    // An empty line below the buttons would push them off the middle of the row.
    private void ShowCodeText(string text)
    {
        DaysCodeText.Text = text;
        DaysCodeText.Visibility = Visibility.Visible;
    }

    private void PasteDays_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        string text = "";
        try { text = System.Windows.Clipboard.GetText(); }
        catch (System.Runtime.InteropServices.ExternalException ex) { AppLog.Warn("MyDays", ex); }
        var now = DateTimeOffset.UtcNow;
        if (MyDays.FromCode(text, now) is not { } days) { ShowCodeText("There is no complete My days code on the clipboard."); return; }
        var (_, added, updated) = MyDays.Add(ViewModel.OwnDays, days, now);
        if (added + updated == 0) { ShowCodeText("You already have all of these days."); return; }
        string count = string.Join(" and ", new[] { added > 0 ? $"{added} new" : "", updated > 0 ? $"{updated} changed" : "" }.Where(t => t.Length > 0));
        if (!MochiDialog.Confirm(new DialogSpec("Add these days?", $"{count}. Your other days stay.", ConfirmText: "Add", CancelText: "Cancel",
                List: days.Select(d => $"{d.Name} · {MyDayText.Dates(d)} · {MyDayText.Kind(d.Kind)}").ToList()), Window.GetWindow(this))) return;
        ViewModel.ChangeMyDays(current => MyDays.Add(current, days, now).Days);
        ShowCodeText($"Done: {count}.");
    }

    private void ShowMyDaysLink()
    {
        string folder = ViewModel?.Settings.MyDaysFolder ?? "";
        UnlinkDaysBtn.Visibility = folder.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LinkDaysBtn.Content = folder.Length > 0 ? "Change folder…" : "Choose folder…";
        DaysLinkText.Text = folder.Length > 0 ? folder + "\n" + ViewModel!.MyDaysLinkStatus : "Not linked.";
    }

    private void LinkDays_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder that all your PCs share" };
        string start = ViewModel.Settings.MyDaysFolder is { Length: > 0 } now ? now : Environment.GetEnvironmentVariable("OneDrive") ?? "";
        if (System.IO.Directory.Exists(start)) dialog.InitialDirectory = start;
        if (dialog.ShowDialog(Window.GetWindow(this)) == true && !string.IsNullOrWhiteSpace(dialog.FolderName)) ViewModel.LinkMyDays(dialog.FolderName);
        ShowMyDaysLink();
    }

    private void UnlinkDays_Click(object sender, RoutedEventArgs e)
    {
        ViewModel?.LinkMyDays("");
        ShowMyDaysLink();
    }
}
