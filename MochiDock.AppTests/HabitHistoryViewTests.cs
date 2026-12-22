using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>The habit history of the Countdowns card, drawn from plain data.</summary>
[Collection(WpfCollection.Name)]
public sealed class HabitHistoryViewTests(WpfFixture wpf)
{
    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void AMonthFitsAndOnlyTheLastWeekCanBeChanged(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var card = new CountdownsCardView();
        // August 2026 starts on a Saturday, so with Monday first it needs six rows.
        var today = new DateTime(2026, 8, 31);
        var habits = Enumerable.Range(0, 9).Select(i => new HabitPast("h" + i, i == 0 ? "Drink water" : "A habit with a longer name " + i, Enumerable.Range(0, 60).Where(d => d % 5 != 3).Select(d => today.AddDays(-d)).ToList())).ToList();
        card.Render(new CountdownsModel([], [], true));
        void Call(string name, params object[] values) => typeof(CountdownsCardView).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, values.Select(v => v.GetType()).ToArray())!.Invoke(card, values);
        typeof(CountdownsCardView).GetField("_historyMonth", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(card, today);
        card.RenderHistory(habits, today, mondayFirst: true);
        Call("ShowHistory", true);
        CardPicture.Render(card, 340 - 36, "habits-" + theme);

        var panel = (FrameworkElement)card.FindName("HistoryPanel");
        var days = ((Panel)card.FindName("HistoryDays")).Children.OfType<Button>().ToList();
        Assert.Equal(31, days.Count);
        Assert.Equal(8, days.Count(d => d.IsHitTestVisible));
        var last = days[^1];
        Assert.True(last.TranslatePoint(new Point(0, last.ActualHeight), panel).Y <= panel.ActualHeight + 0.5, $"the last row ends at {last.TranslatePoint(new Point(0, last.ActualHeight), panel).Y} of {panel.ActualHeight}");
        Assert.EndsWith("done", AutomationProperties.GetName(last));
        Assert.False(((Button)card.FindName("NextMonthButton")).IsEnabled);
        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)card.FindName("HabitStrip")).Visibility);

        card.Render(new CountdownsModel([], [new("h0", "Drink water", true, 3, 4), new("h1", "Read", false, 0, 2)], true));
        Call("ShowHistory", false);
        CardPicture.Render(card, 340 - 36, "habits-closed-" + theme);
        Assert.Equal(Visibility.Visible, ((FrameworkElement)card.FindName("HabitStrip")).Visibility);
        Assert.Equal("Countdowns", ((TextBlock)card.FindName("Heading")).Text);
    });
}
