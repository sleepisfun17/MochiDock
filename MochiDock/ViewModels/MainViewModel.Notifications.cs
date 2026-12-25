using MochiDock.Models;
using MochiDock.Services;
using MascotMood = MochiDock.Core.MascotMood;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    // ───────────── Multi-Notification Rotation & Priority Queue ─────────────
    private readonly List<IslandCardType> _notificationQueue = new();
    private int _rotationIndex = 0;
    private bool _isNotificationTakeover = false;
    private DateTime _takeoverStartTime = DateTime.MinValue;

    public bool IsNotificationTakeover => _isNotificationTakeover;

    public void StartNotificationTakeover()
    {
        _isNotificationTakeover = true;
        _takeoverStartTime = DateTime.UtcNow;
        RaiseCapsuleStateChanged();
    }

    public void EndNotificationTakeover()
    {
        if (!_isNotificationTakeover) return;
        _isNotificationTakeover = false;
        RaiseCapsuleStateChanged();
    }

    // A message that is muted, snoozed or arrives in quiet hours is still stored (the tab shows it), but it must not enter the notification
    // queue: the queue is what puts "New message" in the capsule and starts the take-over.
    private bool _recordSilently;

    private void SetCurrentSilently(bool silent, Action assign)
    {
        _recordSilently = silent;
        try { assign(); }
        finally { _recordSilently = false; }
    }

    private static string? NotificationAppName(IslandCardType type) => type switch
    {
        IslandCardType.Email => "Email",
        IslandCardType.WhatsApp => "WhatsApp",
        IslandCardType.Discord => "Discord",
        IslandCardType.Apps => "Apps",
        _ => null,
    };

    public void EnqueueNotification(IslandCardType type)
    {
        if (NotificationAppName(type) is { } app && !ShouldShowNotification(app))
        {
            RemoveFromNotificationQueue(type);
            return;
        }

        _notificationQueue.Remove(type);
        _notificationQueue.Insert(0, type); // Priority: newest incoming is front
        _rotationIndex = 0;

        bool isGaming = _hardwareService.IsGameRunning() || _wasGaming;
        if ((HasActiveMedia && !isGaming) || (AutoSettleNotifications && !HasActiveMedia))
        {
            StartNotificationTakeover();
        }
        else
        {
            RaiseCapsuleStateChanged();
        }
    }

    private void PruneSuppressedNotifications()
    {
        if (!MochiDock.Core.NotificationMutePolicy.Prune(_notificationQueue, NotificationAppName, ShouldShowNotification)) return;
        if (_rotationIndex >= _notificationQueue.Count)
        {
            _rotationIndex = Math.Max(0, _notificationQueue.Count - 1);
        }
        if (_notificationQueue.Count == 0)
        {
            _isNotificationTakeover = false;
        }
        RaiseCapsuleStateChanged();
    }

    public void RemoveFromNotificationQueue(IslandCardType type)
    {
        _notificationQueue.Remove(type);
        if (_rotationIndex >= _notificationQueue.Count)
        {
            _rotationIndex = Math.Max(0, _notificationQueue.Count - 1);
        }
        if (_notificationQueue.Count == 0)
        {
            _isNotificationTakeover = false;
        }
        RaiseCapsuleStateChanged();
    }

    public void AdvanceNotificationRotation()
    {
        if (_notificationQueue.Count <= 1) return;
        _rotationIndex = (_rotationIndex + 1) % _notificationQueue.Count;
        RaiseCapsuleStateChanged();
    }

    public IslandCardType? CurrentRotationItem =>
        _notificationQueue.Count > 0 && _rotationIndex < _notificationQueue.Count
            ? _notificationQueue[_rotationIndex]
            : null;

    public int NotificationCount => _notificationQueue.Count;

    public bool IsNotificationInMainPill =>
        _notificationQueue.Count > 0 && (_isNotificationTakeover || (!AutoSettleNotifications && !HasActiveMedia && !IsStatsShownInCapsule));

    public string RotationPositionText =>
        _notificationQueue.Count > 1 ? $"{_rotationIndex + 1}/{_notificationQueue.Count}" : "";

    public bool ShowRotationPosition =>
        IsNotificationInMainPill && _notificationQueue.Count > 1;

    public bool HasCompanionBubble =>
        _notificationQueue.Count > 0 && (HasActiveMedia || IsStatsShownInCapsule || AutoSettleNotifications) && !_isNotificationTakeover && !_wasGaming && !_hardwareStats.IsGamingMode;

    public bool HasMultipleActivities =>
        ((HasActiveMedia ? 1 : 0) + _notificationQueue.Count + (IsStatsShownInCapsule ? 1 : 0)) > 1;

    public bool HasSingleNotification => IsNotificationInMainPill;

    public IslandCardType? PrimaryCompanionItem =>
        _notificationQueue.Count > 0 ? _notificationQueue[0] : null;

    public string CompanionBubbleType => PrimaryCompanionItem switch
    {
        IslandCardType.WhatsApp => "WhatsApp",
        IslandCardType.Discord => "Discord",
        IslandCardType.Apps => "Apps",
        IslandCardType.Email => "Email",
        _ => ""
    };

    public string CompanionBubbleBadge => PrimaryCompanionItem switch
    {
        IslandCardType.WhatsApp => "💬",
        IslandCardType.Discord => "🎮",
        IslandCardType.Apps => "🔔",
        IslandCardType.Email => "✉️",
        _ => ""
    };

    public string CompanionBubbleColor => PrimaryCompanionItem switch
    {
        IslandCardType.WhatsApp => "#25D366",
        IslandCardType.Discord => "#5865F2",
        IslandCardType.Apps => "#8E8E98",
        IslandCardType.Email => "#0A84FF",
        _ => "#8E8E98"
    };

    public string CompanionExtraCountText =>
        _notificationQueue.Count > 1 ? $"+{_notificationQueue.Count - 1}" : "";

    public bool HasCompanionExtraCount => _notificationQueue.Count > 1;

    private void OnEmailReceived(EmailNotification notif)
    {
        App.BeginOnUI(() =>
        {
            RecordMessage(MochiDock.Core.ActivitySource.Email);
            bool emailShown = ShouldShowNotification("Email");
            Email.Receive(notif, emailShown);
            if (!emailShown) { MochiDock.Services.AppLog.Info("Email", "Not shown: email notifications are muted, snoozed or in quiet hours."); NoteQuietMiss("Email", $"✉️ {notif.Sender}: {notif.Subject}"); return; }
            bool isGaming = _hardwareService.IsGameRunning();

            if (_isWorkstationLocked && _settings.EnableOvernightGreeting)
            {
                // Locked screen: queue silently
                MochiDock.Services.AppLog.Info("Email", "Queued: the workstation is locked.");
                _lockedEmailCount++;
                _lockedPreviews.Add($"✉️ {notif.Sender}: {notif.Subject}");
                return;
            }

            if (isGaming && GamingDndActive)
            {
                // Gaming DND: queue silently without audio or expansion
                MochiDock.Services.AppLog.Info("Email", "Queued: a game is running (gaming do-not-disturb).");
                _queuedGamingEmailCount++;
                _queuedGamingPreviews.Add($"✉️ {notif.Sender}: {notif.Subject}");
                return;
            }

            if (HoldForAutoQuiet("Email", $"✉️ {notif.Sender}: {notif.Subject}")) return;

            // Normal Desktop state: play sound and show notification
            PresentIncomingNotification(IslandCardType.Email, $"✉️ {notif.Sender}: {notif.Subject}");
        });
    }

    /// <summary>Applies whether Outlook is watched, and which folders (besides every Inbox), to the running mail service.</summary>
    public void ApplyOutlookFolders(IReadOnlyList<string> names)
    {
        if ((_mailService as CompositeMailService)?.Find<OutlookMailService>() is not { } outlook) return;
        outlook.UpdateTrackedFolders(names, _settings.OutlookOnlyListedFolders);
        if (outlook.Enabled == _settings.EnableOutlookMail) return;
        _ = outlook.UpdateEnabled(_settings.EnableOutlookMail);
        Email.RefreshMarkRead();
        OnPropertyChanged(nameof(IntegrationStatus));
    }

    private bool ShouldShowNotification(string app) =>
        MochiDock.Core.NotificationMutePolicy.IsAllowed(
            app,
            DateTime.Now,
            _snoozedUntil,
            _settings.MuteEmail,
            _settings.MuteDiscord,
            _settings.MuteApps,
            _settings.MuteWhatsApp,
            _settings.QuietHoursEnabled,
            _settings.QuietHoursStart,
            _settings.QuietHoursEnd);

    /// <summary>When the active snooze ends; null when notifications are not snoozed (the tray menu shows it).</summary>
    public DateTime? NotificationsSnoozedUntil => _snoozedUntil > DateTime.Now ? _snoozedUntil : null;

    public void SnoozeNotifications(TimeSpan duration)
    {
        _snoozedUntil = DateTime.Now.Add(duration);
        UpdateSettings(x => x.SnoozeUntilTicks = _snoozedUntil.Ticks);
    }

    private void OnGowaMessageReceived(WhatsAppNotification notif)
    {
        App.BeginOnUI(() =>
        {
            RecordMessage(MochiDock.Core.ActivitySource.WhatsApp);
            bool whatsAppShown = ShouldShowNotification("WhatsApp");
            WhatsApp.Receive(notif, whatsAppShown);
            if (!whatsAppShown) { NoteQuietMiss("WhatsApp", $"💬 {notif.Sender}: {notif.Message}"); return; }
            bool isGaming = _hardwareService.IsGameRunning();

            if (_isWorkstationLocked && _settings.EnableOvernightGreeting)
            {
                // Locked screen: queue silently
                _lockedWhatsAppCount++;
                _lockedPreviews.Add($"💬 {notif.Sender}: {notif.Message}");
                return;
            }

            if (isGaming && GamingDndActive && MochiDock.Core.GamingAllowList.AllowsWhatsApp(_settings.GamingAllowList, notif.FromJid, notif.DeviceId))
            {
                // On the "let through while gaming" list: show it in the gaming capsule, nothing else changes
                ShowGamingPassThrough(MochiDock.Core.GamingAllowList.CapsuleText(notif.IsGroup && !string.IsNullOrWhiteSpace(notif.GroupName) ? notif.GroupName : notif.Sender, notif.Message));
                return;
            }

            if (isGaming && GamingDndActive)
            {
                // Gaming DND: queue silently without audio or expansion
                _queuedGamingWhatsAppCount++;
                _queuedGamingPreviews.Add($"💬 {notif.Sender}: {notif.Message}");
                return;
            }

            if (HoldForAutoQuiet("WhatsApp", $"💬 {notif.Sender}: {notif.Message}",
                    MochiDock.Core.GamingAllowList.AllowsWhatsApp(_settings.GamingAllowList, notif.FromJid, notif.DeviceId))) return;

            // Normal Desktop state: play sound and show notification
            string speechSender = notif.IsGroup && !string.IsNullOrWhiteSpace(notif.GroupName) ? notif.GroupName : notif.Sender;
            PresentIncomingNotification(IslandCardType.WhatsApp, $"💬 {speechSender}: {notif.Message}");
        });
    }

    private void PresentIncomingNotification(IslandCardType cardType, string? speechPreview = null)
    {
        SoundService.PlayNotificationSound();
        MascotMood = MascotMood.Excited;
        if (!string.IsNullOrWhiteSpace(speechPreview))
            RaiseCompanionSpeech(speechPreview, 6500, opensDock: true);
        if (!MochiDock.Core.DockInteractionPolicy.ShouldSwitchTabOnNotification(IsExpanded))
            return;

        SnapshotCardBeforeNotification();
        ActiveCardType = cardType;
        if (_settings.AutoExpandNotificationsOnArrival)
        {
            IsExpanded = true;
            _autoCollapseTimer.Stop();
            _autoCollapseTimer.Start();
        }
        else
        {
            // Minimal notification mode: a capsule banner that expands on hover
            StartNotificationTakeover();
        }
    }

    private void OnGowaMessageReadOrDismissed(string chatJid, List<string>? readIds, string deviceId)
    {
        App.BeginOnUI(() =>
        {
            // When everything was read, the card is gone; an unpinned dock also collapses.
            if (WhatsApp.ApplyRead(chatJid, readIds, deviceId) && !_isPinned) IsExpanded = false;
        });
    }

    private void OnDiscordMessageReceived(DiscordNotification notif)
    {
        App.BeginOnUI(() =>
        {
            RecordMessage(MochiDock.Core.ActivitySource.Discord);
            bool discordShown = ShouldShowNotification("Discord");
            Discord.Receive(notif, discordShown);
            if (!discordShown) { NoteQuietMiss("Discord", $"🎮 {notif.Sender}: {notif.Message}"); return; }
            bool isGaming = _hardwareService.IsGameRunning();

            if (_isWorkstationLocked && _settings.EnableOvernightGreeting)
            {
                // Locked screen: queue silently
                _lockedDiscordCount++;
                _lockedPreviews.Add($"🎮 {notif.Sender}: {notif.Message}");
                return;
            }

            if (isGaming && GamingDndActive && MochiDock.Core.GamingAllowList.AllowsDiscord(_settings.GamingAllowList, notif.Sender))
            {
                ShowGamingPassThrough(MochiDock.Core.GamingAllowList.CapsuleText(notif.Sender, notif.Message));
                return;
            }

            if (isGaming && GamingDndActive)
            {
                // Gaming DND: queue silently without audio or expansion
                _queuedGamingDiscordCount++;
                _queuedGamingPreviews.Add($"🎮 {notif.Sender}: {notif.Message}");
                return;
            }

            if (HoldForAutoQuiet("Discord", $"🎮 {notif.Sender}: {notif.Message}",
                    MochiDock.Core.GamingAllowList.AllowsDiscord(_settings.GamingAllowList, notif.Sender))) return;

            // Normal Desktop state: play sound and show notification
            PresentIncomingNotification(IslandCardType.Discord, $"🎮 {notif.Sender}: {notif.Message}");
        });
    }

    private void OnDiscordMessageRemoved(uint toastId) => App.BeginOnUI(() => Discord.RemoveToast(toastId));

    // True when a notification tab was opened from the side companion bubble (one-time visit).
    private bool _isTransientCompanionView;
    private IslandCardType? _cardBeforeNotificationTakeover;

    /// <summary>Clears the one-time side-bubble flag (manual tab click, pin, etc.).</summary>
    public void ClearTransientCompanionView()
    {
        _isTransientCompanionView = false;
        _cardBeforeNotificationTakeover = null;
    }
    public bool IsTransientCompanionView => _isTransientCompanionView;

    private void SnapshotCardBeforeNotification()
    {
        if (ActiveCardType != IslandCardType.Email &&
            ActiveCardType != IslandCardType.WhatsApp &&
            ActiveCardType != IslandCardType.Discord &&
            ActiveCardType != IslandCardType.Apps &&
            ActiveCardType != IslandCardType.Summary)
        {
            _cardBeforeNotificationTakeover = ActiveCardType;
        }
    }

    private IslandCardType ResolveNotificationDismissFallback()
    {
        if (CurrentMedia.IsPlaying) return IslandCardType.Media;
        if (_cardBeforeNotificationTakeover.HasValue && ValidCardAvailable(_cardBeforeNotificationTakeover.Value.ToString()))
        {
            var card = _cardBeforeNotificationTakeover.Value;
            _cardBeforeNotificationTakeover = null;
            return card;
        }
        return Enum.Parse<IslandCardType>(ValidManualCard());
    }

    /// <summary>
    /// Called right before a hover/click expand from the collapsed main bubble.
    /// If the current tab was opened transiently from the side bubble and media is playing, return to Media.
    /// </summary>
    public void PrepareHoverExpand()
    {
        if (IsPrayerArrivalVisible)
        {
            DismissPrayerArrival();
            _isTransientCompanionView = false;
            ActiveCardType = IslandCardType.Prayer;
            return;
        }

        if (IsPrayerReminderVisible)
        {
            _isTransientCompanionView = false;
            ActiveCardType = IslandCardType.Prayer;
            return;
        }

        // If an incoming notification is active in the pill, ensure expanding opens directly to that notification card!
        if (IsNotificationInMainPill && CurrentRotationItem.HasValue)
        {
            _isTransientCompanionView = false;
            ActiveCardType = CurrentRotationItem.Value;
            return;
        }

        _isTransientCompanionView = false;
        ActiveCardType = Enum.Parse<IslandCardType>(ValidManualCard());
    }
    public void OpenCompanionActivity()
    {
        _isTransientCompanionView = _notificationQueue.Count > 0;
        var targetType = PrimaryCompanionItem ?? (_notificationQueue.Count > 0 ? _notificationQueue[0] : (IslandCardType?)null);

        if (targetType == IslandCardType.WhatsApp)
        {
            ShowWhatsApp(false);
        }
        else if (targetType == IslandCardType.Discord)
        {
            ShowDiscord(false);
        }
        else if (targetType == IslandCardType.Apps)
        {
            ShowApps(false);
        }
        else if (targetType == IslandCardType.Email)
        {
            ShowEmail(false);
        }
        else if (HasActiveMedia)
        {
            ShowMedia(false);
        }
    }

    public void OpenCurrentNotificationActivity()
    {
        var targetType = CurrentRotationItem ?? PrimaryCompanionItem;
        if (targetType == IslandCardType.WhatsApp) ShowWhatsApp(false);
        else if (targetType == IslandCardType.Discord) ShowDiscord(false);
        else if (targetType == IslandCardType.Apps) ShowApps(false);
        else if (targetType == IslandCardType.Email) ShowEmail(false);
        else if (HasActiveMedia) ShowMedia(false);
    }

}
