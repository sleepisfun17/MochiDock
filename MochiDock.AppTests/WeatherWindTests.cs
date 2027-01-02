using System.Windows;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Wind in the Weather card: the line under the condition, the hours, the days and the Windy button.</summary>
[Collection(WpfCollection.Name)]
public sealed class WeatherWindTests(WpfFixture wpf)
{
    private static WeatherInfo Windy()
    {
        var start = new DateTime(2027, 1, 4, 7, 0, 0);
        double[] speeds = [2, 2, 3, 5, 6, 8, 9, 10, 9, 8, 5, 3];
        var info = new WeatherInfo
        {
            Temperature = 4, FeelsLike = 1, Humidity = 53, PressureHpa = 1011, PressureTrend = PressureTrend.Falling,
            Sunrise = start.Date.AddHours(6).AddMinutes(57), Sunset = start.Date.AddHours(16).AddMinutes(50),
            WindSpeed = 2.1f, WindFrom = 270, Uv = 8, AirQuality = 142, Latitude = 34.71, Longitude = 137.73
        };
        for (int i = 0; i < speeds.Length; i++)
            info.HourlyList.Add(new HourlyForecast { Time = start.AddHours(i), Temp = 4 + i, Wind = new Wind(speeds[i], speeds[i] * 1.5, 285) });
        info.DailyList.Add(new DailyForecast { DayName = "Today", MaxTemp = 11, MinTemp = 3, Wind = new Wind(10, 15, 285) });
        info.DailyList.Add(new DailyForecast { DayName = "Tomorrow", MaxTemp = 29, MinTemp = 22, Wind = new Wind(21, 34, 190) });
        info.DailyList.Add(new DailyForecast { DayName = "Wed", MaxTemp = 9, MinTemp = -2, Wind = new Wind(3, 6, 90) });
        info.WindOutlook = Winds.Outlook([.. info.HourlyList.Select(h => (h.Time, h.Wind!))], start);
        return info;
    }

    private static WeatherCardView Card(WeatherInfo info) => new()
    {
        DataContext = new { WeatherInfo = info, WeatherCityDisplay = "Hamamatsu", WeatherDisplayText = info.DisplayText, WeatherConditionText = "Thunderstorm w/ Hail", IsWeatherLoading = false, IsWeatherHourlyUnavailable = false, IsWeatherDailyUnavailable = false }
    };

    [Fact]
    public void WindFitsInEveryTheme() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha, ThemePolicy.Hojicha, ThemePolicy.KuroNight, ThemePolicy.Penguin })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var card = Card(Windy());
            CardPicture.Render(card, WeatherCardView.DockHeight - 36, "wind-" + theme);
            var texts = CardPicture.Descendants(card).OfType<TextBlock>().Where(t => t.IsVisible || t.ActualWidth > 0).ToList();
            var line = texts.Single(t => t.Text == "Strong wind 12:00 to 17:00, up to 10 m/s, gusts 15");
            Assert.Equal(card.FindResource("IslandRedBrush").ToString(), line.Foreground.ToString());
            Assert.Equal(card.FindResource("IslandPositiveBrush").ToString(), texts.First(t => t.Text == "2").Foreground.ToString());
            Assert.Contains(texts, t => t.Text == "/34");

            // Nothing is cut off at the bottom, and no day's wind runs into its name.
            var days = CardPicture.Descendants(card).OfType<ItemsControl>().Last();
            Assert.True(days.TranslatePoint(new Point(0, days.ActualHeight), card).Y <= card.ActualHeight + 0.5);
            Assert.True(days.ActualHeight >= 48, $"{theme}: the days have only {days.ActualHeight}");
            foreach (var t in texts.Where(t => t.ActualWidth > 0)) Assert.True(t.DesiredSize.Width <= t.ActualWidth + t.Margin.Left + t.Margin.Right + 1, $"{theme}: {t.Text} is cut off");
        }
    });

    [Fact]
    public void TheTaskbarCardHasGustsAndTheStrongHours() => wpf.Run(() =>
    {
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            AppResources.Load();
            ThemeService.ApplyTheme(new Window(), theme);
            var host = new TaskbarReadoutViewModelTests.FakeHost { Weather = Windy() };
            host.Weather.WindGust = 5.4;
            var vm = new ViewModels.TaskbarReadoutViewModel(host);
            var rows = vm.BuildHoverInfo(TaskbarBlockKind.Weather, [new(TaskbarBlockKind.Weather, "4°", "", false, false, "Weather")])!.Rows;
            Assert.Equal("2.1 m/s, gusts 5", rows.Single(r => r.Label == "Wind").Value);
            var strong = rows.Single(r => r.Label == "Strong wind");
            Assert.Equal(("12:00 to 17:00", IndexLevel.High), (strong.Value, strong.Level));
            var panel = new StackPanel { Width = 256, Margin = new Thickness(12) };
            foreach (var row in rows) panel.Children.Add(MochiDock.Views.TaskbarHoverCardWindow.BuildRowElement(row));
            var frame = new Border { Child = panel };
            frame.SetResourceReference(Border.BackgroundProperty, "IslandSurfaceBrush");
            frame.Measure(new Size(280, 320));
            frame.Arrange(new Rect(0, 0, 280, 320));
            frame.UpdateLayout();
            CardPicture.Save(frame, 280, 320, "taskbar-wind-" + theme);
        }
    });

    [Fact]
    public void WithoutWindNothingIsShownForIt() => wpf.Run(() =>
    {
        AppResources.Load();
        var info = Windy();
        foreach (var h in info.HourlyList) h.Wind = null;
        foreach (var d in info.DailyList) d.Wind = null;
        info.WindOutlook = null;
        info.Latitude = info.Longitude = 0;
        var card = Card(info);
        CardPicture.Render(card, WeatherCardView.DockHeight - 36, "wind-none");
        Assert.All(CardPicture.Descendants(card).OfType<WindReadout>(), w => Assert.Equal(Visibility.Collapsed, w.Visibility));
        Assert.Equal(Visibility.Collapsed, CardPicture.Descendants(card).OfType<Button>().Single(b => b.Content is TextBlock { Text: "Windy" }).Visibility);
    });
}
