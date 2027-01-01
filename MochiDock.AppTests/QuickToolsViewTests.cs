using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Quick timers in the Focus card, a rate target in the FX card, and air quality that arrives after the weather.</summary>
[Collection(WpfCollection.Name)]
public sealed class QuickToolsViewTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private)!.SetValue(target, value);
    private static object? Call(object target, string method, params object?[] args) => target.GetType().GetMethod(method, Private)!.Invoke(target, args);

    private static MainViewModel Model()
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        Set(model, "_settings", new AppSettings());
        Set(model, "_timersPath", Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "timers.json"));
        Set(model, "_timersToAnnounce", new List<QuickTimer>());
        Set(model, "_isWorkstationLocked", true);   // nothing may take the capsule in these tests
        Set(model, "_tasksService", new TasksService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "tasks.json")));
        Set(model, "_pomodoroService", new PomodoroService(() => DateTimeOffset.UnixEpoch));
        return model;
    }

    [Fact]
    public void TimersAreKeptAndAnnouncedOnce() => wpf.Run(() =>
    {
        var model = Model();
        Assert.NotNull(model.StartTimer("tea"));
        for (int i = 1; i <= QuickTimers.MaxTimers; i++) Assert.Null(model.StartTimer($"tea {i} min"));
        Assert.NotNull(model.StartTimer("one more 5 min"));
        var waiting = (List<QuickTimer>)typeof(MainViewModel).GetField("_timersToAnnounce", Private)!.GetValue(model)!;

        var now = DateTimeOffset.UtcNow.AddSeconds(90);
        Call(model, "TickTimers", now);
        Call(model, "TickTimers", now.AddSeconds(1));
        Assert.Single(waiting);                        // told once, and it waits: the PC is locked
        Assert.True(model.TimerRows[0].IsDone);
        Assert.Null(model.StartTimer("one more 5 min"));   // takes the ended one's place
        Assert.Equal(QuickTimers.MaxTimers, model.TimerCount);

        var later = Model();
        Set(later, "_timersPath", typeof(MainViewModel).GetField("_timersPath", Private)!.GetValue(model)!);
        Call(later, "LoadTimers");
        Assert.Equal(model.TimerRows.Select(r => r.Timer.Id), later.TimerRows.Select(r => r.Timer.Id));
        Assert.Equal(model.TimerPresets.Select(p => p.Text), later.TimerPresets.Select(p => p.Text));
        Assert.Equal(QuickTimers.MaxPresets, later.TimerPresets.Count);
        later.RemoveTimerPreset(later.TimerPresets[0]);
        Assert.DoesNotContain(model.TimerPresets[0].Text, later.TimerPresets.Select(p => p.Text));

        // An ended timer that waits to be announced runs again instead.
        model.RemoveTimer(model.TimerRows[^1]);
        Assert.Null(model.StartTimer("late 1 min"));
        waiting.Add(model.TimerRows[^1].Timer);
        model.AddTimerMinute(model.TimerRows[^1]);
        Assert.DoesNotContain(model.TimerRows[^1].Timer, waiting);
        Assert.True(model.TimerRows[^1].Timer.EndsAt > DateTimeOffset.UtcNow.AddSeconds(100));
        model.RestartTimer(model.TimerRows[^1]);
        Assert.True(model.TimerRows[^1].Timer.EndsAt < DateTimeOffset.UtcNow.AddSeconds(61));

        foreach (var row in later.TimerRows.ToList()) later.RemoveTimer(row);
        foreach (var row in model.TimerRows.ToList()) model.RemoveTimer(row);
        Assert.Equal(0, model.TimerCount);
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void TheFocusCardFitsWithEveryNumberOfTimers(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        foreach (int count in new[] { 0, 2, 3, 6 })
        {
            var model = Model();
            Call(model, "ApplyFocusLengths");
            for (int i = 0; i < count; i++) model.StartTimer(i == 1 ? "a very long name for the washing machine 2h 5m" : "tea 4 min");
            if (count > 0) { model.TimerRows[0].Timer.EndsAt = DateTimeOffset.UtcNow.AddMinutes(-1); model.TimerRows[0].Update(DateTimeOffset.UtcNow); }
            var card = new PomodoroCardView { DataContext = model };
            double height = QuickTimers.CardHeight(count);
            CardPicture.Render(card, height - 36, $"timers-{count}-{theme}");
            var content = (FrameworkElement)card.Content;
            Assert.True(content.DesiredSize.Height <= height - 64 + 0.5, $"{count} timers need {content.DesiredSize.Height}, there is {height - 64}");
            Assert.Equal(count, CardPicture.Descendants(card).OfType<Button>().Count(b => Equals(b.ToolTip, "Remove this timer")));
            foreach (var row in model.TimerRows.ToList()) model.RemoveTimer(row);
        }
    });

    [Fact]
    public void TheFxCardConvertsAnAmount() => wpf.Run(() =>
    {
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            AppResources.Load();
            ThemeService.ApplyTheme(new Window(), theme);
            var card = new FxRatesCardView();
            var now = DateTimeOffset.UtcNow;
            MarketQuote Quote(string pair, decimal value) => new(pair, "Test", value, now, now, [], "1h");
            var box = (TextBox)card.FindName("ConvertBox");
            var result = (TextBlock)card.FindName("ConvertResult");
            box.Text = "5000 yen";
            Assert.Equal("Wait for the rates to load", result.Text);
            card.RenderMarkets(new Dictionary<string, MarketQuote> { ["USD/JPY"] = Quote("USD/JPY", 156), ["USD/IDR"] = Quote("USD/IDR", 16500), ["JPY/IDR"] = Quote("JPY/IDR", 105) }, "JPY/IDR", "Ready", now);
            Assert.Equal("¥5,000 = $32.05 · Rp 525,000", result.Text);   // follows the rates as they arrive
            CardPicture.Render(card, 360 - 36, "fx-convert-" + theme);
            Assert.True(((FrameworkElement)card.FindName("Chart")).ActualHeight >= 60);
            box.Text = "";
            Assert.Equal("Approximate, at the rates above", result.Text);
        }
    });

    [Fact]
    public void TheFxCardOffersAndShowsATarget() => wpf.Run(() =>
    {
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            AppResources.Load();
            ThemeService.ApplyTheme(new Window(), theme);
            var model = Model();
            var card = new FxRatesCardView { DataContext = model };
            Call(card, "SelectPair", "JPY/IDR", false);
            CardPicture.Render(card, 360 - 36, "fx-alert-none-" + theme);
            var button = (Button)card.FindName("AlertButton");
            Assert.Equal("Set alert", button.Content);

            Call(card, "ShowAlert", true, "That is far from the rate now, 105.20");
            CardPicture.Render(card, 360 - 36, "fx-alert-edit-" + theme);
            var problem = (TextBlock)card.FindName("AlertProblem");
            Assert.True(problem.TranslatePoint(new Point(problem.ActualWidth, 0), button).X <= 0, "The message runs under the button");

            model.Settings.FxAlerts.Add(new FxAlert { Pair = "JPY/IDR", Target = 110, Above = true });
            Call(card, "ShowAlert", false, null);
            Assert.Equal("Above 110  ✕", button.Content);
            Call(card, "SelectPair", "USD/JPY", false);
            Assert.Equal("Set alert", button.Content);
        }
        Assert.Equal(Visibility.Collapsed, ((Button)new FxRatesCardView().FindName("AlertButton")).Visibility);
    });

    [Fact]
    public void AirQualityJoinsWeatherThatIsAlreadyShown() => wpf.Run(() =>
    {
        AppResources.Load();
        var weather = new WeatherInfo { Uv = 3 };
        var card = new WeatherCardView { DataContext = new { WeatherInfo = weather, WeatherCityDisplay = "Tokyo", WeatherDisplayText = "31°C", WeatherConditionText = "Clear", IsWeatherLoading = false, IsWeatherHourlyUnavailable = false, IsWeatherDailyUnavailable = false } };
        CardPicture.Render(card, WeatherCardView.DockHeight - 36, "weather-late-air");
        weather.AirQuality = 42;
        Assert.Contains(CardPicture.Descendants(card).OfType<TextBlock>(), t => t.Text == "Air 42 Good");
    });

    [Fact]
    public async Task TheForecastDoesNotWaitForTheAirService()
    {
        using var stop = new CancellationTokenSource();
        var weather = await new WeatherService(new HttpClient(new SlowAir())).GetWeatherAsync("Tokyo", stop.Token).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(9.5f, weather!.Temperature);
        var request = (Task<int?>)typeof(WeatherInfo).GetProperty("AirQualityRequest", Private)!.GetValue(weather)!;
        Assert.False(request.IsCompleted);
        await stop.CancelAsync();
        Assert.Null(await request.WaitAsync(TimeSpan.FromSeconds(20)));
    }

    // The air service never answers here.
    private sealed class SlowAir : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.ToString();
            if (url.Contains("air-quality")) await Task.Delay(Timeout.Infinite, cancellationToken);
            string json = url.Contains("nominatim")
                ? """[{"lat":"35.7","lon":"139.7","display_name":"Tokyo, Japan"}]"""
                : """{"utc_offset_seconds":32400,"current":{"time":"2026-12-22T14:00","temperature_2m":9.5,"wind_speed_10m":2.0,"weather_code":0,"is_day":1,"uv_index":2.0}}""";
            return new HttpResponseMessage { Content = new StringContent(json) };
        }
    }
}
