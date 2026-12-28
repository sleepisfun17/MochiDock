using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>The World clock page of the Today card, its switch, and its list in the settings.</summary>
[Collection(WpfCollection.Name)]
public sealed class WorldClockPageTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 7, 15, 0, TimeSpan.FromHours(9));

    private static List<WorldClockCity> Cities(params string[] names) => names.Select(n => new WorldClockCity { City = n }).ToList();
    private static T Part<T>(FrameworkElement view, string name) => (T)view.FindName(name);
    private static void Call(object target, string method, params object?[] args) => target.GetType().GetMethod(method, Private, args.Select(a => a?.GetType() ?? typeof(object)).ToArray())!.Invoke(target, args);
    private static string[] Texts(DependencyObject root) => CardPicture.Descendants(root).OfType<TextBlock>().Where(t => t.IsVisible || t.ActualWidth > 0).Select(t => t.Text).ToArray();

    private static MainViewModel Model(AppSettings settings)
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, settings);
        return model;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public void EveryRowFitsInEveryTheme(int rows) => wpf.Run(() =>
    {
        AppResources.Load();
        string[] names = ["Jakarta", "London", "New York", "Kuala Lumpur", "Mumbai", "Buenos Aires"];
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha, ThemePolicy.Hojicha, ThemePolicy.KuroNight, ThemePolicy.Penguin })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var page = new WorldClockPage();
            page.Show(Cities(names[..(rows - 1)]), Now, Tokyo);
            // The Today card's 392 without the page switch.
            CardPicture.Render(page, 360 - 36, $"world-clock-{rows}-{theme}");
            var panel = Part<StackPanel>(page, "RowsPanel");
            var timeline = Part<Grid>(page, "Timeline");
            Assert.Equal(rows, panel.Children.Count);
            Assert.True(panel.ActualHeight <= timeline.ActualHeight, $"{theme}: rows are {panel.ActualHeight}, there is {timeline.ActualHeight}");
            foreach (var text in CardPicture.Descendants(page).OfType<TextBlock>().Where(t => t.ActualWidth > 0))
            {
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(text.DesiredSize.Width <= text.ActualWidth + text.Margin.Left + text.Margin.Right + 0.6, $"{theme}: '{text.Text}' is cut off");
            }
            foreach (Grid row in panel.Children) Assert.True(((StackPanel)row.Children[0]).ActualHeight <= row.Height + 0.6, $"{theme}: a name of {((StackPanel)row.Children[0]).ActualHeight} in a row of {row.Height}");
            // The marker is at 7:15 on the bars.
            var bar = CardPicture.Descendants(panel).OfType<WorldClockBar>().First();
            var marker = Part<Border>(page, "AtMarker");
            Assert.Equal(bar.TranslatePoint(new Point(bar.ActualWidth * 7.25 / 24, 0), timeline).X, marker.TranslatePoint(new Point(1, 0), timeline).X, 1.0);
        }
    });

    [Fact]
    public void TheEmptyListAsksForCities() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var page = new WorldClockPage();
        page.Show([], Now, Tokyo);
        CardPicture.Render(page, 324, "world-clock-empty");
        Assert.Contains("Add the cities you want to see.", Texts(page));
        page.Show(Cities("London"), Now, Tokyo);
        Assert.Equal(Visibility.Collapsed, Part<StackPanel>(page, "EmptyPanel").Visibility);
    });

    [Fact]
    public void LookingAheadChangesEveryTimeAndNowGoesBack() => wpf.Run(() =>
    {
        AppResources.Load();
        var page = new WorldClockPage();
        page.Show(Cities("Jakarta"));
        CardPicture.Render(page, 324, "world-clock-now");
        var now = Part<Button>(page, "NowButton");
        Assert.Equal(Visibility.Hidden, now.Visibility);
        Call(page, "LookAt", new Point(-50, 0));   // left of the bars: the start of the day
        Assert.Equal(Visibility.Visible, now.Visibility);
        Assert.Contains("00:00", Texts(Part<StackPanel>(page, "RowsPanel")));
        Assert.Contains("You, ", AutomationProperties.GetName(Part<Grid>(page, "Timeline")));
        Call(page, "Now_Click", now, new RoutedEventArgs());
        Assert.Equal(Visibility.Hidden, now.Visibility);
        // A new day begins while looking ahead: back to now.
        page.Show(Cities("Jakarta"), Now, Tokyo);
        typeof(WorldClockPage).GetField("_at", Private)!.SetValue(page, (DateTimeOffset?)Now.AddHours(3));
        page.Show(Cities("Jakarta"), Now, Tokyo);
        Assert.Equal(Visibility.Visible, now.Visibility);
        page.Show(Cities("Jakarta"), Now.AddDays(1), Tokyo);
        Assert.Equal(Visibility.Hidden, now.Visibility);
    });

    [Fact]
    public void TheSwitchIsThereOnlyWhileTheWorldClockIsOn() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var settings = new AppSettings { WorldClockCities = Cities("Jakarta", "London") };
        var view = new TodayCardView();
        typeof(TodayCardView).GetField("_owner", Private)!.SetValue(view, Model(settings));
        var pages = Part<StackPanel>(view, "PageSwitch");
        var calendar = Part<Grid>(view, "CalendarPanel");
        var clock = Part<WorldClockPage>(view, "WorldClockPanel");
        Call(view, "UpdateWorldClock");
        CardPicture.Render(view, 324, "today-world-clock-off");
        double before = calendar.ActualHeight;
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, Visibility.Collapsed), (pages.Visibility, calendar.Visibility, clock.Visibility));

        settings.EnableWorldClock = true;
        Call(view, "UpdateWorldClock");
        CardPicture.Render(view, 324 + TodayCardView.PageSwitchHeight, "today-world-clock-on");
        ((Border)view.Parent).Height = 324 + TodayCardView.PageSwitchHeight;
        CardPicture.Render(view, 324 + TodayCardView.PageSwitchHeight, "today-world-clock-on");
        Assert.Equal((Visibility.Visible, Visibility.Visible), (pages.Visibility, calendar.Visibility));
        Assert.Equal(before, calendar.ActualHeight, 0.5);   // the calendar keeps its size

        Call(view, "WorldClockPage_Click", view, new RoutedEventArgs());
        CardPicture.Render(view, 324 + TodayCardView.PageSwitchHeight, "today-world-clock-page");
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, "Selected"), (calendar.Visibility, clock.Visibility, Part<Button>(view, "WorldClockPageBtn").Tag));
        Assert.Contains("Jakarta", Texts(clock));

        // A reminder, or closing the dock, goes back to the calendar; so does turning it off.
        Call(view, "ShowCalendarPage");
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (calendar.Visibility, clock.Visibility));
        Call(view, "WorldClockPage_Click", view, new RoutedEventArgs());
        settings.EnableWorldClock = false;
        Call(view, "UpdateWorldClock");
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, Visibility.Collapsed), (pages.Visibility, calendar.Visibility, clock.Visibility));
    });

    [Fact]
    public void AReminderAsksForTheCalendar() => wpf.Run(() =>
    {
        var model = Model(new AppSettings());
        typeof(MainViewModel).GetField("_activeCardType", Private)!.SetValue(model, IslandCardType.Today);
        typeof(MainViewModel).GetField("_isExpanded", Private)!.SetValue(model, true);   // already open on Today: only the page can change
        int asked = 0;
        model.TodayRequested += () => asked++;
        model.ShowToday(false);
        Assert.Equal(1, asked);
    });

    [Fact]
    public void TheSettingsListTheCitiesAndFindOthers() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var view = new CalendarSectionView();
        var list = Part<StackPanel>(view, "WorldCitiesPanel");
        var search = Part<TextBox>(view, "CitySearchBox");
        var results = Part<StackPanel>(view, "CityResultsPanel");
        var hint = Part<TextBlock>(view, "CitySearchHint");
        void Show(IReadOnlyList<WorldClockCity> cities) => typeof(CalendarSectionView).GetMethod("ShowCities", Private)!.Invoke(view, [cities]);

        Show([new WorldClockCity { City = "Jakarta", Label = "Mom" }, new WorldClockCity { City = "London" }]);
        Assert.Equal(2, list.Children.Count);
        var first = (Grid)list.Children[0];
        Assert.Equal(("Jakarta, Indonesia", "Mom"), (first.Children.OfType<TextBlock>().Single().Text, first.Children.OfType<TextBox>().Single().Text));
        Assert.Equal([false, true, true], first.Children.OfType<Button>().Select(b => b.IsEnabled));
        search.Text = "indonesia";
        Assert.Equal(["Bali, Indonesia", "Jayapura, Indonesia", "Makassar, Indonesia"], results.Children.OfType<Button>().Select(b => (string)b.Content));
        var frame = new Border { Child = view, Width = 620, Padding = new Thickness(14) };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        frame.Measure(new Size(620, 3000));
        frame.Arrange(new Rect(0, 0, 620, 3000));
        frame.UpdateLayout();
        CardPicture.Save(frame, 620, 1300, "world-clock-settings");
        search.Text = "atlantis";
        Assert.Equal((0, Visibility.Visible), (results.Children.Count, hint.Visibility));
        Show(Cities("Jakarta", "London", "New York", "Rome", "Cairo", "Seoul"));
        Assert.False(search.IsEnabled);
        Assert.StartsWith("That is the most", hint.Text);
        Assert.Equal(SettingsSections.Calendar, SettingsSections.Resolve("world-clock"));
        Assert.Contains(CardPicture.Descendants(view).OfType<MochiDock.Views.Settings.SettingRow>(), r => r.Label == SettingsSections.RowOf("world-clock"));
    });
}
