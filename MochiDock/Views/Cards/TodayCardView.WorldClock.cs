using System.Windows;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

// The pages of the Today card, while the day log or the world clock is on: the calendar with the tasks, the calendar with the log of
// the selected day, and the world clock.
public partial class TodayCardView
{
    private enum TodayPage { Calendar, Log, WorldClock }

    /// <summary>What the row of the buttons adds to the card.</summary>
    public const double PageSwitchHeight = 32;

    private TodayPage _page;
    private bool IsLogPage => _page == TodayPage.Log;

    private void CalendarPage_Click(object sender, RoutedEventArgs e) => ShowCalendarPage();
    private void WorldClockPage_Click(object sender, RoutedEventArgs e) => ShowPage(TodayPage.WorldClock);
    private void ShowCalendarPage() => ShowPage(TodayPage.Calendar);

    private void LogPage_Click(object sender, RoutedEventArgs e)
    {
        // The days are shared: one clicked for the log must not move a task that is being edited.
        CancelEdit(rerender: false);
        CloseNote(save: true);
        CloseSearch(rerender: false);
        _week = false;
        ShowPage(TodayPage.Log);
    }

    private void ShowPage(TodayPage page)
    {
        bool dotsChange = IsLogPage != (page == TodayPage.Log);
        if (IsLogPage && dotsChange) LogPanel.Close();
        _page = page;
        CalendarPageBtn.Tag = page == TodayPage.Calendar ? "Selected" : null;
        LogPageBtn.Tag = page == TodayPage.Log ? "Selected" : null;
        WorldClockPageBtn.Tag = page == TodayPage.WorldClock ? "Selected" : null;
        CalendarPanel.Visibility = page == TodayPage.WorldClock ? Visibility.Collapsed : Visibility.Visible;
        AgendaPanel.Visibility = page == TodayPage.Log ? Visibility.Collapsed : Visibility.Visible;
        LogPanel.Visibility = page == TodayPage.Log ? Visibility.Visible : Visibility.Collapsed;
        WorldClockPanel.Visibility = page == TodayPage.WorldClock ? Visibility.Visible : Visibility.Collapsed;
        WorldClockPanel.Reset();
        if (page == TodayPage.WorldClock) UpdateWorldClock();
        if (dotsChange && IsVisible) Render();
    }

    private void UpdateWorldClock()
    {
        bool clock = _owner?.EnableWorldClock == true, log = _owner?.EnableDayLog == true;
        PageSwitch.Visibility = clock || log ? Visibility.Visible : Visibility.Collapsed;
        WorldClockPageBtn.Visibility = clock ? Visibility.Visible : Visibility.Collapsed;
        LogPageBtn.Visibility = log ? Visibility.Visible : Visibility.Collapsed;
        if (_page == TodayPage.WorldClock && clock) WorldClockPanel.Show(_owner!.WorldClockCities);
        else if (_page == TodayPage.WorldClock || IsLogPage && !log) ShowCalendarPage();
    }

    private void LogChanged() { if (IsLogPage) Render(); }

    private void RenderLog()
    {
        if (IsLogPage && _owner != null) LogPanel.Show(_owner, _selected);
    }
}
