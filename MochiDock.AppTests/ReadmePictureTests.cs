using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>
/// The still pictures of the README, drawn from made-up data. With MOCHIDOCK_CAPTURE set to a folder they are saved there as
/// readme-*.png; docs/images/README.md says where they go. Without it, this only checks that the views draw.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ReadmePictureTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Theme()
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
    }

    private static MainViewModel Model(AppSettings settings)
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        Set(model, "_settings", settings);
        return model;
    }

    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private)!.SetValue(target, value);

    /// <summary>Saves the element on the soft gradient the recorded demos have.</summary>
    private static void Save(FrameworkElement content, double width, string name)
    {
        var frame = new Border
        {
            Child = content,
            Width = width,
            Padding = new Thickness(20),
            Background = new LinearGradientBrush(Color.FromRgb(0xA0, 0xA8, 0xCC), Color.FromRgb(0xBC, 0xB0, 0xD4), 20)
        };
        for (int pass = 0; pass < 2; pass++)   // rows are made in the first one
        {
            frame.InvalidateMeasure();
            frame.Measure(new Size(width, double.PositiveInfinity));
            frame.Arrange(new Rect(0, 0, width, frame.DesiredSize.Height));
            frame.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            frame.UpdateLayout();
        }
        Assert.InRange(frame.ActualHeight, 100, 800);
        CardPicture.Save(frame, width, frame.ActualHeight, "readme-" + name);
    }

    private static void SaveCard(UserControl card, double height, string name)
    {
        var island = new Border { Child = card, Padding = new Thickness(14), Height = height, CornerRadius = new CornerRadius(20) };
        island.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        Save(island, 660, name);
    }

    private static FrameworkElement Detach(QuickBoxWindow box)
    {
        var content = (FrameworkElement)box.Content;
        box.Content = null;
        return content;
    }

    [Fact]
    public void CommandBox() => wpf.Run(() =>
    {
        Theme();
        var context = new CommandContext(new DateTime(2026, 12, 22, 9, 0, 0), true, true, true, new Dictionary<string, decimal> { ["USD/IDR"] = 16000m, ["USD/JPY"] = 160m });
        var stack = new StackPanel();
        foreach (string text in new[] { "Dentist tomorrow 10:00", "tea 4 min", "5000 yen" })
        {
            var box = new QuickBoxWindow("", "", ThemePolicy.Default, hideFromCapture: false);
            ((TextBox)box.FindName("Input")).Text = text;
            var reading = CommandInput.Read(text, context);
            Assert.NotEmpty(reading.Options);
            box.Show(reading.Options.Select(o => new QuickBoxRow(o.Text, o.Action, o)), reading.Hint);
            stack.Children.Add(Detach(box));
        }
        Save(stack, 628, "command-box");
    });

    [Fact]
    public void PasteBox() => wpf.Run(() =>
    {
        Theme();
        ClipboardHistoryItem[] history =
        [
            new() { Text = "https://example.com/tickets/4812" },
            new() { Text = "Meet at the north exit, 18:30" },
            new() { Text = "#3A7BD5" },
            new() { Text = "dotnet build -c Release" },
            new() { Text = "221B Baker Street, London", IsPinned = true, Name = "address" },
            new() { Text = "hello@example.com", IsPinned = true, Name = "work mail" }
        ];
        var box = new QuickBoxWindow("Paste from the clipboard history", null, ThemePolicy.Default, hideFromCapture: false);
        box.Show(MainWindow.QuickBoxRows(history), "1–9, or ↑ ↓ and Enter, to paste · Esc to close");
        Assert.Equal(history.Length, box.Rows.Count);
        Save(Detach(box), 628, "paste-box");
    });

    [Fact]
    public void TodayTasks() => wpf.Run(() =>
    {
        Theme();
        var service = new TasksService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "tasks.json"));
        service.AddTaskWithNaturalLanguage("Water the plants every 2 days from today");
        service.AddTaskWithNaturalLanguage("Dentist tomorrow 10:00");
        service.AddTaskWithNaturalLanguage("Pack: passport, charger, camera tomorrow");
        var model = Model(new AppSettings { SecondClockCity = "London" });
        Set(model, "_tasksService", service);
        Set(model, "_fastingService", new FastingService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N") + ".json")));
        var card = new TodayCardView();
        Set(card, "_owner", model);
        Set(card, "_selected", DateTime.Today);
        Set(card, "_month", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
        typeof(TodayCardView).GetMethod("Render", Private, Type.EmptyTypes)!.Invoke(card, null);
        typeof(TodayCardView).GetMethod("Week_Click", Private)!.Invoke(card, [card, new RoutedEventArgs()]);
        ((TextBox)card.FindName("TaskInputBox")).Text = "Call Ana Friday 9:00";
        SaveCard(card, 360, "today-tasks");
    });

    [Fact]
    public void Email() => wpf.Run(() =>
    {
        Theme();
        var code = new EmailNotification { Sender = "Example Store", Subject = "Your sign-in code", BodyPreview = "Use 481205 to finish signing in. The code works for ten minutes.", ClientSource = "Gmail", ExtractedVerificationCode = "481205", ReceivedTime = DateTime.Today.AddHours(9.7) };
        var lunch = new EmailNotification { Sender = "Ana", Subject = "Lunch on Friday?", BodyPreview = "The new place near the station has a table at 12:30. Shall I book it?", ClientSource = "Gmail", ReceivedTime = DateTime.Today.AddHours(9.2) };
        var card = new EmailCardView { DataContext = new { ShowTodayTab = true, Email = new { Current = code, CanMarkCurrentRead = true, Messages = new[] { code, lunch } } } };
        SaveCard(card, 370, "email");
        Assert.Contains(CardPicture.Descendants(card).OfType<TextBlock>(), t => t.Text == "Open in Gmail");
    });

    [Fact]
    public void PhoneDrop() => wpf.Run(() =>
    {
        Theme();
        string folder = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var shelf = new FileShelfService();
        foreach (string name in new[] { "Boarding pass.pdf", "Beach.jpg" })
        {
            File.WriteAllBytes(Path.Combine(folder, name), new byte[name.Length * 21_000]);
            shelf.AddFile(Path.Combine(folder, name));
        }
        // The page is only pretended to run: no listener, and an address and key that lead nowhere.
        var server = typeof(FileShelfService).GetField("_server", Private)!.GetValue(shelf)!;
        server.GetType().GetProperty("Url")!.SetValue(server, "http://192.168.1.20:51234/#" + new string('0', 64));
        server.GetType().GetProperty("IsRunning")!.SetValue(server, true);
        server.GetType().GetProperty("Status")!.SetValue(server, "Ready — each transfer needs approval on this PC");
        try
        {
            var model = Model(new AppSettings());
            Set(model, "_fileShelfService", shelf);
            model.ShareShelfFile(shelf.ShelfFiles[0], true);
            var card = new FileShelfCardView { DataContext = model };
            // Never the network address of the PC that draws the picture.
            card.Measure(new Size(592, 346));
            card.Arrange(new Rect(0, 0, 592, 346));
            card.UpdateLayout();
            var address = CardPicture.Descendants(card).OfType<ComboBox>().Single();
            address.ItemsSource = new[] { "192.168.1.20" };
            address.SelectedIndex = 0;
            SaveCard(card, 374, "phone-drop");
            Assert.Equal("192.168.1.20", address.SelectedItem);
            Assert.InRange(CardPicture.Descendants(card).OfType<QrCodeView>().Single().ActualWidth, 98, 150);
        }
        finally { server.GetType().GetProperty("IsRunning")!.SetValue(server, false); }
    });

    [Fact]
    public void PrivacyScreen() => wpf.Run(() =>
    {
        Theme();
        var now = DateTime.Today.AddHours(13);
        (string Source, string Sender, string Text, string Color)[] messages =
        [
            ("WhatsApp", "Ana", "Dinner tomorrow at 19:00?", "#25D366"),
            ("Email", "Example Store", "Your order is on its way", "#4DA3FF"),
            ("Discord", "Book club", "Chapter 4 for next week", "#5865F2")
        ];
        const PrivacyScreenNotificationDetail detail = PrivacyScreenNotificationDetail.FullPreview;
        var notifications = PrivacyScreenPolicy.BuildNotifications(messages.Select((m, i) => new PrivacyNotificationInput(m.Source, m.Source, m.Sender, m.Text, now.AddMinutes(-7 * i), m.Color)), detail, 6);
        var art = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr32, null, new byte[] { 90, 60, 200, 0, 200, 120, 60, 0, 60, 160, 220, 0, 120, 60, 90, 0 }, 8);
        var snapshot = new PrivacyScreenSnapshot(new WeatherInfo { Temperature = 18, IconKind = "PartlyCloudy" }, "18°C · Partly cloudy", "Asr 2h 5m", "Standup · in 8 min", "A Long Walk Home — The Paper Boats", notifications, detail)
        {
            SongTitle = "A Long Walk Home",
            SongArtist = "The Paper Boats",
            AlbumArt = art,
            Song = () => (0.4, "And the lights along the river lead me on"),
            Hours = Enumerable.Range(1, 5).Select(i => new HourlyForecast { Time = now.AddHours(i), Temp = 19 - i, IconKind = i < 4 ? "PartlyCloudy" : "Rain" }).ToList(),
            Meetings = [new("13:08", "Standup · in 8 min", true), new("16:00", "Busy", false)],
            Prayers = [new("Fajr", "04:58", "", true, false), new("Dhuhr", "11:41", "", true, false), new("Asr", "15:05", "2h 5m", false, true), new("Maghrib", "17:32", "", false, false), new("Isha", "18:50", "", false, false)],
        };
        var view = new PrivacyScreenView();
        view.Start(ThemePolicy.Default, "Auto", PrivacyScreenSize.Large, "Click or press Esc to wake", () => snapshot);
        view.Stop();
        ((TextBlock)view.FindName("ClockText")).Text = "13:00";
        // Drawn at 1280 x 720, so the README's width still shows the texts.
        var frame = new Border { Background = Brushes.Black, Child = view, Width = 1280, Height = 720 };
        for (int pass = 0; pass < 2; pass++)
        {
            frame.Measure(new Size(1280, 720));
            frame.Arrange(new Rect(0, 0, 1280, 720));
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            frame.UpdateLayout();
        }
        view.Stop();
        CardPicture.Save(frame, 1280, 720, "readme-privacy-screen");
    });
}
