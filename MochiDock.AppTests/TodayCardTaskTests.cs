using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>The Today card with real tasks: later occurrences, the undo line and the second clock.</summary>
[Collection(WpfCollection.Name)]
public sealed class TodayCardTaskTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static (TodayCardView View, TasksService Service) Show(DateTime selected, params (string Title, string Rule)[] tasks)
    {
        AppResources.Load();
        var service = new TasksService();
        service.Tasks.Clear();
        foreach (var (title, rule) in tasks)
        {
            var task = new TodoTaskItem { Title = title };
            service.Tasks.Add(task);
            service.SetRepeat(task, MochiDock.Core.TaskRepeatRule.Parse(rule));
        }
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string name, object value) => typeof(MainViewModel).GetField(name, Private)!.SetValue(model, value);
        Set("_settings", new AppSettings { SecondClockCity = "Jakarta" });
        Set("_tasksService", service);
        Set("_fastingService", new FastingService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N") + ".json")));

        var view = new TodayCardView();
        ThemeService.ApplyTheme(new Window(), MochiDock.Core.ThemePolicy.Default);
        void Field(string name, object value) => typeof(TodayCardView).GetField(name, Private)!.SetValue(view, value);
        Field("_owner", model);
        Field("_selected", selected);
        Field("_month", new DateTime(selected.Year, selected.Month, 1));
        Call(view, "Render");
        return (view, service);
    }

    private static void Call(TodayCardView view, string method, params object[] args) =>
        typeof(TodayCardView).GetMethod(method, Private, args.Length == 2 ? [typeof(object), typeof(RoutedEventArgs)] : args.Select(a => a.GetType()).ToArray())!.Invoke(view, args);

    private static AgendaRow[] Rows(TodayCardView view) => ((ItemsControl)view.FindName("TaskList")).ItemsSource.Cast<AgendaRow>().ToArray();

    private static string DayName(TodayCardView view, DateTime day) => ((Panel)view.FindName("DaysPanel")).Children.OfType<Button>()
        .Select(AutomationProperties.GetName).First(n => n.StartsWith(day.ToString("D", System.Globalization.CultureInfo.CurrentCulture)));

    [Fact]
    public void LaterOccurrencesAreMarkedAndListed() => wpf.Run(() =>
    {
        var later = DateTime.Today.AddDays(4);
        var (view, _) = Show(later, ("Water", "daily/2"), ("Medicine", "daily"));
        var row = Assert.Single(Rows(view));
        Assert.Equal(("Water", "Later · every 2 days", null), (row.Title, row.Detail, row.Task));
        Assert.Contains("Has repeating task", DayName(view, later));
        Assert.DoesNotContain("task", DayName(view, later.AddDays(1)));
        Capture(view, "later");
    });

    [Fact]
    public void TheNextSevenDaysAreGroupedByDay() => wpf.Run(() =>
    {
        var (view, service) = Show(DateTime.Today);
        service.AddTaskWithNaturalLanguage("Dentist tomorrow 10:00");
        service.AddTaskWithNaturalLanguage("Water every 2 days from today");
        service.AddTaskWithNaturalLanguage("Trip in 7 days");
        Call(view, "Week_Click", view, new RoutedEventArgs());

        var rows = Rows(view);
        Assert.Equal("Water,Dentist,Water,Water,Water", string.Join(",", rows.Select(r => r.Title)));
        Assert.StartsWith("TODAY", rows[0].DayHeader);
        Assert.StartsWith("TOMORROW", rows[1].DayHeader);
        Assert.Equal(DateTime.Today.AddDays(6), rows[4].Day);
        ((TextBox)view.FindName("TaskInputBox")).Text = "Call Budi Friday 9:00";
        Assert.StartsWith("Call Budi · ", ((TextBlock)view.FindName("TaskPreviewText")).Text);
        Capture(view, "week");

        Call(view, "Week_Click", view, new RoutedEventArgs());
        Assert.Equal("Water", Assert.Single(Rows(view)).Title);
        Assert.Null(Rows(view)[0].DayHeader);
    });

    [Fact]
    public void TheEndOfASeriesCanBeSet() => wpf.Run(() =>
    {
        var (_, service) = Show(DateTime.Today, ("Water", "daily/2"));
        var task = service.Tasks[0];
        var before = task.Repeat!;
        service.SetRepeatEnd(task, DateTime.Today.AddDays(1));
        Assert.Equal(before.Scheduled, task.Repeat!.Scheduled);
        Assert.Null(task.Repeat.Next(DateTime.Now));
        service.SetRepeatEnd(task, null);
        Assert.Equal(before, task.Repeat);
    });

    [Fact]
    public void TheUndoLineComesAndGoes() => wpf.Run(() =>
    {
        var (view, _) = Show(DateTime.Today, ("Gym", "daily"));
        var banner = (FrameworkElement)view.FindName("UndoBanner");
        Assert.Equal(Visibility.Collapsed, banner.Visibility);
        Call(view, "ShowUndo", "Deleted “Gym”");
        Assert.Equal(Visibility.Visible, banner.Visibility);
        Capture(view, "undo");
        Call(view, "HideUndo");
        Assert.Equal(Visibility.Collapsed, banner.Visibility);
    });

    [Fact]
    public void TheSecondClockStandsBesideTheCalendarStatus() => wpf.Run(() =>
    {
        var (view, _) = Show(DateTime.Today);
        Capture(view, "clock");
        var clock = (TextBlock)view.FindName("SecondClockText");
        var status = (TextBlock)view.FindName("CalendarStatusText");
        Assert.StartsWith("Jakarta ", clock.Text);
        double statusRight = status.TranslatePoint(new Point(status.ActualWidth, 0), view).X;
        Assert.True(statusRight <= clock.TranslatePoint(new Point(0, 0), view).X);
    });

    // Lays the card out at its real size. With MOCHIDOCK_CAPTURE set to a folder, it is also saved there as a picture.
    private static void Capture(TodayCardView view, string name)
    {
        var frame = new Border { Child = view, Padding = new Thickness(12), Width = 620, Height = 360 };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        for (int pass = 0; pass < 2; pass++)
        {
            frame.Measure(new Size(620, 360));
            frame.Arrange(new Rect(0, 0, 620, 360));
            frame.UpdateLayout();
        }
        if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap(930, 540, 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(frame);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, $"today-{name}.png"));
        encoder.Save(file);
    }
}
