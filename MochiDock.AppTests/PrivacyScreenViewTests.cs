using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock.AppTests;

/// <summary>The privacy screen's overlay on displays of several shapes, and its PIN box after too many wrong tries.</summary>
[Collection(WpfCollection.Name)]
public sealed class PrivacyScreenViewTests(WpfFixture wpf)
{
    private static PrivacyScreenSnapshot Snapshot(PrivacyScreenNotificationDetail detail, bool full = true)
    {
        var now = new DateTime(2026, 12, 23, 13, 0, 0);
        string[] sources = ["WhatsApp", "Email", "Email", "Discord", "Email", "WhatsApp", "Apps", "Email"];
        var notifications = PrivacyScreenPolicy.BuildNotifications(
            sources.Select((s, i) => new PrivacyNotificationInput(s, s, "Sender " + i, "A made-up message that is long enough to need a second line on its card.", now.AddMinutes(-i), i % 2 == 0 ? "#25D366" : "#4DA3FF")),
            detail, 6);
        var weather = new WeatherInfo { Temperature = 28, IconKind = "PartlyCloudy" };
        if (!full) return new(weather, "28°C · Partly cloudy", "", "", "", PrivacyScreenPolicy.BuildNotifications([], detail), detail);
        return new(weather, "28°C · Partly cloudy", "Asr 2h 5m", "Standup · in 8 min", "A Long Walk Home — The Paper Boats", notifications, detail)
        {
            WeatherDetails = "Feels 30° · Humidity 62% · UV 6 High · 1012 hPa → · Sun 06:57–16:50",
            SongTitle = "A Long Walk Home",
            SongArtist = "The Paper Boats",
            AlbumArt = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null, new byte[] { 90, 60, 200, 0, 200, 120, 60, 0, 60, 160, 220, 0, 120, 60, 90, 0 }, 8),
            Song = () => (0.4, "And the lights along the river lead me on, lead me on"),
            Hours = Enumerable.Range(0, 5).Select(i => new HourlyForecast { Time = now.AddHours(i), Temp = 28 - i, IconKind = i < 3 ? "PartlyCloudy" : "Rain" }).ToList(),
            Meetings = [new("12:40", "Busy now", false), new("13:08", "Standup · in 8 min", true), new("16:00", "Busy", false)],
            MoreMeetings = 2,
            Prayers = [new("Fajr", "04:10", "", true, false), new("Dhuhr", "11:50", "", true, false), new("Asr", "15:05", "2h 5m", false, true), new("Maghrib", "18:10", "", false, false), new("Isha", "19:20", "", false, false)],
        };
    }

    private static PrivacyScreenView Render(double width, double height, PrivacyScreenSnapshot snapshot, string name, PrivacyScreenSize size = PrivacyScreenSize.Medium)
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), "Default");
        var view = new PrivacyScreenView();
        view.Start("Default", "Auto", size, "Click or press Esc to wake", () => snapshot);
        view.Stop();
        var frame = new Border { Background = Brushes.Black, Child = view, Width = width, Height = height };
        for (int i = 0; i < 2; i++)
        {
            frame.Measure(new Size(width, height));
            frame.Arrange(new Rect(0, 0, width, height));
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            frame.UpdateLayout();
        }
        view.Stop();
        CardPicture.Save(frame, width, height, name);
        return view;
    }

    private static T Part<T>(PrivacyScreenView view, string name) where T : FrameworkElement => (T)view.FindName(name);

    private static Rect Place(PrivacyScreenView view, string name)
    {
        var part = Part<FrameworkElement>(view, name);
        return part.TransformToAncestor(view).TransformBounds(new Rect(part.RenderSize));
    }

    [Theory]
    [InlineData(1920, 1080, "Medium", "FullPreview")]
    [InlineData(2560, 1440, "Small", "CountsOnly")]
    [InlineData(3840, 2160, "Small", "SenderAndTitle")]
    [InlineData(3440, 1440, "Medium", "CountsOnly")]
    [InlineData(1920, 1200, "Large", "FullPreview")]
    [InlineData(1366, 768, "Large", "FullPreview")]
    public void AWideDisplayUsesBothSides(double width, double height, string size, string detail) => wpf.Run(() =>
    {
        var view = Render(width, height, Snapshot(Enum.Parse<PrivacyScreenNotificationDetail>(detail)), $"privacy-{width}x{height}", Enum.Parse<PrivacyScreenSize>(size));
        Rect music = Place(view, "MusicArea"), clock = Place(view, "CenterArea"), day = Place(view, "DayArea"), bottom = Place(view, "BottomArea");
        Assert.True(music.Right < clock.Left && clock.Right < day.Left, $"{music} {clock} {day}");
        Assert.True(Math.Max(Math.Max(music.Bottom, day.Bottom), clock.Bottom) <= bottom.Top + 1, $"{music} {clock} {day} {bottom}");
        foreach (var area in new[] { music, clock, day, bottom })
            Assert.True(area.Left > 20 && area.Top > 20 && area.Right < width - 20 && area.Bottom < height - 20, area.ToString());
        Assert.Equal(Visibility.Collapsed, Part<FrameworkElement>(view, "MediaPill").Visibility);
        Assert.Equal(Visibility.Collapsed, Part<FrameworkElement>(view, "MeetingSummaryItem").Visibility);
    });

    [Theory]
    [InlineData(1080, 1920)]
    [InlineData(1280, 1024)]
    [InlineData(1024, 1280)]
    public void OtherShapesKeepOneColumn(double width, double height) => wpf.Run(() =>
    {
        var view = Render(width, height, Snapshot(PrivacyScreenNotificationDetail.FullPreview), $"privacy-{width}x{height}");
        foreach (string side in new[] { "MusicArea", "DayArea", "HoursList" })
            Assert.Equal(Visibility.Collapsed, Part<FrameworkElement>(view, side).Visibility);
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(view, "MediaPill").Visibility);
        Assert.Equal(4, Part<ItemsControl>(view, "NotificationCardsList").Items.Count);
        Assert.Equal("+4 more", Part<TextBlock>(view, "OverflowCountText").Text);
        Rect clock = Place(view, "CenterArea"), bottom = Place(view, "BottomArea");
        Assert.True(clock.Top > 20 && bottom.Bottom < height - 20 && bottom.Right < width, $"{clock} {bottom}");
    });

    [Fact]
    public void WithoutMusicAndMeetingsTheClockIsInTheMiddle() => wpf.Run(() =>
    {
        var view = Render(1920, 1080, Snapshot(PrivacyScreenNotificationDetail.CountsOnly, full: false), "privacy-quiet");
        var clock = Place(view, "CenterArea");
        Assert.Equal(960, clock.Left + clock.Width / 2, 0);
    });

    [Fact]
    public void TheSizeSettingChangesEveryPart() => wpf.Run(() =>
    {
        var snapshot = Snapshot(PrivacyScreenNotificationDetail.SenderAndTitle);
        var small = Render(1920, 1080, snapshot, "privacy-small", PrivacyScreenSize.Small);
        var large = Render(1920, 1080, snapshot, "privacy-large", PrivacyScreenSize.Large);
        foreach (string part in new[] { "SleepingMascot", "ClockText", "AlbumArtFrame", "HoursList", "MeetingsList", "PrayersList", "NotificationCardsList", "HintText" })
            Assert.InRange(Place(small, part).Height / Place(large, part).Height, 0.55, 0.69);
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint which);

    /// <summary>Made-up displays far outside the real ones, so nothing is seen while the test runs.</summary>
    [Fact]
    public void WhileLockedEveryDisplayStaysCovered() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), "Default");
        static MonitorOption Display(int left, int width, int height, bool primary = false) =>
            new() { IsPrimary = primary, Screen = new MonitorScreen { Bounds = new(left, -20000, width, height), Primary = primary } };
        List<MonitorOption> all = [Display(-20000, 1600, 900, true), Display(-18400, 1200, 700)], now = all;
        using var controller = new PrivacyScreenController(() => now);
        Assert.True(controller.Start((bounds, primary) => new PrivacyScreenWindow(bounds, primary, true, true, "Default", "Auto", () => { }, _ => false, () => { }) { ShowActivated = false }, hasPin: true, takeFocus: false));
        static IntPtr Handle(Window window) => new System.Windows.Interop.WindowInteropHelper(window).Handle;
        void Covered(params MonitorOption[] displays)
        {
            Assert.Equal(displays.Select(d => d.Screen.Bounds), controller.Windows.Select(w => w.Bounds));
            Assert.All(controller.Windows, w => Assert.True(w.IsCovering));
        }
        Covered([.. all]);
        var main = controller.Windows[0];

        // Windows shrinks or moves it: refused at once.
        SetWindowPos(Handle(main), IntPtr.Zero, 100, 100, 640, 480, 0x0014);
        Covered([.. all]);
        main.Width = 300; main.Left = -19000;
        main.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        Covered([.. all]);

        // Hidden or minimized: found by the next check.
        foreach (int command in new[] { 0, 6 })
        {
            ShowWindow(Handle(main), command);
            Assert.False(main.IsCovering);
            controller.Check();
            Covered([.. all]);
        }

        // A topmost window that comes above it ends up below it.
        var other = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = -19900, Top = -19900, Width = 200, Height = 200 };
        other.Show();
        SetWindowPos(Handle(other), new IntPtr(-1), 0, 0, 0, 0, 0x0013);
        controller.Check();
        bool below = false;
        for (var next = Handle(main); next != IntPtr.Zero && !below; next = GetWindow(next, 2)) below = next == Handle(other);
        Assert.True(below);
        other.Close();

        // Asleep: a small stand-in display, then none, then the real ones one after another.
        now = [Display(-20000, 640, 480, true)];
        controller.Check();
        Covered([.. now]);
        now = [];
        controller.Check();
        Assert.True(controller.IsActive);
        now = [all[0]];
        controller.Check();
        Covered(all[0]);
        now = all;
        controller.Check();
        Covered([.. all]);

        // The PIN box opens on the covered display.
        ShowWindow(Handle(main), 0);
        controller.AskPin();
        Assert.True(main.IsCovering);
        Assert.Equal(Visibility.Visible, ((Border)main.FindName("PinPanel")).Visibility);
        controller.Dismiss();
        Assert.Empty(controller.Windows);
    });

    /// <summary>While monitors sleep the desktop can be a small stand-in, and Windows keeps windows from growing larger than the desktop.</summary>
    [Fact]
    public void ADisplayLargerThanTheDesktopIsCoveredToo() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), "Default");
        var bounds = new MonitorRect(-30000, -20000, (int)SystemParameters.VirtualScreenWidth * 2 + 500, (int)SystemParameters.VirtualScreenHeight * 2 + 500);
        var window = new PrivacyScreenWindow(bounds, true, true, false, "Default", "Auto", () => { }, _ => false, () => { }) { ShowActivated = false };
        try
        {
            window.Show();
            Assert.True(window.IsCovering);
            window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            window.Cover(bounds);
            Assert.True(window.IsCovering);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void AfterFiveWrongPinsTheBoxWaits() => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), "Default");
        int asked = 0;
        var window = new PrivacyScreenWindow(new MonitorRect(0, 0, 800, 600), false, true, true, "Default", "Auto", () => { }, _ => { asked++; return false; }, () => { });
        var unlock = (Button)window.FindName("UnlockButton");
        var box = (PasswordBox)window.FindName("PinBox");
        var error = (TextBlock)window.FindName("PinErrorText");
        for (int i = 0; i < 5; i++)
        {
            Assert.True(box.IsEnabled);
            box.Password = "0000";
            unlock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Assert.StartsWith("Too many tries", error.Text);
        Assert.False(box.IsEnabled || unlock.IsEnabled);
        unlock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(5, asked);
        Assert.Contains("Win+L", ((TextBlock)window.FindName("ForgotPinText")).Text);
        var panel = (Border)window.FindName("PinPanel");
        panel.Visibility = Visibility.Visible;
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(800, 600));
        content.Arrange(new Rect(0, 0, 800, 600));
        content.UpdateLayout();
        CardPicture.Save(content, 800, 600, "privacy-pin");
        window.Close();
    });

    [Theory, InlineData(ThemePolicy.Default), InlineData(ThemePolicy.Matcha)]
    public void ANewPinIsTypedTwice(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var settings = new AppSettings();
        var model = (MochiDock.ViewModels.MainViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MochiDock.ViewModels.MainViewModel));
        typeof(MochiDock.ViewModels.MainViewModel).GetField("_settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(model, settings);
        var view = new MochiDock.Views.Settings.Sections.PrivacySectionView { DataContext = model };
        var box = (PasswordBox)view.FindName("PrivacyPinBox");
        var set = (Button)view.FindName("SetPinButton");
        var clear = (Button)view.FindName("ClearPinButton");
        var row = (MochiDock.Views.Settings.SettingRow)view.FindName("PrivacyPinRow");
        void Press(Button button, string pin) { box.Password = pin; button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }

        Press(set, "2468");
        Assert.Equal(("Confirm", "Cancel", "", ""), ((string)set.Content, (string)clear.Content, box.Password, row.Validation));
        Assert.True(clear.IsEnabled);
        var frame = new Border { Child = view, Width = 640, Padding = new Thickness(14) };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        frame.Measure(new Size(640, double.PositiveInfinity));
        frame.Arrange(new Rect(0, 0, 640, frame.DesiredSize.Height));
        frame.UpdateLayout();
        CardPicture.Save(frame, 640, frame.ActualHeight, "privacy-settings-" + theme);

        Press(set, "24668");
        Assert.Contains("different", row.Validation);
        Assert.Equal(("Set PIN", ""), ((string)set.Content, settings.PrivacyScreenPinHash));
        Press(set, "2468");
        Press(clear, "");
        Assert.Equal(("Set PIN", "Clear", false), ((string)set.Content, (string)clear.Content, clear.IsEnabled));
    });
}
