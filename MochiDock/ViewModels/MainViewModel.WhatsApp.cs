using MochiDock.Models;
using MascotMood = MochiDock.Core.MascotMood;

namespace MochiDock.ViewModels;

// The WhatsApp card (messages, conversations, reply drafts, sending and read sync) lives in WhatsAppViewModel; this file hosts
// it (IWhatsAppHost): the mute and quiet rules, the notification queue that follows the shown message and the card navigation
// when every message is gone. How a new message is announced (sound, expansion, gaming and locked queues) stays in
// OnGowaMessageReceived. Settings and UpdateSettings are implemented by the existing public members of MainViewModel.
public partial class MainViewModel : IWhatsAppHost
{
    /// <summary>The WhatsApp card. Created in the constructor.</summary>
    public WhatsAppViewModel WhatsApp { get; }

    /// <summary>The shown WhatsApp message, for the capsule and the window (the card binds <see cref="WhatsApp"/>).</summary>
    public WhatsAppNotification? CurrentWhatsApp => WhatsApp.Current;

    public bool HasMultipleWhatsAppAccounts => WhatsApp.HasMultipleAccounts;

    bool IWhatsAppHost.ShouldShowWhatsApp() => ShouldShowNotification("WhatsApp");

    void IWhatsAppHost.RunSilently(bool silent, Action change) => SetCurrentSilently(silent, change);

    void IWhatsAppHost.WhatsAppCurrentChanged(bool hasCurrent)
    {
        OnPropertyChanged(nameof(CurrentWhatsApp));
        if (hasCurrent) { if (!_recordSilently) EnqueueNotification(IslandCardType.WhatsApp); }
        else RemoveFromNotificationQueue(IslandCardType.WhatsApp);
    }

    // Leave the WhatsApp card for the next notification card, or the card it replaced (collapsing an unpinned dock).
    void IWhatsAppHost.WhatsAppCleared()
    {
        if (ActiveCardType != IslandCardType.WhatsApp) return;
        if (HasActiveDiscord) ActiveCardType = IslandCardType.Discord;
        else if (HasActiveEmail) ActiveCardType = IslandCardType.Email;
        else if (HasActiveApps) ActiveCardType = IslandCardType.Apps;
        else
        {
            ActiveCardType = ResolveNotificationDismissFallback();
            if (!_isPinned) IsExpanded = false;
        }
        MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
    }
}
