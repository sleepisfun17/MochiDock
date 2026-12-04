namespace MochiDock.ViewModels;

/// <summary>
/// The dock's rules for the Email and Discord cards, kept apart from <see cref="MainViewModel"/> so they can be tested without the
/// dock's services: when a shown message joins the notification queue, and which card takes over when one empties.
/// </summary>
public static class NotificationCardNavigation
{
    /// <summary>
    /// A shown message joins the queue unless it arrived while its source is muted, snoozed or quiet (<paramref name="shown"/>
    /// false) or while the dock records quietly. A card with no message leaves the queue (handled by the caller).
    /// </summary>
    public static bool ShouldQueue(bool hasCurrent, bool shown, bool recordingSilently) =>
        hasCurrent && shown && !recordingSilently;

    /// <summary>
    /// The card to show after the Email or Discord card was cleared: WhatsApp first, then the other of Email and Discord, then
    /// Apps. Null means no notification card is left, so the dock falls back to the card it had before.
    /// </summary>
    public static IslandCardType? NextAfterClear(IslandCardType cleared, bool hasWhatsApp, bool hasEmail, bool hasDiscord, bool hasApps)
    {
        if (hasWhatsApp) return IslandCardType.WhatsApp;
        if (cleared == IslandCardType.Email && hasDiscord) return IslandCardType.Discord;
        if (cleared == IslandCardType.Discord && hasEmail) return IslandCardType.Email;
        if (hasApps) return IslandCardType.Apps;
        return null;
    }
}
