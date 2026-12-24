using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>The user's own days in the calendar, the settings page and the shared folder.</summary>
[Collection(WpfCollection.Name)]
public sealed class MyDaysViewTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static MyDay Day(string from, string to, string kind, string name, bool yearly = false) => new() { From = from, To = to, Kind = kind, Name = name, Yearly = yearly, Changed = 1 };
    private static List<MyDay> Sample() =>
    [
        Day("2026-12-29", "2027-01-03", MyDay.Off, "年末年始", yearly: true),
        Day("2027-01-16", "2027-01-16", MyDay.Leave, "有給推奨日"),
        Day("2027-01-23", "2027-01-23", MyDay.Leave, "有給推奨日") with { Taken = "2027-01-23" },
        Day("2027-01-11", "2027-01-11", MyDay.Work, "祝日出勤"),   // Coming of Age Day
        Day("2027-01-30", "2027-01-30", MyDay.Work, "Work day"),
    ];

    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void TheCalendarFollowsOwnDays(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        try
        {
            MyDays.Use(Sample(), false);
            var view = new TodayCardView();
            typeof(TodayCardView).GetField("_month", Private)!.SetValue(view, new DateTime(2027, 1, 1));
            typeof(TodayCardView).GetField("_selected", Private)!.SetValue(view, new DateTime(2027, 1, 16));
            typeof(TodayCardView).GetMethod("Render", Private, Type.EmptyTypes)!.Invoke(view, null);
            CardPicture.Render(view, 340 - 36, "mydays-calendar-" + theme);
            void Check(int day, string brush, string name)
            {
                var button = ((Panel)view.FindName("DaysPanel")).Children.OfType<Button>().Single(b => Equals(b.Tag, new DateTime(2027, 1, day)));
                Assert.Same(Application.Current.FindResource(brush), ((Grid)button.Content).Children.OfType<TextBlock>().First(t => t.Text == day.ToString()).Foreground);
                Assert.EndsWith(name, AutomationProperties.GetName(button));
                Assert.NotNull(button.ToolTip);
            }
            Check(2, "IslandNegativeBrush", "年末年始 · day off");           // a Saturday
            Check(16, "IslandOrangeBrush", "有給推奨日 · leave recommended");
            Check(23, "IslandNegativeBrush", "有給推奨日 · on leave");
            Check(11, "IslandInkBrush", "祝日出勤 · work day");
            Check(30, "IslandInkBrush", "Work day · work day");
            Assert.StartsWith("有給推奨日", new System.Windows.Documents.TextRange(((TextBlock)view.FindName("HolidayBannerText")).ContentStart, ((TextBlock)view.FindName("HolidayBannerText")).ContentEnd).Text);
        }
        finally { MyDays.Use([], false); }
    });

    private static MainViewModel Model(List<MyDay> days)
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel).GetField("_settings", Private)!.SetValue(model, new AppSettings { MyDays = days });
        return model;
    }

    [Fact]
    public void TheMenuOffersWhatFitsTheDay() => wpf.Run(() =>
    {
        AppResources.Load();
        var model = Model(Sample());
        string[] Items(string date)
        {
            var target = new Button();   // these styles come from the dock window
            target.Resources["ModernTrayMenuItemStyle"] = new Style(typeof(MenuItem));
            target.Resources["ModernTraySeparatorStyle"] = new Style(typeof(Separator));
            var menu = new ContextMenu { PlacementTarget = target };
            TodayCardView.AddMyDayItems(menu, model, MyDays.ParseDate(date)!.Value);
            return menu.Items.OfType<MenuItem>().Select(i => (i.IsChecked ? "*" : "") + i.Header).ToArray();
        }
        Assert.Equal(["Day off", "Leave recommended (有給推奨日)", "Work day", "My days…"], Items("2027-01-05"));
        Assert.Equal(["Taking leave", "Day off", "*Leave recommended (有給推奨日)", "Work day", "Remove \"有給推奨日\"", "My days…"], Items("2027-01-16"));
        Assert.Equal("*Taking leave", Items("2027-01-23")[0]);
        Assert.Contains("every year)", Items("2027-01-01").Single(i => i.StartsWith("Remove")));
    });

    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void TheSettingsListTheDaysAndReadDates(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var view = new CalendarSectionView();
        // The days are far ahead, so the list does not change with the date of the test run.
        view.DataContext = Model([Day("2090-12-29", "2091-01-03", MyDay.Off, "年末年始"), Day("2091-01-20", "2091-01-20", MyDay.Leave, "有給推奨日"), Day("2020-01-01", "2020-01-01", MyDay.Work, "Over")]);
        view.ShowMyDays();
        var list = (Panel)view.FindName("MyDaysPanel");
        Assert.Equal(2, list.Children.Count);
        Assert.Equal("1 more is over.", ((TextBlock)view.FindName("MyDaysEmptyText")).Text);
        var add = (Button)view.FindName("AddDayBtn");
        var dates = (TextBox)view.FindName("DayDatesBox");
        dates.Text = "soon";
        Assert.False(add.IsEnabled);
        dates.Text = "2091/1/16, 2091/2/20";
        Assert.True(add.IsEnabled);
        Assert.Contains("2091", ((TextBlock)view.FindName("DayDatesHint")).Text);

        var frame = new Border { Child = view, Width = 640, Padding = new Thickness(14) };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        frame.Measure(new Size(640, double.PositiveInfinity));
        frame.Arrange(new Rect(0, 0, 640, frame.DesiredSize.Height));
        frame.UpdateLayout();
        CardPicture.Save(frame, 640, frame.ActualHeight, "mydays-settings-" + theme);
        double Middle(FrameworkElement e) => e.TranslatePoint(new Point(0, e.ActualHeight / 2), frame).Y;
        Assert.Equal(Middle(add), Middle((FrameworkElement)view.FindName("DayYearlyCheck")), 0.6);
        // Without a message below them, the code buttons are in the middle of their row.
        DependencyObject row = (Button)view.FindName("CopyDaysBtn");
        while (row is not MochiDock.Views.Settings.SettingRowPanel) row = System.Windows.Media.VisualTreeHelper.GetParent(row);
        Assert.Equal(Middle((FrameworkElement)row), Middle((Button)view.FindName("CopyDaysBtn")), 1.0);

        ((Button)((Grid)list.Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(("年末年始", "2090/12/29 ~ 2091/01/03", "Save"), (((TextBox)view.FindName("DayNameBox")).Text, dates.Text, (string)add.Content));
        Assert.True(add.IsEnabled);
        dates.Text = "2091/1/16, 2091/2/20";
        Assert.False(add.IsEnabled);
    });

    [Fact]
    public void PcsShareDaysThroughAFolder()
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;
        MyDaysLink one = new("one"), two = new("two");
        List<MyDay> a = MyDays.Mark([], new DateTime(2027, 1, 16), MyDay.Leave, Now), b = MyDays.Mark([], new DateTime(2027, 2, 20), MyDay.Work, Now);
        a = one.Sync(folder, a).Days;
        var joined = two.Sync(folder, b);
        Assert.Equal((2, 1, ""), (joined.Days.Count, joined.OtherPcs, joined.Problem));
        b = joined.Days;
        a = one.Sync(folder, a).Days;
        Assert.Equal(a, b);

        // Deleted on one, not brought back by the other. Each PC wrote its own file only.
        a = one.Sync(folder, MyDays.Delete(a, a[0].Id, Now)).Days;
        b = two.Sync(folder, b).Days;
        Assert.Single(b, d => !d.Deleted);
        Assert.Equal(["MochiDock-days-one.json", "MochiDock-days-two.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());

        // Nothing new: nothing written, so the sync tool has nothing to do.
        one.Sync(folder, a);
        var written = Directory.GetFiles(folder).Select(File.GetLastWriteTimeUtc).ToList();
        one.Sync(folder, a); two.Sync(folder, b);
        Assert.Equal(written, Directory.GetFiles(folder).Select(File.GetLastWriteTimeUtc));

        // A conflict copy is read too; a half-written file is said and left alone; a missing folder loses nothing.
        File.WriteAllText(Path.Combine(folder, "MochiDock-days-two.sync-conflict-20270101.json"), MyDays.ToFile("two", MyDays.Mark([], new DateTime(2027, 3, 1), MyDay.Off, Now)));
        Assert.Equal(2, one.Sync(folder, a).Days.Count(d => !d.Deleted));
        File.WriteAllText(Path.Combine(folder, "MochiDock-days-three.json"), "{ \"Format\": \"Moch");
        Assert.NotEqual("", one.Sync(folder, a).Problem);
        Assert.Equal(a.Count, one.Sync(Path.Combine(folder, "none"), a).Days.Count);
        Assert.False(Directory.Exists(Path.Combine(folder, "none")));
    }

    [Fact]
    public void AnImportJoinsTheDaysAndARestoreBringsThemBack() => wpf.Run(() =>
    {
        string folder = Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;
        var settings = SettingsService.Load();
        var before = settings.MyDays;
        try
        {
            settings.MyDays = MyDays.Mark([], new DateTime(2027, 1, 16), MyDay.Leave, Now);
            SettingsService.CommitImport(settings);
            string old = Path.Combine(folder, "old.json");
            File.WriteAllText(old, """{"WeatherCity":"Osaka"}""");   // from before this feature
            Assert.Single(SettingsService.ReadImport(old).Settings.MyDays);

            string copy = Path.Combine(folder, "copy.json");
            File.Copy(SettingsService.SettingsFilePath, copy);
            settings.MyDays = MyDays.Delete(settings.MyDays, settings.MyDays[0].Id, Now);
            SettingsService.CommitImport(settings);
            Assert.False(Assert.Single(SettingsService.ReadCopy(copy).MyDays).Deleted);
        }
        finally { settings.MyDays = before; SettingsService.CommitImport(settings); }
    });
}
