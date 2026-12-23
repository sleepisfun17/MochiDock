using System.IO;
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

/// <summary>"Add as task", names of pinned texts, and the keep awake and music tiles.</summary>
[Collection(WpfCollection.Name)]
public sealed class MessageTaskViewTests(WpfFixture wpf)
{
    private static MainViewModel Model(AppSettings? settings = null)
    {
        AppResources.Load();
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        string folder = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"));
        Set(model, "_settings", settings ?? new AppSettings { ShowTodayTab = true, ShowFileShelfTab = true });
        Set(model, "_tasksService", new TasksService(Path.Combine(folder, "tasks.json")));
        Set(model, "_clipboardService", new ClipboardService(new PinnedClipboardStore(Path.Combine(folder, "pinned.dat"))));
        return model;
    }

    private static void Set(object target, string field, object value) =>
        typeof(MainViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    [Fact]
    public void AMessageKeepsItsSenderAndADateIsOnlyUsedWhenItIsChosen() => wpf.Run(() =>
    {
        var model = Model();
        MessageTask? asked = null;
        model.MessageTaskRequested += t => asked = t;
        model.RequestMessageTask(new WhatsAppNotification { Sender = "Family", IsGroup = true, GroupName = "Family", SenderName = "Ana", Message = "Dinner tomorrow 19:00" });
        Assert.Equal("Ana in Family · WhatsApp", asked!.From);
        var options = asked.Options(asked.Title, DateTime.Now);
        model.AddMessageTask(asked, options[0]);
        model.AddMessageTask(asked, options[1]);
        var tasks = ((TasksService)typeof(MainViewModel).GetField("_tasksService", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(model)!).Tasks;
        Assert.Equal(("Dinner tomorrow 19:00", null), (tasks[1].Title, tasks[1].DueTime));
        Assert.Equal(("Dinner", DateTime.Today.AddDays(1).AddHours(19)), (tasks[0].Title, tasks[0].DueTime));
        Assert.All(tasks, t => Assert.StartsWith("From Ana in Family · WhatsApp", t.Note));

        Assert.Equal("Outlook", MainViewModel.TaskFrom(new EmailNotification { Subject = "Hi", ClientSource = "Outlook" })!.From);
        Assert.Equal("Build failed", MainViewModel.TaskFrom(new AppNotification { AppName = "CI", Title = "Build failed" })!.Title);
        Assert.Null(MainViewModel.TaskFrom(new ClipboardHistoryItem { ImagePng = [1] }));
        Assert.Null(MainViewModel.TaskFrom(null));
    });

    [Fact]
    public void WithoutTheTodayTabNothingIsAsked() => wpf.Run(() =>
    {
        var model = Model(new AppSettings { ShowTodayTab = false });
        model.MessageTaskRequested += _ => throw new InvalidOperationException();
        model.RequestMessageTask(new ClipboardHistoryItem { Text = "Text" });
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void APinnedTextShowsItsNameAndTheLinksFit(string theme) => wpf.Run(() =>
    {
        var model = Model();
        var service = model.ClipboardServiceInstance;
        var address = new ClipboardHistoryItem { Text = "Jalan Merdeka 17, Gambir, Jakarta Pusat 10110, a long address that does not fit in the row", IsPinned = true };
        service.History.Add(address);
        service.History.Add(new ClipboardHistoryItem { Text = "Send the photos to Ana" });
        model.NamePinnedClipboard(address, "  address ");
        Assert.Equal(("address", "Rename"), (address.Name, address.NameLabel));
        ThemeService.ApplyTheme(new Window(), theme);
        var card = new ClipboardCardView { DataContext = model };
        typeof(ClipboardCardView).GetMethod("AttachHistory", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, null);
        CardPicture.Render(card, 360 - 36, "clipboard-named-" + theme);
        var shown = CardPicture.Descendants(card).OfType<TextBlock>().Where(t => t.ActualWidth > 0).ToList();
        Assert.Single(shown, t => t.Text == "address");
        Assert.Equal(2, shown.Count(t => t.Text == "Add as task"));
        Assert.Single(shown, t => t.Text == "Rename");
        Assert.DoesNotContain(shown, t => t.Text == "Name");
        Assert.StartsWith("address · Jalan", MainWindow.QuickBoxRows(service.History).First(r => r.Item == address).Text);

        service.TogglePin(address);   // the name waits for the next time it is pinned
        Assert.False(address.IsNamed);
        Assert.DoesNotContain("address\n", address.SearchText);
        service.TogglePin(address);
        Assert.True(address.IsNamed);
    });

    public static TheoryData<string> Cards => new("email", "discord", "whatsapp", "apps");

    [Theory, MemberData(nameof(Cards))]
    public void TheButtonsOfAMessageFit(string which) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Default);
        var email = new EmailNotification { Sender = "Ana", Subject = "Invoice", BodyPreview = "Please pay", ClientSource = "Outlook" };
        var whatsApp = new WhatsAppNotification { Sender = "Family", GroupName = "Family", SenderName = "Ana", IsGroup = true, Message = "Dinner tomorrow 19:00" };
        var data = new
        {
            ShowTodayTab = true, OpenAppButtonText = "Open Calendar", CurrentApp = new AppNotification { AppName = "Calendar", Title = "Standup", Message = "In 10 min" },
            Email = new { Current = email, CanMarkCurrentRead = true }, Discord = new { Current = new DiscordNotification { Sender = "Ana", Message = "Hi" } },
            WhatsApp = new { Current = whatsApp, CanAllowCurrentGroup = true }
        };
        UserControl card = which switch { "email" => new EmailCardView(), "discord" => new DiscordCardView(), "whatsapp" => new WhatsAppCardView(), _ => new AppsCardView() };
        card.DataContext = data;
        CardPicture.Render(card, 360 - 36, "message-task-" + which);
        var buttons = CardPicture.Descendants(card).OfType<Button>().Where(b => b.ActualWidth > 0).ToList();
        Assert.Single(buttons, b => b.Content as string == "Add as task");
        Assert.All(buttons, b => Assert.InRange(b.TranslatePoint(new Point(b.ActualWidth, 0), card).X, 0, card.ActualWidth + 0.5));
    });

    [Fact]
    public void AwakeAndMusicEndByThemselvesAndTheTilesShowTheTimeLeft() => wpf.Run(() =>
    {
        var model = Model();
        ThemeService.ApplyTheme(new Window(), ThemePolicy.Matcha);
        try
        {
            Assert.True(model.KeepAwake(TimeSpan.FromMinutes(119)));
            model.PauseMusicIn(TimeSpan.FromMinutes(30));
            var card = new QuickControlsCardView { DataContext = model };
            typeof(QuickControlsCardView).GetMethod("ShowSleepTimers", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, null);
            CardPicture.Render(card, 360 - 36, "controls-sleep-timers");
            var texts = CardPicture.Descendants(card).OfType<TextBlock>().Where(t => t.ActualWidth > 0).ToList();
            Assert.Contains(texts, t => t.Text == "1 h 59 min left");
            Assert.Contains(texts, t => t.Text == "30 min left");

            // The PC slept past the music's time, so nothing is paused (the bare model has no media service to ask); awake ends as well.
            typeof(MainViewModel).GetMethod("TickSleepTimers", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(model, [DateTimeOffset.UtcNow.AddHours(3)]);
            Assert.Null(model.MusicOffAt);
            Assert.Null(model.AwakeUntil);
        }
        finally { model.StopSleepTimers(); }
    });
}
