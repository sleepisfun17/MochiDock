using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// What <see cref="WhatsAppViewModel"/> needs from the dock: the settings, whether WhatsApp may show right now (mutes, quiet
/// hours, snooze), the notification queue that follows the shown message, and the card navigation when every message is gone.
/// </summary>
public interface IWhatsAppHost
{
    AppSettings Settings { get; }
    void UpdateSettings(Action<AppSettings> change, SettingsApply effects = SettingsApply.None);
    /// <summary>False while WhatsApp is muted, snoozed or in quiet hours: a new message is then kept without announcing it.</summary>
    bool ShouldShowWhatsApp();
    /// <summary>Runs a change of the shown message; while <paramref name="silent"/>, the change does not join the notification queue.</summary>
    void RunSilently(bool silent, Action change);
    /// <summary>The shown message changed: the dock queues WhatsApp when there is one and drops it when there is none.</summary>
    void WhatsAppCurrentChanged(bool hasCurrent);
    /// <summary>Every WhatsApp message is gone: the dock leaves the WhatsApp card.</summary>
    void WhatsAppCleared();
}

/// <summary>
/// The WhatsApp card: the recent messages and their conversations, the shown message (the reply target), reply drafts kept per
/// chat, sending with its short "Sent" grace, read sync from GOWA, and muting or allowing a chat. Every change of the reply target
/// goes through <see cref="SwitchTarget"/>, which stores the draft with the chat it was typed for and loads the next chat's own
/// draft, so text typed for one chat can never be sent to another. Call on the UI thread.
/// </summary>
public sealed class WhatsAppViewModel : INotifyPropertyChanged
{
    private const int MaxMessages = 10;

    private readonly IWhatsAppHost _host;
    private readonly IWhatsAppClient _client;
    private readonly Dispatcher _dispatcher;
    private readonly WhatsAppDraftStore _drafts = new();
    private WhatsAppNotification? _current;
    private WhatsAppConversation? _selectedConversation;
    private string _replyText = "";
    private bool _loadingDraft;
    private bool _isSendingReply;
    private string _sendErrorText = "";

    private string? _replyGraceJid;
    private string? _replyGraceDeviceId;
    private DateTimeOffset _replyGraceDeadlineUtc;
    private bool _isReplyFocused;
    private bool _isCardHovered;
    private DispatcherTimer? _replyGraceTimer;

    /// <summary>Create on the UI thread: group history is merged on the dispatcher this runs on.</summary>
    public WhatsAppViewModel(IWhatsAppHost host, IWhatsAppClient client)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>A reply was sent (the card scrolls to it).</summary>
    public event Action? ReplySent;

    /// <summary>The recent messages, newest first (at most ten incoming, plus your sent replies).</summary>
    public ObservableCollection<WhatsAppNotification> Messages { get; } = new();
    /// <summary>One entry per chat with unread messages.</summary>
    public ObservableCollection<WhatsAppConversation> Conversations { get; } = new();

    /// <summary>The shown message; a reply goes to its chat and account.</summary>
    public WhatsAppNotification? Current => _current;
    public bool HasCurrent => _current != null;
    public WhatsAppConversation? SelectedConversation => _selectedConversation;

    /// <summary>True when more than one WhatsApp account is linked; account labels are shown only then.</summary>
    public bool HasMultipleAccounts => GowaAccountPolicy.ShowLabels(_client.Accounts.Count);

    public string ReplyHint => !string.IsNullOrWhiteSpace(_current?.Sender) ? $"Reply to {_current.Sender}…" : "Reply…";

    /// <summary>The reply box. Its text is the draft of the shown chat only.</summary>
    public string ReplyText
    {
        get => _replyText;
        set
        {
            if (_replyText == value) return;
            _replyText = value;
            if (!_loadingDraft && !string.IsNullOrEmpty(_sendErrorText)) SetSendError("");
            if (!_loadingDraft && _current != null) _drafts.Set(_current.DeviceId, _current.FromJid, value);
            OnPropertyChanged();
        }
    }

