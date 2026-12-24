using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class NotificationCardTests(WpfFixture wpf)
{
    [Theory]
    [InlineData(true, "notification")]
    [InlineData(false, "message")]
    public void TheCounterIsSingularForOne(bool apps, string word) => wpf.Run(() =>
    {
        AppResources.Load();
        var appItems = new ObservableCollection<AppNotification> { new() { AppName = "Chat", Title = "Ana", Message = "Hi" } };
        var discordItems = new ObservableCollection<DiscordNotification> { new() { Sender = "Ana", Message = "Hi" } };
        UserControl card = apps ? new AppsCardView() : new DiscordCardView();
        card.DataContext = new { RecentAppMessages = appItems, CurrentApp = appItems[0], Discord = new { Messages = discordItems, Current = discordItems[0] } };

        Assert.Contains($"1 {word}", Texts());
        appItems.Add(new() { AppName = "Chat" });
        discordItems.Add(new() { Sender = "Ben" });
        Assert.Contains($"2 {word}s", Texts());

        List<string> Texts()
        {
            card.Measure(new Size(620, 230));
            card.Arrange(new Rect(0, 0, 620, 230));
            card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            card.UpdateLayout();
            return CardPicture.Descendants(card).OfType<TextBlock>().Select(t => t.Text).ToList();
        }
    });

    [Fact]
    public void AnAppWindowsDoesNotKnowHasNoNameAndStopsNothing()
    {
        Assert.Equal("", DiscordNotificationService.ReadOrEmpty(() => throw new NotImplementedException()));
        Assert.Equal("", DiscordNotificationService.ReadOrEmpty(() => throw new COMException()));
        Assert.Equal("", DiscordNotificationService.ReadOrEmpty(() => null));
        Assert.Equal("Discord", DiscordNotificationService.ReadOrEmpty(() => "Discord"));
    }
}
