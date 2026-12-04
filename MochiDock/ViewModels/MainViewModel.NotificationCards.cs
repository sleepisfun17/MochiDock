using MochiDock.Models;
using MascotMood = MochiDock.Core.MascotMood;

namespace MochiDock.ViewModels;

/// <summary>The dock queue and navigation callbacks for the Email and Discord cards.</summary>
public interface INotificationCardHost
{
    void NotificationCardCurrentChanged(IslandCardType kind, bool hasCurrent, bool shown);
    void NotificationCardCleared(IslandCardType kind);
    void CollapseNotificationDock();
}

public partial class MainViewModel : INotificationCardHost
{
    public EmailViewModel Email { get; }
    public DiscordViewModel Discord { get; }

    // The capsule and window still follow the individual cards' selections.
    public EmailNotification? CurrentEmail => Email.Current;
    public DiscordNotification? CurrentDiscord => Discord.Current;

    void INotificationCardHost.NotificationCardCurrentChanged(IslandCardType kind, bool hasCurrent, bool shown)
    {
        OnPropertyChanged(kind == IslandCardType.Email ? nameof(CurrentEmail) : nameof(CurrentDiscord));
        if (!hasCurrent) RemoveFromNotificationQueue(kind);
        else if (shown && !_recordSilently) EnqueueNotification(kind);
    }

    void INotificationCardHost.NotificationCardCleared(IslandCardType kind)
    {
        if (ActiveCardType != kind) return;
        if (HasActiveWhatsApp) ActiveCardType = IslandCardType.WhatsApp;
        else if (kind == IslandCardType.Email && HasActiveDiscord) ActiveCardType = IslandCardType.Discord;
        else if (kind == IslandCardType.Discord && HasActiveEmail) ActiveCardType = IslandCardType.Email;
        else if (HasActiveApps) ActiveCardType = IslandCardType.Apps;
        else
        {
            ActiveCardType = ResolveNotificationDismissFallback();
            if (!_isPinned) IsExpanded = false;
        }
        MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
    }

    void INotificationCardHost.CollapseNotificationDock() => IsExpanded = false;

    public void OpenSummaryEmail()
    {
        if (!Email.OpenNewest()) ShowEmail(false);
    }
}
