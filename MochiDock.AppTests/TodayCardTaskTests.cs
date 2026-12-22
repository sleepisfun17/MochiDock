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
    public void SearchFindsTasksAndNotesOnAnyDay() => wpf.Run(() =>
    {
        var (view, service) = Show(DateTime.Today);
        service.AddTaskWithNaturalLanguage("Dentist in 20 days");
        service.AddTaskWithNaturalLanguage("Buy paint");
        service.SetNote(service.Tasks[0], "for the dentist's café, see https://example.com/colors_2 and www.example.org");
        service.Tasks.Add(new TodoTaskItem { Title = "Old dentist visit", DueTime = DateTime.Today.AddDays(-40), AllDay = true, IsCompleted = true });
        Call(view, "Search_Click", view, new RoutedEventArgs());
        var box = (TextBox)view.FindName("SearchBox");
        Assert.Empty(Rows(view));
        box.Text = "DENTIST";
        Assert.Equal("Buy paint,Dentist,Old dentist visit", string.Join(",", Rows(view).Select(r => r.Title)));
        Assert.StartsWith("EARLIER", Rows(view)[2].DayHeader);
        Assert.Equal("https://example.com/colors_2", Rows(view)[0].LinkUrl);
        Capture(view, "search");
        box.Text = "cafe dentist";
        Assert.Equal("Buy paint", Assert.Single(Rows(view)).Title);
        box.Text = "old";
        Call(view, "GoToDay", Rows(view)[0].Day);
        Assert.Equal("Old dentist visit", Assert.Single(Rows(view)).Title);
        Assert.Equal(Visibility.Collapsed, box.Visibility);
    });

    [Fact]
    public void AFinishedTaskWithoutADateStaysOnTheDayItWasDone() => wpf.Run(() =>
    {
        var (view, service) = Show(DateTime.Today);
        service.Tasks.Add(new TodoTaskItem { Title = "Buy paint" });
        service.Tasks.Add(new TodoTaskItem { Title = "Call Ana" });
        service.Tasks.Add(new TodoTaskItem { Title = "Paint the wall", IsCompleted = true, CompletedAt = DateTime.Today.AddDays(-3) });
        service.ToggleTaskCompleted(service.Tasks[0]);
        Call(view, "Render");
        Assert.Equal("Call Ana,Buy paint", string.Join(",", Rows(view).Select(r => r.Title)));
        Assert.True(Rows(view)[1].IsDone);
        Capture(view, "finished");
        Call(view, "Search_Click", view, new RoutedEventArgs());
        ((TextBox)view.FindName("SearchBox")).Text = "paint";
        Assert.Equal("Buy paint,Paint the wall", string.Join(",", Rows(view).Select(r => r.Title)));
        Call(view, "GoToDay", Rows(view)[1].Day);
        Assert.Equal("Paint the wall", Assert.Single(Rows(view)).Title);
        service.ToggleTaskCompleted(service.Tasks[0]);
        Call(view, "GoToDay", DateTime.Today);
        Assert.Equal(2, Rows(view).Length);
    });

    [Fact]
    public void StepsAreTypedTickedAndStartAgainWithTheNextOccurrence() => wpf.Run(() =>
    {
        var (view, service) = Show(DateTime.Today);
        var task = service.AddTaskWithNaturalLanguage("Pack: passport, a very long step about the adapter for the hotel in the other country that needs two lines, charger every day");
        Assert.Equal(("Pack", 3), (task.Title, task.Steps!.Count));
        Call(view, "Render");
        Assert.Equal(("0/3", Visibility.Visible, 0), (Rows(view)[0].StepsText, Rows(view)[0].StepsVisibility, Rows(view)[0].StepRows.Count));

        ((HashSet<string>)typeof(TodayCardView).GetField("_openSteps", Private)!.GetValue(view)!).Add(task.Id);
        service.ToggleStep(task, 0);
        service.ToggleStep(task, 9);   // no such step
        Call(view, "Render");
        Assert.Equal(("1/3", 3), (Rows(view)[0].StepsText, Rows(view)[0].StepRows.Count));
        Capture(view, "steps");

        // Edited as lines: the ticked one stays ticked where it moved to, and an empty line is nothing.
        Call(view, "OpenSteps", task);
        ((TextBox)view.FindName("NoteBox")).Text = "charger\r\n\r\n passport \nsocks";
        Capture(view, "steps-edit");
        Call(view, "CloseNote", true);
        Assert.Equal([new("charger"), new("passport", true), new("socks")], task.Steps);
        Assert.Null(task.Note);

        service.ToggleTaskCompleted(task);
        Assert.Equal([new("charger"), new("passport"), new("socks")], service.Tasks[0].Steps!);
        service.ToggleTaskCompleted(task);
        Assert.Same(task, Assert.Single(service.Tasks));

        // Saved with the task, and a task without any is saved as before.
        string json = System.Text.Json.JsonSerializer.Serialize(task);
        Assert.Equal(task.Steps, System.Text.Json.JsonSerializer.Deserialize<TodoTaskItem>(json)!.Steps);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<TodoTaskItem>("{\"Title\":\"x\",\"Steps\":[null,{\"Text\":null}]}")!.Steps);
        Assert.DoesNotContain("Steps", System.Text.Json.JsonSerializer.Serialize(new TodoTaskItem { Title = "x" }));
        service.SetSteps(task, "");
        Assert.Null(task.Steps);
    });

    [Fact]
    public void ANoteIsSavedAndGoesToTheNextOccurrence() => wpf.Run(() =>
    {
        var (view, service) = Show(DateTime.Today, ("Gym", "daily"));
        var task = service.Tasks[0];
        Call(view, "OpenNote", task);
        ((TextBox)view.FindName("NoteBox")).Text = "  Locker 12\nBring shoes ";
        Capture(view, "note");
        Call(view, "CloseNote", true);
        Assert.Equal("Locker 12\nBring shoes", task.Note);
        Assert.Equal(Visibility.Visible, Rows(view)[0].NoteVisibility);
        service.ToggleTaskCompleted(task);
        Assert.Equal(task.Note, service.Tasks[0].Note);
        service.ToggleTaskCompleted(task);
        Assert.Same(task, Assert.Single(service.Tasks));
        Call(view, "OpenNote", task);
        ((TextBox)view.FindName("NoteBox")).Text = "gone";
        Call(view, "CloseNote", false);
        Assert.Equal("Locker 12\nBring shoes", task.Note);
        service.SetNote(task, " ");
        Assert.Null(task.Note);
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
        var frame = view.Parent as Border ?? new Border { Child = view, Padding = new Thickness(12), Width = 620, Height = 360 };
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
