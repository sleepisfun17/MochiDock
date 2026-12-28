using System.Windows;
using MochiDock.Core;

namespace MochiDock.Views.Cards;

// The two pages of the Today card, while the world clock is on: the calendar with the tasks, and the world clock.
public partial class TodayCardView
{
    /// <summary>What the row of the two buttons adds to the card.</summary>
    public const double PageSwitchHeight = 32;

    private void CalendarPage_Click(object sender, RoutedEventArgs e) => ShowCalendarPage();
    private void WorldClockPage_Click(object sender, RoutedEventArgs e) => ShowPage(worldClock: true);
    private void ShowCalendarPage() => ShowPage(worldClock: false);

    private void ShowPage(bool worldClock)
    {
        CalendarPageBtn.Tag = worldClock ? null : "Selected";
        WorldClockPageBtn.Tag = worldClock ? "Selected" : null;
        CalendarPanel.Visibility = worldClock ? Visibility.Collapsed : Visibility.Visible;
        WorldClockPanel.Visibility = worldClock ? Visibility.Visible : Visibility.Collapsed;
        WorldClockPanel.Reset();
        if (worldClock) UpdateWorldClock();
    }

    private void UpdateWorldClock()
    {
        bool on = _owner?.EnableWorldClock == true;
        PageSwitch.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (WorldClockPanel.Visibility != Visibility.Visible) return;
        if (on) WorldClockPanel.Show(_owner!.WorldClockCities);
        else ShowCalendarPage();
    }
}
