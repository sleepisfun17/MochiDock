using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>
/// The dock-side rules for the Email and Discord cards (<see cref="NotificationCardNavigation"/>, used by
/// MainViewModel's <see cref="INotificationCardHost"/>): a muted or quiet arrival never joins the queue, and a cleared card hands
/// over to WhatsApp, then the other of Email and Discord, then Apps, before the dock falls back.
/// </summary>
public sealed class NotificationCardNavigationTests
{
    [Theory]
    [InlineData(true, true, false, true)]    // a shown message is announced
    [InlineData(true, false, false, false)]  // muted, snoozed or quiet: kept on the card, not announced
    [InlineData(true, true, true, false)]    // recorded quietly by the dock
    [InlineData(false, true, false, false)]  // no message: nothing to queue
    public void OnlyAShownMessageJoinsTheQueue(bool hasCurrent, bool shown, bool recordingSilently, bool expected) =>
        Assert.Equal(expected, NotificationCardNavigation.ShouldQueue(hasCurrent, shown, recordingSilently));

    [Theory]
    // cleared, WhatsApp, Email, Discord, Apps => next card
    [InlineData(IslandCardType.Email, true, false, true, true, IslandCardType.WhatsApp)]
    [InlineData(IslandCardType.Email, false, false, true, true, IslandCardType.Discord)]
    [InlineData(IslandCardType.Email, false, false, false, true, IslandCardType.Apps)]
    [InlineData(IslandCardType.Discord, true, true, false, true, IslandCardType.WhatsApp)]
    [InlineData(IslandCardType.Discord, false, true, false, true, IslandCardType.Email)]
    [InlineData(IslandCardType.Discord, false, false, false, true, IslandCardType.Apps)]
    public void AClearedCardHandsOverInTheDockOrder(IslandCardType cleared, bool whatsApp, bool email, bool discord, bool apps, IslandCardType expected) =>
        Assert.Equal(expected, NotificationCardNavigation.NextAfterClear(cleared, whatsApp, email, discord, apps));

    [Theory]
    [InlineData(IslandCardType.Email)]
    [InlineData(IslandCardType.Discord)]
    public void WithNoNotificationCardLeftTheDockFallsBack(IslandCardType cleared) =>
        Assert.Null(NotificationCardNavigation.NextAfterClear(cleared, false, false, false, false));

    // A stale flag for the card being cleared must never send the dock straight back to it.
    [Fact]
    public void AClearedCardNeverHandsOverToItself()
    {
        Assert.Null(NotificationCardNavigation.NextAfterClear(IslandCardType.Email, false, hasEmail: true, false, false));
        Assert.Null(NotificationCardNavigation.NextAfterClear(IslandCardType.Discord, false, false, hasDiscord: true, false));
    }
}
