using System.Collections;
using System.IO;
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

namespace MochiDock.AppTests;

/// <summary>The Log page of the Today card: its button, the days with a dot, and writing, changing, deleting and bringing back a line.</summary>
[Collection(WpfCollection.Name)]
public sealed class DayLogPageTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const double Height = 324 + TodayCardView.PageSwitchHeight;
    private static T Part<T>(FrameworkElement view, string name) => (T)view.FindName(name);
    private static void Call(object target, string method, params object?[] args) => target.GetType().GetMethod(method, Private, args.Select(a => a!.GetType()).ToArray())!.Invoke(target, args);
    private static void Click(object view, string method) => Call(view, method, view, new RoutedEventArgs());

    private static (TodayCardView View, MainViewModel Model, DayLogPage Page) Open(AppSettings settings)
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(model, value);
        Set("_settings", settings);
        Set("_tasksService", new TasksService(Path.Combine(folder, "tasks.json")));
        Set("_fastingService", new FastingService(Path.Combine(folder, "fasting.json")));
        Set("_dayLog", new DayLogService(Path.Combine(folder, "day-log.json")));
        var view = new TodayCardView();
        typeof(TodayCardView).GetField("_owner", Private)!.SetValue(view, model);
        return (view, model, Part<DayLogPage>(view, "LogPanel"));
    }

    private static List<DayLogRow> Rows(DayLogPage page) => ((IEnumerable)Part<ItemsControl>(page, "Lines").ItemsSource).Cast<DayLogRow>().ToList();

    private static void Draw(TodayCardView view, string name)
    {
        Call(view, "Render");
        CardPicture.Render(view, Height, name);
    }

    private static void Fill(MainViewModel model)
    {
        var day = DateTime.Today;
        void Line(DateTime on, double hour, string text) => DayLog.Put(model.DayLog.Data, on, new DayLogEntry(Guid.NewGuid().ToString("N"), on.AddHours(hour), text));
        Line(day, 9.2, "Fixed the label printer on line 2, the driver had to be installed again");
        Line(day, 11.67, "Call with the supplier. New price list comes on Monday");
        Line(day, 14, "Sent the December report");
        Line(day.AddDays(-1), 10, "Yesterday");
        foreach (string title in new[] { "Water the plants", "Renew the domain" })
        {
            model.Tasks.Add(new TodoTaskItem { Title = title, IsCompleted = true, CompletedAt = day.AddHours(15) });
        }
    }

    [Fact]
    public void ThePageIsDrawnInEveryTheme() => wpf.Run(() =>
    {
        AppResources.Load();
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha, ThemePolicy.Hojicha, ThemePolicy.KuroNight, ThemePolicy.Penguin })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var (view, model, page) = Open(new AppSettings { EnableDayLog = true, EnableWorldClock = true });
            Fill(model);
            Call(view, "UpdateWorldClock");
            Click(view, "LogPage_Click");
            Draw(view, $"day-log-{theme}");
            Assert.Equal((Visibility.Visible, Visibility.Collapsed, Visibility.Visible), (page.Visibility, Part<Border>(view, "AgendaPanel").Visibility, Part<Grid>(view, "CalendarPanel").Visibility));
            Assert.Equal([true, true, true, false, false], Rows(page).Select(r => r.IsWritten));
            Assert.Equal([null, null, null, "DONE TODAY", null], Rows(page).Select(r => r.Header));
            Assert.True(Part<Grid>(view, "CalendarPanel").ActualWidth <= 592.5);
            // One dot for each day of the log, and none for what is only planned.
            var spoken = Part<Panel>(view, "DaysPanel").Children.OfType<Button>().Where(b => AutomationProperties.GetName(b).EndsWith(", in the log", StringComparison.Ordinal)).Select(b => (DateTime)b.Tag);
            Assert.Contains(DateTime.Today, spoken);
            Assert.All(spoken, d => Assert.Contains(d, new[] { DateTime.Today, DateTime.Today.AddDays(-1) }));
        }
    });

    [Fact]
    public void ALineIsWrittenChangedDeletedAndBroughtBack() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var (view, model, page) = Open(new AppSettings { EnableDayLog = true });
        Call(view, "UpdateWorldClock");
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (Part<Button>(view, "LogPageBtn").Visibility, Part<Button>(view, "WorldClockPageBtn").Visibility));
        Click(view, "LogPage_Click");
        Draw(view, "day-log-empty");
        var input = Part<TextBox>(page, "Input");
        var add = Part<Button>(page, "AddButton");
        var banner = Part<Grid>(page, "Banner");
        Assert.Equal((Visibility.Visible, false, "What did you do?"), (Part<TextBlock>(page, "EmptyText").Visibility, add.IsEnabled, TextBoxHint.GetText(input)));

        input.Text = "Fixed the printr";
        Assert.True(add.IsEnabled);
        Click(page, "Add_Click");
        var line = Assert.Single(Rows(page)).Entry!;
        Assert.Equal(("", DateTime.Today), (input.Text, line.At.Date));

        Call(page, "BeginEdit", line);
        Draw(view, "day-log-edit");
        Assert.Equal(("Fixed the printr", "Save", true, Visibility.Visible), (input.Text, add.Content, model.IsEditingInDock, banner.Visibility));
        input.Text = "Fixed the printer";
        Click(page, "Add_Click");
        Assert.Equal(("Fixed the printer", line.Id, false, Visibility.Collapsed), (Assert.Single(Rows(page)).Text, Rows(page)[0].Entry!.Id, model.IsEditingInDock, banner.Visibility));

        Call(page, "Delete", Rows(page)[0].Entry!);
        Draw(view, "day-log-undo");
        Assert.Empty(Rows(page));
        Click(page, "Banner_Click");
        Assert.Equal(line with { Text = "Fixed the printer" }, Assert.Single(Rows(page)).Entry);

        // Another day while a line is edited: the edit ends and the line stays as it was. A day to come has nothing to write yet.
        Call(page, "BeginEdit", Rows(page)[0].Entry!);
        input.Text = "Half";
        page.Show(model, DateTime.Today.AddDays(1));
        Assert.Equal(("", false, false), (input.Text, input.IsEnabled, model.IsEditingInDock));
        page.Show(model, DateTime.Today);
        Assert.Equal(("Fixed the printer", true), (Assert.Single(Rows(page)).Text, input.IsEnabled));

        // Turned off while it shows: the calendar with the tasks is back, without the buttons.
        ((AppSettings)typeof(MainViewModel).GetField("_settings", Private)!.GetValue(model)!).EnableDayLog = false;
        Call(view, "UpdateWorldClock");
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible), (Part<StackPanel>(view, "PageSwitch").Visibility, page.Visibility, Part<Border>(view, "AgendaPanel").Visibility));
        Assert.False(model.TodayHasPages);
    });

    [Fact]
    public void ALongLineWrapsInTheBoxAndTheListKeepsItsPlace() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var (view, model, page) = Open(new AppSettings { EnableDayLog = true });
        for (int i = 0; i < 30; i++) DayLog.Put(model.DayLog.Data, DateTime.Today, new DayLogEntry("n" + i, DateTime.Today.AddMinutes(i), "Line " + i));
        Call(view, "UpdateWorldClock");
        Click(view, "LogPage_Click");
        Draw(view, "day-log-long");
        var input = Part<TextBox>(page, "Input");
        double low = input.ActualHeight;
        input.Text = string.Join(" ", Enumerable.Repeat("a long sentence about the day", 12));
        var scroller = Part<ScrollViewer>(page, "Scroller");
        scroller.ScrollToVerticalOffset(200);
        var source = Part<ItemsControl>(page, "Lines").ItemsSource;
        Draw(view, "day-log-long");
        Assert.InRange(input.ActualHeight, low + 10, 76.5);
        Assert.Equal(200, scroller.VerticalOffset);
        Assert.DoesNotContain(CardPicture.Descendants(input).OfType<System.Windows.Controls.Primitives.ScrollBar>(), b => b.Visibility == Visibility.Visible);   // it would not follow the theme
        Assert.Same(source, Part<ItemsControl>(page, "Lines").ItemsSource);
        Assert.True(scroller.ActualHeight > 100);
    });
}
