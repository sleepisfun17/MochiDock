using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>The Today calendar draws Indonesia's joint leave apart from real holidays.</summary>
[Collection(WpfCollection.Name)]
public sealed class JointLeaveCalendarTests(WpfFixture wpf)
{
    [Fact]
    public void JointLeaveIsOrangeAndAHolidayIsRed() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { MochiDock.Core.ThemePolicy.Matcha, MochiDock.Core.ThemePolicy.Default })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var view = Show(new DateTime(2026, 12, 24));
            var (leave, leaveName) = Day(view, 24);
            var (christmas, christmasName) = Day(view, 25);
            Assert.Same(Application.Current.FindResource("IslandOrangeBrush"), leave.Foreground);
            Assert.Same(Application.Current.FindResource("IslandNegativeBrush"), christmas.Foreground);
            Assert.Contains("Joint leave", leaveName);
            Assert.DoesNotContain("holiday", leaveName);
            Assert.Contains("1 holiday", christmasName);
        }
    });

    [Fact]
    public void AnUnannouncedYearSaysSoInTheBanner() => wpf.Run(() =>
    {
        AppResources.Load();
        var view = Show(new DateTime(2060, 6, 15));
        Assert.Equal(1.0, ((Border)view.FindName("HolidayBanner")).Opacity);
        Assert.Contains("2060 holidays are not announced yet", ((TextBlock)view.FindName("HolidayBannerText")).Text);
    });

    // Without a view model both countries are on, as in the render harness.
    private static TodayCardView Show(DateTime day)
    {
        var view = new TodayCardView();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(TodayCardView).GetField("_month", flags)!.SetValue(view, new DateTime(day.Year, day.Month, 1));
        typeof(TodayCardView).GetField("_selected", flags)!.SetValue(view, day);
        typeof(TodayCardView).GetMethod("Render", flags, Type.EmptyTypes)!.Invoke(view, null);
        return view;
    }

    private static (TextBlock Text, string Name) Day(TodayCardView view, int day)
    {
        var button = ((Panel)view.FindName("DaysPanel")).Children.OfType<Button>()
            .Single(b => AutomationProperties.GetName(b).StartsWith(new DateTime(2026, 12, day).ToString("D", System.Globalization.CultureInfo.CurrentCulture)));
        return (((Grid)button.Content).Children.OfType<TextBlock>().First(t => t.Text == day.ToString()), AutomationProperties.GetName(button));
    }
}
