using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Core;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace MochiDock.Views.Cards;

/// <summary>A habit and every day it was ticked.</summary>
public sealed record HabitPast(string Id, string Name, IReadOnlyList<DateTime> Days);

// The habit history: it takes the place of the countdowns and today's habits while it is open. The habits are on the left, and the
// chosen one's month on the right.
public partial class CountdownsCardView
{
    private const double DayWidth = 32, DayHeight = 22;
    private string? _historyHabit;   // the habit shown; null while the history is closed
    private DateTime _historyMonth;

    private void History_Click(object sender, RoutedEventArgs e) { if (_vm?.Habits is [var habit, ..]) OpenHistory(habit.Id); }
    private void CloseHistory_Click(object sender, RoutedEventArgs e) { _historyHabit = null; Rebuild(); }
    private void PreviousMonth_Click(object sender, RoutedEventArgs e) { _historyMonth = _historyMonth.AddMonths(-1); Rebuild(); }
    private void NextMonth_Click(object sender, RoutedEventArgs e) { _historyMonth = _historyMonth.AddMonths(1); Rebuild(); }

    private void OpenHistory(string habitId)
    {
        CloseNewHabitBox();
        _historyHabit = habitId;
        _historyMonth = DateTime.Today;
        Rebuild();
    }

    // False when there is nothing (more) to show, also after the last habit was deleted.
    private bool RenderHistory(ViewModels.MainViewModel vm)
    {
        bool open = _historyHabit != null && vm.Habits.Count > 0;
        if (open) RenderHistory(vm.Habits.Select(h => new HabitPast(h.Id, h.Name, vm.Activity.HabitDays(h.Id).ToList())).ToList(), DateTime.Today, vm.Settings.WeekStartsOnMonday);
        else _historyHabit = null;
        ShowHistory(open);
        return open;
    }

    private void ShowHistory(bool open)
    {
        HistoryPanel.Visibility = CloseHistoryButton.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        HabitStrip.Visibility = ListScroller.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        Heading.Text = open ? "Habit history" : "Countdowns";
        if (!open) return;
        CountdownsCount.Text = "";
        CountdownEmptyPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>Draws the habits and the chosen one's month from plain data.</summary>
    internal void RenderHistory(IReadOnlyList<HabitPast> habits, DateTime today, bool mondayFirst)
    {
        var shown = habits.FirstOrDefault(h => h.Id == _historyHabit) ?? habits[0];
        _historyHabit = shown.Id;
        _historyMonth = HabitHistory.Clamp(_historyMonth, today);

        HistoryHabits.Children.Clear();
        foreach (var habit in habits)
        {
            var button = Chip(habit.Name, habit == shown);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(button, $"Show {habit.Name}");
            string id = habit.Id;
            button.Click += (_, _) => { _historyHabit = id; Rebuild(); };
            HistoryHabits.Children.Add(button);
        }

        HistorySummary.Text = HabitHistory.Summary(shown.Days, _historyMonth, today);
        HistoryMonthText.Text = DateDisplay.Month(_historyMonth);
        PreviousMonthButton.IsEnabled = _historyMonth > HabitHistory.FirstMonth(today);
        NextMonthButton.IsEnabled = _historyMonth < HabitHistory.MonthOf(today);

        HistoryDays.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            string name = CultureInfo.InvariantCulture.DateTimeFormat.GetShortestDayName((DayOfWeek)((i + (mondayFirst ? 1 : 0)) % 7));
            HistoryDays.Children.Add(new TextBlock { Text = name, Style = (Style)FindResource("CardCaptionText"), Foreground = (Brush)FindResource("IslandMutedInkBrush"), HorizontalAlignment = HorizontalAlignment.Center });
        }
        foreach (var day in HabitHistory.Month(shown.Days, _historyMonth, today, mondayFirst))
            HistoryDays.Children.Add(day.Day is { } date ? DayCell(shown, day, date) : new Border { Width = DayWidth, Height = DayHeight });
    }

    private Button DayCell(HabitPast habit, HabitDay day, DateTime date)
    {
        var cell = Chip(date.Day.ToString(CultureInfo.InvariantCulture), day.Done);
        cell.Width = DayWidth;
        cell.Height = DayHeight;
        cell.Padding = new Thickness(0);
        cell.Margin = new Thickness(1);
        if (day.IsToday) cell.BorderBrush = (Brush)FindResource("IslandAccentBrush");
        if (!day.CanChange)
        {
            // Not disabled: a disabled chip fades, and an old tick would look like less of one.
            cell.IsHitTestVisible = false;
            cell.Focusable = false;
            if (!day.Done) { cell.Background = System.Windows.Media.Brushes.Transparent; cell.BorderBrush = System.Windows.Media.Brushes.Transparent; cell.Foreground = (Brush)FindResource("IslandMutedInkBrush"); }
        }
        AutomationProperties.SetName(cell, $"{DateDisplay.Full(date)}, {(day.Done ? "done" : "not done")}");
        cell.ToolTip = day.Done ? "Click to take the tick away" : "Click to tick this day";
        cell.Click += (_, _) => { _vm?.SetHabitDone(habit.Id, !day.Done, date); Rebuild(); };
        return cell;
    }
}