    public bool IsSendingReply
    {
        get => _isSendingReply;
        private set
        {
            if (_isSendingReply == value) return;
            _isSendingReply = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSendReply));
        }
    }
    public bool CanSendReply => !_isSendingReply;

    public string SendErrorText => _sendErrorText;
    public bool HasSendError => !string.IsNullOrEmpty(_sendErrorText);

    private void SetSendError(string message)
    {
        if (_sendErrorText == message) return;
        _sendErrorText = message;
        OnPropertyChanged(nameof(SendErrorText));
        OnPropertyChanged(nameof(HasSendError));
    }

    public bool IsReplyGraceActive => !string.IsNullOrEmpty(_replyGraceJid);
    public string SentStatusText => IsReplyGraceActive ? "Sent ✓ · type another reply or Dismiss" : "";

    /// <summary>True when "only notify for listed groups" is on and the shown message is from a group that is not on the list yet.</summary>
    public bool CanAllowCurrentGroup =>
        _host.Settings.WhatsAppOnlyListedGroups && _current is { IsGroup: true } current && !string.IsNullOrWhiteSpace(current.FromJid) &&
        !GowaAccountPolicy.IsMuted(_host.Settings.WhatsAppAllowedGroups, current.FromJid, current.DeviceId);

    /// <summary>The linked accounts changed (account labels show only with several).</summary>
    public void NotifyAccountsChanged() => OnPropertyChanged(nameof(HasMultipleAccounts));

    // ───────────── Incoming messages and read sync ─────────────

    /// <summary>
    /// Adds an incoming message to its conversation and, unless a reply is being written to the shown chat, shows it. The caller
    /// decides how it is announced (sound, expansion, gaming or locked queues).
    /// </summary>
    public void Receive(WhatsAppNotification notif, bool shown)
    {
        Messages.Insert(0, notif);
        while (Messages.Count > MaxMessages) Messages.RemoveAt(Messages.Count - 1);

        string chatKey = !string.IsNullOrEmpty(notif.FromJid) ? notif.FromJid : (notif.IsGroup ? notif.GroupName : notif.SenderName);
        var conv = Conversations.FirstOrDefault(c => string.Equals(c.ChatJid, chatKey, StringComparison.OrdinalIgnoreCase) &&
            GowaAccountPolicy.AppliesTo(c.DeviceId, notif.DeviceId));
        if (conv == null)
        {
            conv = new WhatsAppConversation
            {
                ChatJid = chatKey,
                DeviceId = notif.DeviceId,
                Title = notif.IsGroup && !string.IsNullOrWhiteSpace(notif.GroupName) ? notif.GroupName : notif.SenderName,
                IsGroup = notif.IsGroup,
                UnreadCount = 0,
            };
            Conversations.Add(conv);
            // A group's earlier messages give the new one context.
            if (notif.IsGroup && !string.IsNullOrEmpty(notif.FromJid)) _ = LoadGroupHistoryAsync(conv, notif.FromJid, notif.DeviceId);
        }

        conv.UnreadCount++;
        conv.LatestMessage = notif;
        conv.Messages.Insert(0, notif);
        while (conv.Messages.Count > MaxMessages) conv.Messages.RemoveAt(conv.Messages.Count - 1);

        bool keepTarget = WhatsAppReplyGracePolicy.ShouldPreserveActiveReplyTarget(_current != null, !string.IsNullOrWhiteSpace(ReplyText), _isReplyFocused);
        if (!keepTarget) _host.RunSilently(!shown, () => SwitchTarget(notif));
    }

    /// <summary>
    /// GOWA reported messages read (by id) or a whole chat read or answered elsewhere: drops them, keeps the shown chat when it is
    /// still there, and clears the card when nothing is left. Returns true when the card was cleared.
    /// </summary>
    public bool ApplyRead(string chatJid, IReadOnlyCollection<string>? readIds, string deviceId)
    {
        // Your own reply comes back as a read of the chat; the grace keeps it on screen.
        if (WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(_replyGraceJid, _replyGraceDeviceId, chatJid, deviceId)) return false;

        if (readIds is { Count: > 0 })
        {
            var readSet = new HashSet<string>(readIds, StringComparer.OrdinalIgnoreCase);
            RemoveMessages(m => !string.IsNullOrEmpty(m.RemoteId) && readSet.Contains(m.RemoteId));
        }
        else
        {
            // A chat read or answered on one account must not clear the same contact on another account, and reading one chat
            // must never clear another whose id merely contains it.
            RemoveMessages(m => IsChat(m, chatJid, deviceId));
        }

        for (int i = Conversations.Count - 1; i >= 0; i--)
        {
            var c = Conversations[i];
            if (GowaAccountPolicy.AppliesTo(c.DeviceId, deviceId) && GowaAccountPolicy.SameChat(c.ChatJid, chatJid) &&
                !Messages.Any(m => GowaAccountPolicy.SameChat(m.FromJid, c.ChatJid) && GowaAccountPolicy.AppliesTo(m.DeviceId, c.DeviceId)))
            {
                Conversations.RemoveAt(i);
            }
        }

        if (Messages.Count == 0)
        {
            Dismiss();
            return true;
        }
        _host.RunSilently(!_host.ShouldShowWhatsApp(), RetargetIfGone);
        return false;
    }

    // ───────────── The card's actions ─────────────

    public void SelectMessage(WhatsAppNotification? notif)
    {
        if (notif == null || notif.IsFromMe || ReferenceEquals(_current, notif)) return;
        if (!WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(_replyGraceJid, _replyGraceDeviceId, notif.FromJid, notif.DeviceId))
            ClearReplyGrace();
        SwitchTarget(notif);
    }

    public void DismissMessage(WhatsAppNotification? notif)
    {
        if (notif != null && WhatsAppReplyGracePolicy.ShouldSuppressOutgoingEcho(_replyGraceJid, _replyGraceDeviceId, notif.FromJid, notif.DeviceId))
        {
            // Dismissing during the "Sent" grace closes the answered chat.
            ClearReplyGrace();
            _drafts.Clear(notif.DeviceId, notif.FromJid);
            PurgeChat(notif.FromJid, notif.DeviceId);
            return;
        }

        if (notif != null)
        {
            Messages.Remove(notif);
            if (_selectedConversation is { } conv)
            {
                conv.Messages.Remove(notif);
                if (conv.UnreadCount > 0) conv.UnreadCount--;
                if (conv.Messages.Count == 0) Conversations.Remove(conv);
            }
        }

        if (Messages.Count == 0) Dismiss();
        else RetargetIfGone();
    }

    public void ClearAll() => Dismiss();

    /// <summary>Clears every message, conversation and draft, and leaves the card.</summary>
    public void Dismiss()
    {
        ClearReplyGrace();
        _drafts.ClearAll();
        SetReplyTextQuietly("");
        SetCurrent(null);
        Messages.Clear();
        Conversations.Clear();
        SetSelectedConversation(null);
        _host.WhatsAppCleared();
    }

    public async Task SendReplyAsync()
    {
        if (_isSendingReply || _current == null || string.IsNullOrWhiteSpace(ReplyText)) return;
        var target = _current;
        string jid = target.FromJid, device = target.DeviceId;
        string sentText = ReplyText.Trim();
        SetSendError("");
        IsSendingReply = true;
        _drafts.Clear(device, jid);
        SetReplyTextQuietly("");
        _replyGraceJid = jid;
        _replyGraceDeviceId = device;
        _replyGraceDeadlineUtc = DateTimeOffset.UtcNow + WhatsAppReplyGracePolicy.DefaultGraceDuration;

        bool success = false;
        try
        {
            success = await _client.SendReplyAsync(jid, sentText, device);
        }
        finally
        {
            IsSendingReply = false;
        }

        if (success)
        {
            await MarkChatReadAsync(jid, device);
            var sent = new WhatsAppNotification
            {
                IsFromMe = true,
                Sender = "You",
                SenderName = "You",
                Message = sentText,
                FromJid = jid,
                DeviceId = device,
                AccountName = target.AccountName,
                Timestamp = DateTime.Now,
                IsGroup = target.IsGroup,
                GroupName = target.GroupName,
            };
            Messages.Insert(0, sent);
            while (Messages.Count > 15) Messages.RemoveAt(Messages.Count - 1);
            Conversations.FirstOrDefault(c => GowaAccountPolicy.AppliesTo(c.DeviceId, device) && GowaAccountPolicy.SameChat(c.ChatJid, jid))?.Messages.Add(sent);
            _replyGraceDeadlineUtc = DateTimeOffset.UtcNow + WhatsAppReplyGracePolicy.DefaultGraceDuration;
            _replyGraceTimer ??= CreateReplyGraceTimer();
            _replyGraceTimer.Start();
            OnPropertyChanged(nameof(IsReplyGraceActive));
            OnPropertyChanged(nameof(SentStatusText));
            ReplySent?.Invoke();
        }
        else
        {
            // Not sent: the text goes back to its own chat's draft, and into the box only while that chat is still shown.
            ClearReplyGrace();
            _drafts.Set(device, jid, sentText);
            if (_current != null && IsChat(_current, jid, device) && string.IsNullOrWhiteSpace(ReplyText))
                ReplyText = sentText;
            SetSendError("Could not send reply — check WhatsApp connection.");
        }
    }

    public async Task SendQuickReactionAsync(string emoji)
    {
        if (_isSendingReply || _current == null) return;
        string jid = _current.FromJid, device = _current.DeviceId;
        SetSendError("");
        IsSendingReply = true;
        bool sent = false;
        try
        {
            sent = await _client.SendReplyAsync(jid, emoji, device);
        }
        finally
        {
            IsSendingReply = false;
        }

        if (sent)
        {
            await MarkChatReadAsync(jid, device);
            _drafts.Clear(device, jid);
            PurgeChat(jid, device);
        }
        else
        {
            SetSendError("Could not send reaction — check WhatsApp connection.");
        }
    }

    /// <summary>The reply box gained or lost focus, or the pointer entered or left the card; either keeps the "Sent" grace open.</summary>
    public void SetReplyInteraction(bool? focused = null, bool? hovered = null)
    {
        if (focused.HasValue) _isReplyFocused = focused.Value;
        if (hovered.HasValue) _isCardHovered = hovered.Value;
        if (IsReplyGraceActive) _replyGraceDeadlineUtc = DateTimeOffset.UtcNow + WhatsAppReplyGracePolicy.DefaultGraceDuration;
    }

    /// <summary>Puts the shown group on the notify list, so it keeps notifying while only listed groups do.</summary>
    public void AllowCurrentGroup()
    {
        if (_current is not { IsGroup: true } current || string.IsNullOrWhiteSpace(current.FromJid)) return;
        string key = _client.MuteKeyFor(current.FromJid, current.DeviceId);
        if (!_host.Settings.WhatsAppAllowedGroups.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            _client.AddAllowedGroup(key);
            _host.UpdateSettings(x =>
            {
                x.WhatsAppAllowedGroups.Add(key);
                x.WhatsAppChatNames[current.FromJid] = !string.IsNullOrWhiteSpace(current.GroupName) ? current.GroupName : current.SenderName;
            });
        }
        OnPropertyChanged(nameof(CanAllowCurrentGroup));
    }

    /// <summary>Mutes the shown chat (on its own account when several are linked) and removes it and its draft from the card.</summary>
    public void MuteCurrentChat()
    {
        if (_current is not { } current || string.IsNullOrWhiteSpace(current.FromJid)) return;
        string chatJid = current.FromJid, device = current.DeviceId;

        string muteKey = _client.MuteKeyFor(chatJid, device);
        if (!_host.Settings.MutedWhatsAppChatJids.Contains(muteKey, StringComparer.OrdinalIgnoreCase))
        {
            _client.AddMutedChat(muteKey);
            _host.UpdateSettings(x =>
            {
                x.MutedWhatsAppChatJids.Add(muteKey);
                x.WhatsAppChatNames[chatJid] = current.IsGroup && !string.IsNullOrWhiteSpace(current.GroupName) ? current.GroupName : current.SenderName;
            });
        }

        // The muted chat's draft is dropped, not carried to the next chat.
        _drafts.Clear(device, chatJid);
        SetReplyTextQuietly("");
        for (int i = Conversations.Count - 1; i >= 0; i--)
            if (string.Equals(Conversations[i].ChatJid, chatJid, StringComparison.OrdinalIgnoreCase) && GowaAccountPolicy.AppliesTo(Conversations[i].DeviceId, device))
                Conversations.RemoveAt(i);
        RemoveMessages(m => string.Equals(m.FromJid, chatJid, StringComparison.OrdinalIgnoreCase) && GowaAccountPolicy.AppliesTo(m.DeviceId, device));

        if (Messages.Count == 0) Dismiss();
        else RetargetIfGone();
    }

    public void OpenDashboard() => _client.OpenDashboard();

    /// <summary>Opens the WhatsApp desktop app when it registered its protocol, otherwise WhatsApp Web.</summary>
    public void LaunchApp()
    {
        if (ShellLauncher.HasProtocolHandler("whatsapp") && ShellLauncher.OpenUri("whatsapp:")) return;
        ShellLauncher.OpenUri("https://web.whatsapp.com");
    }

    // ───────────── Reply target and drafts ─────────────

    // The one way the reply target changes: the box's text is stored as the current chat's draft, and the next chat's own
    // draft (or nothing) is loaded, so a draft never follows the box to another chat.
    private void SwitchTarget(WhatsAppNotification? next)
    {
        SetSendError("");
        if (_current != null && !_loadingDraft) _drafts.Set(_current.DeviceId, _current.FromJid, _replyText);
        SetCurrent(next);
        if (next != null)
        {
            var conv = Conversations.FirstOrDefault(c => GowaAccountPolicy.AppliesTo(c.DeviceId, next.DeviceId) && GowaAccountPolicy.SameChat(c.ChatJid, next.FromJid));
            if (conv != null) SetSelectedConversation(conv);
        }
        SetReplyTextQuietly(next == null ? "" : _drafts.Get(next.DeviceId, next.FromJid));
    }

    // After messages were removed: a chat still on the card stays shown; a removed one gives way to the newest message, and a
    // removed conversation selection moves to the first one left.
    private void RetargetIfGone()
    {
        if (_selectedConversation != null && !Conversations.Contains(_selectedConversation))
            SetSelectedConversation(Conversations.FirstOrDefault());
        if (Messages.Count > 0 && (_current == null || !Messages.Contains(_current)))
            SwitchTarget(Messages[0]);
    }

    private void SetCurrent(WhatsAppNotification? value)
    {
        _current = value;
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(HasCurrent));
        OnPropertyChanged(nameof(CanAllowCurrentGroup));
        OnPropertyChanged(nameof(ReplyHint));
        _host.WhatsAppCurrentChanged(value != null);
    }

    private void SetSelectedConversation(WhatsAppConversation? value)
    {
        if (ReferenceEquals(_selectedConversation, value)) return;
        _selectedConversation = value;
        OnPropertyChanged(nameof(SelectedConversation));
    }

    private void SetReplyTextQuietly(string text)
    {
        _loadingDraft = true;
        try { ReplyText = text; }
        finally { _loadingDraft = false; }
    }

    // ───────────── Reply grace ─────────────

    private void ClearReplyGrace()
    {
        _replyGraceTimer?.Stop();
        if (!IsReplyGraceActive) return;
        _replyGraceJid = null;
        _replyGraceDeviceId = null;
        OnPropertyChanged(nameof(IsReplyGraceActive));
        OnPropertyChanged(nameof(SentStatusText));
    }

    private void TickReplyGrace()
    {
        if (!IsReplyGraceActive)
        {
            _replyGraceTimer?.Stop();
            return;
        }
        if (!string.IsNullOrWhiteSpace(ReplyText) || _isReplyFocused || _isCardHovered)
        {
            _replyGraceDeadlineUtc = DateTimeOffset.UtcNow + WhatsAppReplyGracePolicy.DefaultGraceDuration;
            return;
        }
        if (!WhatsAppReplyGracePolicy.ShouldAutoDismissNow(true, DateTimeOffset.UtcNow, _replyGraceDeadlineUtc, false, false, false)) return;

        string? jid = _replyGraceJid;
        string? device = _replyGraceDeviceId;
        ClearReplyGrace();
        if (!string.IsNullOrEmpty(jid)) PurgeChat(jid, device ?? "");
    }

    private DispatcherTimer CreateReplyGraceTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        t.Tick += (_, _) => TickReplyGrace();
        return t;
    }

    // An answered chat leaves the card; a chat the user moved to during the grace stays shown.
    private void PurgeChat(string chatJid, string deviceId)
    {
        RemoveMessages(m => IsChat(m, chatJid, deviceId));
        for (int i = Conversations.Count - 1; i >= 0; i--)
            if (GowaAccountPolicy.AppliesTo(Conversations[i].DeviceId, deviceId) && GowaAccountPolicy.SameChat(Conversations[i].ChatJid, chatJid))
                Conversations.RemoveAt(i);

        if (Messages.Count == 0) Dismiss();
        else RetargetIfGone();
    }

    // ───────────── Helpers ─────────────

    private static bool IsChat(WhatsAppNotification m, string chatJid, string deviceId) =>
        GowaAccountPolicy.AppliesTo(m.DeviceId, deviceId) && GowaAccountPolicy.SameChat(m.FromJid, chatJid);

    private void RemoveMessages(Func<WhatsAppNotification, bool> match)
    {
        for (int i = Messages.Count - 1; i >= 0; i--)
            if (match(Messages[i])) Messages.RemoveAt(i);
    }

    // After you answer a chat it counts as read: tell WhatsApp, so the phone and the other docks clear it too.
    private async Task MarkChatReadAsync(string jid, string device)
    {
        var ids = WhatsAppReadIds.Pick(Messages.Select(m => (m.RemoteId, m.FromJid, m.DeviceId)).ToList(), jid, device);
        if (ids.Count > 0) await _client.MarkChatReadAsync(jid, ids, device);
    }

    private async Task LoadGroupHistoryAsync(WhatsAppConversation conv, string chatJid, string deviceId)
    {
        try
        {
            var history = await _client.FetchRecentChatHistoryAsync(chatJid, 10, deviceId).ConfigureAwait(false);
            if (history is not { Count: > 0 }) return;
            await _dispatcher.InvokeAsync(() =>
            {
                // Older messages the conversation does not have yet.
                var existing = new HashSet<string>(conv.Messages.Select(m => m.RemoteId).Where(id => !string.IsNullOrEmpty(id)));
                foreach (var message in history)
                {
                    if (string.IsNullOrEmpty(message.RemoteId) || existing.Add(message.RemoteId))
                        conv.Messages.Add(message);
                }
            });
        }
        catch (Exception ex) { AppLog.Warn("ViewModel", ex); }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
