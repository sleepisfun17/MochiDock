using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Core;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace MochiDock.Views.Cards;

// The Log tab: the last seven days by the five prayers. Off unless Settings > Weather & Prayer > Prayer log is on.
public partial class PrayerCardView
{
    private int _logWeeksBack;

    private void LogTab_Click(object sender, RoutedEventArgs e)
    {
        _logWeeksBack = 0;
        ShowTab(LogTabBtn);
        RefreshLog();
    }

    private void LogEarlier_Click(object sender, RoutedEventArgs e) { _logWeeksBack++; RefreshLog(); }
    private void LogLater_Click(object sender, RoutedEventArgs e) { _logWeeksBack = Math.Max(0, _logWeeksBack - 1); RefreshLog(); }

    private void RefreshLog()
    {
        if (ViewModel is not { } vm) return;
        // "Today" and what has begun follow the prayer place, like the schedule.
        var schedule = vm.CurrentPrayerSchedule;
        var today = schedule is { TimeZoneId.Length: > 0 } ? schedule.Date.Date : DateTime.Today;
        var begun = schedule is { TimeZoneId.Length: > 0 }
            ? schedule.Instants().Take(PrayerLog.Prayers.Count).Select(p => p.At <= schedule.NowUtc).ToArray() : null;
        BuildLog(vm.PrayerLog.Data, today, begun, () => { vm.PrayerLog.Save(); RefreshLog(); });
    }

    /// <summary>Draws the log. <paramref name="begun"/> says which of today's prayers have started; null when the times are not known.</summary>
    internal void BuildLog(PrayerLogData data, DateTime today, IReadOnlyList<bool>? begun, Action changed)
    {
        (int Row, int Column)? focus = System.Windows.Input.Keyboard.FocusedElement is Button { Tag: ValueTuple<int, int> cell } focused && LogGrid.Children.Contains(focused) ? cell : null;
        LogLaterBtn.IsEnabled = _logWeeksBack > 0;
        LogGrid.Children.Clear();
        LogGrid.RowDefinitions.Clear();
        LogGrid.ColumnDefinitions.Clear();
        LogGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        for (int d = 0; d < 7; d++) LogGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r <= PrayerLog.Prayers.Count; r++) LogGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Place(UIElement element, int row, int column) { Grid.SetRow(element, row); Grid.SetColumn(element, column); LogGrid.Children.Add(element); }
        TextBlock Label(string text, string brush, HorizontalAlignment align)
        {
            var label = new TextBlock { Text = text, Style = (Style)FindResource("CardCaptionText"), HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return label;
        }

        var first = today.AddDays(-6 - 7 * _logWeeksBack);
        int prayed = 0, open = 0;
        for (int d = 0; d < 7; d++)
        {
            var day = first.AddDays(d);
            Place(Label($"{day.ToString("ddd", CultureInfo.InvariantCulture)[..2]} {day.Day}", day == today ? "IslandAccentBrush" : "IslandMutedInkBrush", HorizontalAlignment.Center), 0, d + 1);
            for (int p = 0; p < PrayerLog.Prayers.Count; p++)
            {
                var mark = PrayerLog.Get(data, day, p);
                bool started = day < today || begun == null || begun[p];
                if (started) open++;
                if (mark is PrayerMark.Prayed or PrayerMark.MadeUp) prayed++;
                Place(Cell(day, p, mark, started), p + 1, d + 1);
            }
        }
        for (int p = 0; p < PrayerLog.Prayers.Count; p++) Place(Label(PrayerLog.Prayers[p], "IslandInkBrush", HorizontalAlignment.Left), p + 1, 0);

        Button Cell(DateTime day, int prayer, PrayerMark mark, bool started)
        {
            // A sign as well as a color, so the marks do not depend on telling green from red.
            string status = mark switch { PrayerMark.Prayed => "Prayed", PrayerMark.Missed => "Missed", PrayerMark.MadeUp => "Made up", _ => started ? "Not logged" : "Not yet" };
            var button = new Button
            {
                Style = (Style)FindResource("ActionButton"), Width = 30, Height = 21, Padding = new Thickness(0), Margin = new Thickness(0, 2, 0, 2),
                Content = mark switch { PrayerMark.Prayed => "✓", PrayerMark.Missed => "✕", PrayerMark.MadeUp => "✓", _ => "" },
                IsEnabled = started || mark != PrayerMark.None,
                Tag = (prayer, (day - first).Days),
                ToolTip = $"{PrayerLog.Prayers[prayer]} · {DateDisplay.Short(day)} · {status}"
            };
            AutomationProperties.SetName(button, (string)button.ToolTip);
            // An outline keeps an empty cell visible in Matcha, where the button has the color of the panel.
            button.BorderThickness = new Thickness(1);
            button.SetResourceReference(BorderBrushProperty, "IslandSubCardBorderBrush");
            string? brush = mark switch { PrayerMark.Prayed or PrayerMark.MadeUp => "IslandPositiveBrush", PrayerMark.Missed => "IslandNegativeBrush", _ => null };
            if (brush != null) button.SetResourceReference(BorderBrushProperty, brush);
            if (mark == PrayerMark.MadeUp) button.SetResourceReference(ForegroundProperty, brush!);
            else if (brush != null)
            {
                button.SetResourceReference(BackgroundProperty, brush);
                button.SetResourceReference(ForegroundProperty, "IslandGroundBrush");
            }
            button.Click += (_, _) => { PrayerLog.Set(data, day, prayer, PrayerLog.After(mark)); changed(); };
            return button;
        }

        LogSummaryText.Text = _logWeeksBack == 0 ? $"Last 7 days: {prayed} of {open} prayed" : $"{DateDisplay.Short(first)} – {DateDisplay.Short(first.AddDays(6))}: {prayed} of {open} prayed";
        var owed = PrayerLog.Owed(data);
        LogHintText.Text = owed.Sum() == 0 ? "Click once for prayed, twice for missed." : "To make up. Click one when you have prayed it:";
        LogOwedPanel.Children.Clear();
        for (int p = 0; p < owed.Count; p++)
        {
            if (owed[p] == 0) continue;
            int prayer = p;
            var chip = new Button { Style = (Style)FindResource("ActionButton"), Content = $"{PrayerLog.Prayers[p]} {owed[p]}", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0), ToolTip = "Marks the oldest missed one as made up" };
            AutomationProperties.SetName(chip, $"{PrayerLog.Prayers[p]}, {owed[p]} to make up");
            chip.Click += (_, _) => { if (PrayerLog.MakeUp(data, prayer)) changed(); };
            LogOwedPanel.Children.Add(chip);
        }

        // The cells were built again: give the keyboard its place back.
        if (focus is { } at) LogGrid.Children.OfType<Button>().FirstOrDefault(b => b.Tag is ValueTuple<int, int> t && t == at)?.Focus();
    }
}
