using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>"Focus on this": what a session adds to its task, and the Focus and Weather cards at their real size.</summary>
[Collection(WpfCollection.Name)]
public sealed class FocusTaskTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Set(MainViewModel model, string field, object value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(model, value);
    private static void Call(MainViewModel model, string method, params object[] args) => typeof(MainViewModel).GetMethod(method, Private)!.Invoke(model, args);

    private DateTimeOffset _now = DateTimeOffset.UnixEpoch;

    private (MainViewModel Model, TasksService Tasks, PomodoroService Timer) Create()
    {
        AppResources.Load();
        var tasks = new TasksService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "tasks.json"));
        var timer = new PomodoroService(() => _now);
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        Set(model, "_settings", new AppSettings { FocusMinutes = 90, FocusBreakMinutes = 10, AutoStartFocusBreak = true });
        Set(model, "_tasksService", tasks);
        Set(model, "_pomodoroService", timer);
        Call(model, "ApplyFocusLengths");
        return (model, tasks, timer);
    }

    [Fact]
    public void TimeCountsForTheTaskWhenTheSessionEndsOrIsCutShort() => wpf.Run(() =>
    {
        var (model, tasks, timer) = Create();
        var task = tasks.AddTaskWithNaturalLanguage("Write the report");
        Assert.Equal("90:00", model.PomodoroTimeDisplay);
        Assert.Equal("Focus", model.FocusHeading);
        Set(model, "_focusTaskId", task.Id);
        Assert.Equal("Write the report", model.FocusHeading);

        model.StartPomodoro(model.FocusMinutes);
        _now = _now.AddMinutes(12.5);
        model.StartPomodoroBreak(5);          // cut short after 12 whole minutes
        Assert.Equal(12, task.FocusMinutes);
        _now = _now.AddMinutes(3);
        model.StartPomodoro(25);              // a break does not count
        Assert.Equal(12, task.FocusMinutes);
        _now = _now.AddMinutes(4);
        model.ResetPomodoro();
        Assert.Equal(16, task.FocusMinutes);
        Assert.False(model.HasFocusTask);

        // A finished session counts in full, and the break starts by itself when that is on.
        Set(model, "_focusTaskId", task.Id);
        Call(model, "FinishFocus", TimeSpan.FromMinutes(25));
        Assert.Equal(41, task.FocusMinutes);
        Assert.Equal((PomodoroState.Break, 10d), (timer.State, timer.TotalDuration.TotalMinutes));
        timer.Reset();
        Assert.DoesNotContain("FocusMinutes", System.Text.Json.JsonSerializer.Serialize(new TodoTaskItem()));
    });

    [Fact]
    public void TheCardsFitWithATaskAndLongValues() => wpf.Run(() =>
    {
        var (model, tasks, timer) = Create();
        var task = tasks.AddTaskWithNaturalLanguage("Write the quarterly report for the whole team and send it");
        tasks.AddFocusTime(task, 95);
        Set(model, "_focusTaskId", task.Id);
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var card = new PomodoroCardView { DataContext = model };
            Render(card, 170, "focus-" + theme);
            var done = Descendants(card).OfType<Button>().Single(b => Equals(b.Content, "✓ Task done"));
            Assert.Equal(Visibility.Visible, done.Visibility);
            Assert.All(Descendants(card).OfType<Button>().Where(b => b.IsVisible || b.ActualWidth > 0), b =>
                Assert.True(b.TranslatePoint(new Point(b.ActualWidth, 0), card).X <= card.ActualWidth + 0.5, $"{b.Content} is cut off"));

            var weather = new WeatherCardView { DataContext = new { WeatherInfo = new WeatherInfo { Uv = 8, UvMaxToday = 9, AirQuality = 142 },
                WeatherCityDisplay = "Tokyo", WeatherDisplayText = "31°C · 3.0 m/s", WeatherConditionText = "Thunderstorm w/ Hail", IsWeatherLoading = false, IsWeatherHourlyUnavailable = false, IsWeatherDailyUnavailable = false } };
            Render(weather, WeatherCardView.DockHeight - 36, "weather-" + theme);
            var air = Descendants(weather).OfType<TextBlock>().Single(t => t.Text == "Air 142 Unhealthy if sensitive");
            Assert.Equal(weather.FindResource("IslandOrangeBrush").ToString(), air.Foreground.ToString());
            Assert.Equal(weather.FindResource("IslandRedBrush").ToString(), Descendants(weather).OfType<TextBlock>().Single(t => t.Text == "UV 8 Very high").Foreground.ToString());
            Assert.True(air.TranslatePoint(new Point(air.ActualWidth, 0), weather).X < 490, "The air text runs under the buttons");
        }
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var next in Descendants(child)) yield return next;
        }
    }

    private static void Render(UserControl card, double height, string name)
    {
        var frame = new Border { Child = card, Padding = new Thickness(14), Width = 620, Height = height };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        frame.Measure(new Size(620, height));
        frame.Arrange(new Rect(0, 0, 620, height));
        card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        frame.UpdateLayout();
        if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap(930, (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(frame);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
