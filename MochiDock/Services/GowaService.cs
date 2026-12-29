using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using MochiDock.Models;

namespace MochiDock.Services;

public class GowaService : IWhatsAppClient
{
    private Process? _gowaProcess;
    private HttpListener? _httpListener;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _downloadCts;
    private readonly object _downloadGate = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(4) };
    // Message ids are remembered per account: a message between two of your own accounts has the same id on both sides,
    // and the incoming copy must not be dropped because the outgoing copy was seen first.
    private readonly HashSet<string> _seenMessageIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _seenMessageOrder = new();
    private readonly object _seenGate = new();
    private const int MaxSeenMessageIds = 4096;
    private const int MaxWebhookBodyBytes = 256 * 1024;
    private static readonly byte[] s_okResponseBytes = "{\"status\":\"ok\"}"u8.ToArray();
    private readonly SemaphoreSlim _webhookConcurrency = new(16, 16);
    // Phone number (or LID) -> display name, learned from senders and from the contact list, to name "@number" mentions.
    private readonly ConcurrentDictionary<string, string> _knownNames = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _contactsLoadedUtc = DateTime.MinValue;
    private readonly HashSet<string> _archivedChatJids = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _groupNamesCache = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastMetadataRefreshUtc = DateTime.MinValue;
    private DateTime _serviceStartedUtc = DateTime.UtcNow;
    private volatile string? _authHeader;
    private volatile System.Net.Http.Headers.AuthenticationHeaderValue? _authHeaderValue;
    // The local engine's login and webhook token: new at every start, in memory only.
    private volatile string _localPassword = MochiDock.Core.GowaLocalEngine.NewSecret();
    private volatile string _localWebhookToken = MochiDock.Core.GowaLocalEngine.NewSecret();
    private int _failedChecks;
    private string _lastDevicesBody = "";
    private IReadOnlyList<MochiDock.Core.GowaAccount> _accounts = Array.Empty<MochiDock.Core.GowaAccount>();
    private readonly Dictionary<string, DateTime> _lastSyncByDevice = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seededDevices = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _pollStartedUtc = DateTime.UtcNow;
    // Chats whose messages could not be read, by account and chat: read again from the same point at every poll until it works.
    private sealed record FailedChatFetch(string Device, string ChatJid, string ChatName, DateTime SinceUtc, DateTime FirstFailedUtc);
    private readonly Dictionary<string, FailedChatFetch> _failedChatFetches = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan FailedChatRetryFor = TimeSpan.FromMinutes(10);
    private const int ChatPage = 12, MaxChatPage = 100, MessagePage = 5, MaxMessagePage = 100;

    /// <summary>Every WhatsApp account (GOWA device) the server reports; kept while the server is briefly unreachable.</summary>
    public IReadOnlyList<MochiDock.Core.GowaAccount> Accounts => _accounts;
    public event Action? AccountsChanged;

    /// <summary>Why the server is not usable right now ("login rejected", "unreachable", ...), empty while connected.</summary>
    public string ConnectionProblem { get; private set; } = "";

    public bool UseRemoteServer { get; set; }
    public string RemoteServerUrl { get; set; } = ""; // empty: the local engine is used (see ActiveBaseUrl)
    public int GowaPort { get; set; } = 3099;
    public int WebhookPort { get; set; } = 47823;
    public string RemoteWebhookToken { get; private set; } = "";
    public bool IgnoreArchivedChats { get; set; } = true;
    public bool MuteAllWhatsAppGroups { get; set; }
    public bool OnlyNotifyListedGroups { get; set; }
    public bool OnlyNotifyListedPeople { get; set; }
    public HashSet<string> AllowedWhatsAppGroups { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> MutedWhatsAppChatJids { get; } = new(StringComparer.OrdinalIgnoreCase);

    public event Action<WhatsAppNotification>? MessageReceived;
    /// <summary>A chat was read or answered: chat JID, the read message ids (null = the whole chat) and the account (device id) it happened on.</summary>
    public event Action<string, List<string>?, string>? MessageReadOrDismissed;

    public string ActiveBaseUrl
    {
        get
        {
            if (UseRemoteServer && !string.IsNullOrWhiteSpace(RemoteServerUrl))
            {
                string url = RemoteServerUrl.Trim().TrimEnd('/');
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "http://" + url;
                }
                return url;
            }
            return $"http://127.0.0.1:{GowaPort}";
        }
    }

    /// <summary>The page that links a phone. For the local engine it carries the login, so do not log it.</summary>
    public string DashboardUrl => UseRemoteServer ? $"{ActiveBaseUrl}/" : MochiDock.Core.GowaLocalEngine.DashboardUrl(GowaPort, _localPassword);

    /// <summary>The local engine's command line (with its secrets) and the webhook address in it.</summary>
    internal string LocalEngineArguments => MochiDock.Core.GowaLocalEngine.Arguments(GowaPort, WebhookPort, _localPassword, _localWebhookToken);
    internal string LocalWebhookUrl => MochiDock.Core.GowaLocalEngine.WebhookUrl(WebhookPort, _localWebhookToken);
    public string ConnectedDeviceName { get; private set; } = "";
    public string ConnectedDeviceId { get; private set; } = "";
    public bool IsHealthy => _isApiConnected || (!UseRemoteServer && _gowaProcess is { HasExited: false } && _httpListener?.IsListening == true);
    private bool _isApiConnected;

    /// <summary>False until the user turns WhatsApp on; while false the service runs nothing.</summary>
    public bool Enabled { get; private set; }

    /// <summary>A new random token for the webhook URL a shared GOWA server calls.</summary>
    public static string NewWebhookToken() => MochiDock.Core.GowaLocalEngine.NewSecret();

    public void ConfigureFromSettings(AppSettings settings)
    {
        Enabled = settings.EnableWhatsApp;
        UseRemoteServer = string.Equals(settings.GowaMode, "Remote", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(settings.RemoteGowaUrl))
        {
            RemoteServerUrl = settings.RemoteGowaUrl.Trim();
        }
        if (settings.GowaPort > 0)
        {
            GowaPort = settings.GowaPort;
        }
        if (settings.WebhookPort > 0)
        {
            WebhookPort = settings.WebhookPort;
        }
        // SettingsService.Load gives every settings file a token and saves it. A settings object that has none (an import, a test)
        // gets one in memory only: this service never writes settings itself, the owner of the object does.
        if (string.IsNullOrWhiteSpace(settings.RemoteWebhookToken))
            settings.RemoteWebhookToken = NewWebhookToken();
        RemoteWebhookToken = settings.RemoteWebhookToken;
        ApplyAuth();
        IgnoreArchivedChats = settings.IgnoreArchivedChats;
        _accountAliases = new Dictionary<string, string>(settings.WhatsAppAccountAliases ?? new());   // a copy: settings may change on another thread
        MuteAllWhatsAppGroups = settings.MuteAllWhatsAppGroups;
        OnlyNotifyListedGroups = settings.WhatsAppOnlyListedGroups;
        OnlyNotifyListedPeople = settings.WhatsAppOnlyListedPeople;
        lock (AllowedWhatsAppGroups)
        {
            AllowedWhatsAppGroups.Clear();
            foreach (var g in settings.WhatsAppAllowedGroups ?? new()) if (!string.IsNullOrWhiteSpace(g)) AllowedWhatsAppGroups.Add(g.Trim());
        }
        lock (MutedWhatsAppChatJids)
        {
            MutedWhatsAppChatJids.Clear();
            if (settings.MutedWhatsAppChatJids != null)
            {
                foreach (var j in settings.MutedWhatsAppChatJids)
                {
                    if (!string.IsNullOrWhiteSpace(j)) MutedWhatsAppChatJids.Add(j.Trim());
                }
            }
        }
    }

    private string? CurrentAuthHeader(bool remote)
    {
        if (!remote) return MochiDock.Core.GowaRemotePolicy.BasicAuthHeader(MochiDock.Core.GowaLocalEngine.User, _localPassword);
        var credentials = GowaCredentialStore.Load();
        return credentials is { } c ? MochiDock.Core.GowaRemotePolicy.BasicAuthHeader(c.User, c.Password) : null;
    }

    /// <summary>True when the saved server credentials differ from the ones this service is using (they live outside the settings file).</summary>
    public bool RemoteCredentialsChanged => UseRemoteServer && !string.Equals(CurrentAuthHeader(remote: true), _authHeader, StringComparison.Ordinal);

    // A shared GOWA server has the login the user saved; the local engine has the one it was started with (see GowaLocalEngine).
    private void ApplyAuth()
    {
        var header = CurrentAuthHeader(UseRemoteServer);
        _authHeader = header;
        _authHeaderValue = header == null
            ? null
            : System.Net.Http.Headers.AuthenticationHeaderValue.Parse(header);
    }

    internal bool TryMarkSeen(string key)
    {
        lock (_seenGate)
        {
            if (!_seenMessageIds.Add(key)) return false;
            _seenMessageOrder.Enqueue(key);
            while (_seenMessageOrder.Count > MaxSeenMessageIds)
            {
                _seenMessageIds.Remove(_seenMessageOrder.Dequeue());
            }
            return true;
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string url)
    {
        var req = new HttpRequestMessage(method, url);
        if (_authHeaderValue is { } auth) req.Headers.Authorization = auth;
        return req;
    }

    public async Task<bool> CheckConnectionAsync()
    {
        if (!Enabled) { _isApiConnected = false; ConnectionProblem = ""; return false; }
        ConnectionProblem = "";
        try
        {
            // GET /devices lists every account and needs no device id. /app/devices refuses to answer without one once
            // more than one account is linked (DEVICE_ID_REQUIRED), so it is only the fallback for older servers.
            using var listReq = CreateRequest(HttpMethod.Get, $"{ActiveBaseUrl}/devices");
            using var list = await _httpClient.SendAsync(listReq);
            if (list.IsSuccessStatusCode)
            {
                var listBody = await list.Content.ReadAsStringAsync();
                using var listDoc = JsonDocument.Parse(listBody);
                if (listDoc.RootElement.TryGetProperty("results", out var listResults))
                {
                    var linked = MochiDock.Core.GowaAccountPolicy.ParseAccounts(listResults);
                    if (listBody != _lastDevicesBody) { _lastDevicesBody = listBody; Log($"[Accounts] /devices returned {linked.Count} account(s)."); }
                    if (linked.Count > 0) return UseAccounts(linked);
                    ConnectionProblem = "no WhatsApp device linked";
                    SetAccounts(linked);
                    _isApiConnected = false;
                    ConnectedDeviceName = "";
                    return false;
                }
            }

            using var resReq = CreateRequest(HttpMethod.Get, $"{ActiveBaseUrl}/app/devices");
            using var res = await _httpClient.SendAsync(resReq);
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                ConnectionProblem = "login rejected";
            }
            else if (!res.IsSuccessStatusCode)
            {
                ConnectionProblem = $"server answered {(int)res.StatusCode}";
            }
            else
            {
                var content = await res.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("results", out var results) &&
                    results.ValueKind == JsonValueKind.Array &&
                    results.GetArrayLength() > 0)
                {
                    var accounts = MochiDock.Core.GowaAccountPolicy.ParseAccounts(results);
                    if (content != _lastDevicesBody) { _lastDevicesBody = content; Log($"[Accounts] /app/devices returned {accounts.Count} account(s)."); }
                    if (accounts.Count == 0) { ConnectionProblem = "no WhatsApp device linked"; SetAccounts(accounts); _isApiConnected = false; return false; }
                    return UseAccounts(accounts);
                }
                ConnectionProblem = "no WhatsApp device linked";
                SetAccounts(Array.Empty<MochiDock.Core.GowaAccount>());
            }
        }
        catch (System.Exception logEx)
        {
            ConnectionProblem = "unreachable";
            MochiDock.Services.AppLog.Warn("Gowa", logEx);
        }

        _isApiConnected = false;
        ConnectedDeviceName = "";
        return false;
    }

    // Adopts a non-empty account list: the first account stays the primary one for calls that are not tied to a message.
    private bool UseAccounts(IReadOnlyList<MochiDock.Core.GowaAccount> accounts)
    {
        SetAccounts(accounts);
        ConnectedDeviceId = accounts[0].DeviceId;
        ConnectedDeviceName = string.Join(", ", accounts.Select(AccountLabel));
        _isApiConnected = true;

        // Trigger periodic metadata refresh if due
        if ((DateTime.UtcNow - _lastMetadataRefreshUtc).TotalMinutes > 5)
        {
            _lastMetadataRefreshUtc = DateTime.UtcNow;
            _ = Task.Run(RefreshMetadataAsync);
        }
        return true;
    }

    private void SetAccounts(IReadOnlyList<MochiDock.Core.GowaAccount> accounts)
    {
        var old = _accounts;
        bool changed = old.Count != accounts.Count || !old.Zip(accounts).All(p => p.First == p.Second);
        _accounts = accounts;
        if (changed) AccountsChanged?.Invoke();
    }

    // Short names the user gave the accounts (Settings > WhatsApp), by device id. Replaced as a whole on every settings change.
    private IReadOnlyDictionary<string, string> _accountAliases = new Dictionary<string, string>();

    /// <summary>Every linked account: its device id and its own label (without the user's alias), for the alias boxes in Settings.</summary>
    public IReadOnlyList<(string DeviceId, string OwnLabel)> LinkedAccounts =>
        _accounts.Where(a => !string.IsNullOrWhiteSpace(a.DeviceId)).Select(a => (a.DeviceId, OwnLabel(a))).ToList();

    // The alias when the user gave one, else the account's own label.
    private string AccountLabel(MochiDock.Core.GowaAccount account) =>
        MochiDock.Core.WhatsAppAccountAlias.Label(_accountAliases, account.DeviceId, OwnLabel(account));

    private string OwnLabel(MochiDock.Core.GowaAccount account)
    {
        bool nameIsUnique = !string.IsNullOrWhiteSpace(account.Name) &&
                            _accounts.Count(a => string.Equals(a.Name, account.Name, StringComparison.OrdinalIgnoreCase)) <= 1;
        if (nameIsUnique) return account.Name;
        // Same display name on several accounts (common when one person owns them): the device id is the clearer label.
        if (!string.IsNullOrWhiteSpace(account.DeviceId) && !MochiDock.Core.MentionResolver.NumberOf(account.DeviceId).Any()) return account.DeviceId;
        return !string.IsNullOrWhiteSpace(account.Jid) ? FormatPhoneNumber(account.Jid) : account.Name;
    }

    /// <summary>The display name of the account behind <paramref name="deviceId"/>, or "" when it is unknown.</summary>
    public string AccountNameFor(string? deviceId)
    {
        var account = MochiDock.Core.GowaAccountPolicy.Find(_accounts, deviceId);
        return account == null ? "" : AccountLabel(account);
    }

    // The device id to use for a message or event: the matching account's own id, else the id given, else the primary account.
    private string ResolveDevice(string? deviceId)
    {
        var account = MochiDock.Core.GowaAccountPolicy.Find(_accounts, deviceId);
        if (account != null) return account.DeviceId;
        return string.IsNullOrEmpty(deviceId) ? ConnectedDeviceId : deviceId;
    }

    private IEnumerable<string> DeviceIds() =>
        _accounts.Count > 0 ? _accounts.Select(a => a.DeviceId).ToList() : new List<string> { ConnectedDeviceId };

    private string ArchivedKey(string deviceId, string chatJid) => ResolveDevice(deviceId) + "|" + chatJid;

    // A request scoped to one account (device_id query and X-Device-Id header); no scope when the server reports no device id.
    private HttpRequestMessage DeviceRequest(HttpMethod method, string path, string? deviceId)
    {
        string device = ResolveDevice(deviceId);
        string url = ActiveBaseUrl + path;
        if (!string.IsNullOrEmpty(device)) url += (path.Contains('?') ? "&" : "?") + "device_id=" + Uri.EscapeDataString(device);
        var req = CreateRequest(method, url);
        if (!string.IsNullOrEmpty(device)) req.Headers.TryAddWithoutValidation("X-Device-Id", device);
        return req;
    }

    // Routine activity goes to the log as information; only real problems count as issues.
    private static void Log(string msg) => AppLog.Info("Gowa", msg);
    private static void LogProblem(string msg) => AppLog.Warn("Gowa", msg);

    public bool IsChatMuted(string chatJid, bool isGroup, string? deviceId = null)
    {
        if (string.IsNullOrWhiteSpace(chatJid)) return false;
        if (isGroup && MuteAllWhatsAppGroups) return true;
        lock (AllowedWhatsAppGroups)
            if (MochiDock.Core.GowaAccountPolicy.IsHiddenByAllowList(OnlyNotifyListedGroups, OnlyNotifyListedPeople, AllowedWhatsAppGroups, chatJid, deviceId, isGroup)) return true;
        lock (MutedWhatsAppChatJids) return MochiDock.Core.GowaAccountPolicy.IsMuted(MutedWhatsAppChatJids, chatJid, deviceId);
    }

    /// <summary>True when a person you silenced wrote in a group (the sender, not the chat). Only the muted list counts here, never the notify list.</summary>
    private bool IsSenderMuted(string senderJid, string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(senderJid)) return false;
        lock (MutedWhatsAppChatJids) return MochiDock.Core.GowaAccountPolicy.IsMuted(MutedWhatsAppChatJids, senderJid, deviceId);
    }

    /// <summary>The chats of every linked account for the settings picker (newest first); accounts the server cannot answer for are skipped.</summary>
    public async Task<IReadOnlyList<MochiDock.Core.WhatsAppChatEntry>> FetchChatListAsync(CancellationToken token = default)
    {
        var all = new List<MochiDock.Core.WhatsAppChatEntry>();
        var devices = _accounts.Count > 0 ? _accounts.Select(a => a.DeviceId).ToList() : new List<string> { ConnectedDeviceId };
        foreach (var deviceId in devices)
        {
            try
            {
                string device = ResolveDevice(deviceId);
                using var req = DeviceRequest(HttpMethod.Get, "/chats?limit=300", device);
                using var res = await _httpClient.SendAsync(req, token).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode) continue;
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(token).ConfigureAwait(false));
                all.AddRange(MochiDock.Core.WhatsAppChatList.Parse(doc.RootElement, device, AccountNameFor(device)));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { MochiDock.Services.AppLog.Warn("Gowa", ex); }
        }
        return all;
    }

    /// <summary>Adds a muted-list entry to the running service so the mute works without a restart.</summary>
    public void AddMutedChat(string entry)
    {
        if (string.IsNullOrWhiteSpace(entry)) return;
        lock (MutedWhatsAppChatJids) MutedWhatsAppChatJids.Add(entry.Trim());
    }

    /// <summary>Adds a group to the notify list of the running service.</summary>
    public void AddAllowedGroup(string entry)
    {
        if (string.IsNullOrWhiteSpace(entry)) return;
        lock (AllowedWhatsAppGroups) AllowedWhatsAppGroups.Add(entry.Trim());
    }

    /// <summary>The muted-list entry that mutes <paramref name="chatJid"/> for the account behind <paramref name="deviceId"/>.</summary>
    public string MuteKeyFor(string chatJid, string? deviceId) =>
        MochiDock.Core.GowaAccountPolicy.MuteKey(deviceId, chatJid, _accounts.Count);

    public async Task<List<WhatsAppNotification>> FetchRecentChatHistoryAsync(string chatJid, int limit = 10, string deviceId = "")
    {
        var list = new List<WhatsAppNotification>();
        string device = ResolveDevice(deviceId);
        try
        {
            using var req = DeviceRequest(HttpMethod.Get, $"/chat/{Uri.EscapeDataString(chatJid)}/messages?limit={limit}", device);

            using var res = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return list;

            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results) ||
                !results.TryGetProperty("data", out var dataArr) ||
                dataArr.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            bool isGroup = chatJid.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase);
            string groupName = "";
            if (isGroup)
            {
                groupName = await ResolveGroupNameAsync(chatJid, device).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(groupName)) groupName = "Group";
            }

            var items = new List<JsonElement>();
            foreach (var item in dataArr.EnumerateArray())
            {
                items.Add(item.Clone());
            }
            items.Reverse(); // Chronological order

            foreach (var msg in items)
            {
                string id = msg.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                string content = msg.TryGetProperty("content", out var cProp) ? cProp.GetString() ?? "" : "";
                string senderDisplay = msg.TryGetProperty("sender_display_name", out var sProp) ? sProp.GetString() ?? "" : "";
                string participantJid = msg.TryGetProperty("sender", out var sndProp) ? sndProp.GetString() ?? "" : "";
                string tsStr = msg.TryGetProperty("timestamp", out var tsProp) ? tsProp.GetString() ?? "" : "";
                bool isFromMe = msg.TryGetProperty("is_from_me", out var fmProp) && fmProp.GetBoolean();

                if (!DateTime.TryParse(tsStr, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var msgUtc))
                {
                    msgUtc = DateTime.UtcNow;
                }

                if (string.IsNullOrWhiteSpace(content)) continue;
                if (!isFromMe) RememberName(participantJid, senderDisplay);
                content = await NameMentionsAsync(content).ConfigureAwait(false);

                string senderName;
                string sender;

                if (isFromMe)
                {
                    senderName = "You";
                    sender = isGroup ? $"{groupName}: You" : "You";
                }
                else if (isGroup)
                {
                    senderName = !string.IsNullOrWhiteSpace(senderDisplay) ? senderDisplay : FormatPhoneNumber(participantJid);
                    sender = $"{groupName}: {senderName}";
                }
                else
                {
                    senderName = !string.IsNullOrWhiteSpace(senderDisplay) ? senderDisplay : FormatPhoneNumber(chatJid);
                    sender = senderName;
                }

                list.Add(new WhatsAppNotification
                {
                    RemoteId = id,
                    Sender = sender,
                    Message = content,
                    FromJid = chatJid,
                    DeviceId = device,
                    AccountName = AccountNameFor(device),
                    IsGroup = isGroup,
                    GroupName = groupName,
                    SenderName = senderName,
                    ParticipantJid = participantJid,
                    Timestamp = msgUtc.ToLocalTime()
                });
            }
        }
        catch (Exception ex)
        {
            LogProblem($"Error fetching recent history for {chatJid}: {ex.Message}");
        }

        return list;
    }

    private void RememberName(string? jid, string? name)
    {
        string number = MochiDock.Core.MentionResolver.NumberOf(jid);
        if (number.Length == 0 || string.IsNullOrWhiteSpace(name)) return;
        string clean = name.Trim();
        if (MochiDock.Core.MentionResolver.NumberOf(clean).Length > 0 || clean.StartsWith('+')) return; // a number is not a name
        _knownNames[number] = clean;
    }

    /// <summary>Replaces "@number" mentions with the saved or known name. Loads the contact list at most every 10 minutes when a number is unknown.</summary>
    private async Task<string> NameMentionsAsync(string text)
    {
        if (!MochiDock.Core.MentionResolver.HasMention(text)) return text;
        string Lookup(string n) => _knownNames.TryGetValue(n, out var name) ? name : "";
        string result = MochiDock.Core.MentionResolver.Replace(text, Lookup);
        if (MochiDock.Core.MentionResolver.HasMention(result) && DateTime.UtcNow - _contactsLoadedUtc > TimeSpan.FromMinutes(10))
        {
            await LoadContactsAsync().ConfigureAwait(false);
            result = MochiDock.Core.MentionResolver.Replace(text, Lookup);
        }
        return result;
    }

    private async Task LoadContactsAsync()
    {
        _contactsLoadedUtc = DateTime.UtcNow;
        foreach (var device in DeviceIds()) await LoadContactsForAsync(device).ConfigureAwait(false);
    }

    private async Task LoadContactsForAsync(string deviceId)
    {
        try
        {
            using var req = DeviceRequest(HttpMethod.Get, "/user/my/contacts", deviceId);
            using var res = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("results", out var results) || !results.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return;
            foreach (var contact in data.EnumerateArray())
            {
                string jid = contact.TryGetProperty("jid", out var j) ? j.GetString() ?? "" : "";
                string name = contact.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(name) && contact.TryGetProperty("full_name", out var fn)) name = fn.GetString() ?? "";
                if (string.IsNullOrWhiteSpace(name) && contact.TryGetProperty("push_name", out var pn)) name = pn.GetString() ?? "";
                RememberName(jid, name);
            }
        }
        catch (Exception ex) { MochiDock.Services.AppLog.Warn("Gowa", ex); }
    }

    public static string FormatPhoneNumber(string raw) => MochiDock.Core.GowaMessageParser.FormatPhoneNumber(raw);

    private async Task DispatchIncomingMessageAsync(
        string remoteId,
        string chatJid,
        string participantJid,
        string device,
        bool isGroup,
        string groupName,
        string? displayName,
        string? fallbackChatName,
        string phoneFallbackJid,
        string rawMessageText,
        DateTime timestampLocal,
        string rememberJid,
        string rememberDisplayName,
        string logPrefix)
    {
        RememberName(rememberJid, rememberDisplayName);
        string messageText = await NameMentionsAsync(rawMessageText).ConfigureAwait(false);
        var (resolvedGroupName, sender, senderName) = MochiDock.Core.GowaMessageParser.FormatSender(
            isGroup, groupName, displayName, fallbackChatName, phoneFallbackJid);

        Log($"{logPrefix}Incoming WhatsApp message (group={isGroup}, len={messageText.Length}).");
        MessageReceived?.Invoke(new WhatsAppNotification
        {
            RemoteId = remoteId,
            Sender = sender,
            Message = messageText,
            FromJid = chatJid,
            DeviceId = device,
            AccountName = AccountNameFor(device),
            IsGroup = isGroup,
            GroupName = resolvedGroupName,
            SenderName = senderName,
            ParticipantJid = participantJid,
            Timestamp = timestampLocal
        });
    }

    public async Task RefreshMetadataAsync()
    {
        if (!_isApiConnected) return;
        foreach (var device in DeviceIds()) await RefreshMetadataForAsync(device).ConfigureAwait(false);
    }

    private async Task RefreshMetadataForAsync(string deviceId)
    {
        try
        {
            // 1. Fetch group list and cache names
            using var reqGroups = DeviceRequest(HttpMethod.Get, "/user/my/groups", deviceId);

            using var resGroups = await _httpClient.SendAsync(reqGroups).ConfigureAwait(false);
            if (resGroups.IsSuccessStatusCode)
            {
                var content = await resGroups.Content.ReadAsStringAsync().ConfigureAwait(false);
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("results", out var results) &&
                    results.TryGetProperty("data", out var dataArr) &&
                    dataArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in dataArr.EnumerateArray())
                    {
                        string jid = item.TryGetProperty("JID", out var jProp) ? jProp.GetString() ?? "" : "";
                        string name = item.TryGetProperty("Name", out var nProp) ? nProp.GetString() ?? "" : "";
                        if (!string.IsNullOrEmpty(jid) && !string.IsNullOrWhiteSpace(name))
                        {
                            _groupNamesCache[jid] = name.Trim();
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogProblem($"Error refreshing group metadata: {ex.Message}");
        }

        try
        {
            // 2. Fetch recent chats to update archived list
            using var reqChats = DeviceRequest(HttpMethod.Get, "/chats?limit=100", deviceId);

            using var resChats = await _httpClient.SendAsync(reqChats).ConfigureAwait(false);
            if (resChats.IsSuccessStatusCode)
            {
                var content = await resChats.Content.ReadAsStringAsync().ConfigureAwait(false);
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("results", out var results) &&
                    results.TryGetProperty("data", out var dataArr) &&
                    dataArr.ValueKind == JsonValueKind.Array)
                {
                    string prefix = ResolveDevice(deviceId) + "|";
                    lock (_archivedChatJids)
                    {
                        _archivedChatJids.RemoveWhere(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
                        foreach (var chat in dataArr.EnumerateArray())
                        {
                            string jid = chat.TryGetProperty("jid", out var jProp) ? jProp.GetString() ?? "" : "";
                            bool isArchived = chat.TryGetProperty("archived", out var aProp) && aProp.GetBoolean();
                            if (isArchived && !string.IsNullOrEmpty(jid))
                            {
                                _archivedChatJids.Add(ArchivedKey(deviceId, jid));
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogProblem($"Error refreshing archived chats list: {ex.Message}");
        }
    }

    public async Task<string> ResolveGroupNameAsync(string groupJid, string deviceId = "")
    {
        if (string.IsNullOrWhiteSpace(groupJid)) return "";
        if (_groupNamesCache.TryGetValue(groupJid, out var cached) && !string.IsNullOrWhiteSpace(cached))
        {
            return cached;
        }

        try
        {
            using var req = DeviceRequest(HttpMethod.Get, $"/group/info?group_id={Uri.EscapeDataString(groupJid)}", deviceId);

            using var res = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (res.IsSuccessStatusCode)
            {
                var content = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.TryGetProperty("results", out var results))
                {
                    string name = results.TryGetProperty("Name", out var nProp) ? nProp.GetString() ?? "" : "";
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        _groupNamesCache[groupJid] = name.Trim();
                        return name.Trim();
                    }
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }

        return "";
    }

    public bool IsChatArchived(string chatJid, string deviceId = "")
    {
        if (string.IsNullOrWhiteSpace(chatJid)) return false;
        lock (_archivedChatJids)
        {
            return _archivedChatJids.Contains(ArchivedKey(deviceId, chatJid));
        }
    }

    /// <summary>
    /// <see cref="Start"/>, first downloading the local engine when Local WhatsApp is on and none exists yet.
    /// Startup, retry and settings changes go through here, so an enabled user never stays stuck on "not downloaded yet".
    /// A failed download is logged and Start still runs (it reports the missing engine and keeps the webhook listener up).
    /// </summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        if (GowaInstaller.NeedsDownload(Enabled, UseRemoteServer, GowaInstaller.ResolveLocalExecutable() != null))
        {
            Log("Local WhatsApp engine is missing; downloading it...");
            CancellationTokenSource linked;
            lock (_downloadGate)
            {
                _downloadCts?.Cancel();
                _downloadCts?.Dispose();
                _downloadCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                linked = _downloadCts;
            }
            try { await GowaInstaller.EnsureInstalledAsync(ct: linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || linked.IsCancellationRequested) { return; }
            catch (Exception ex) { AppLog.Warn("Gowa", ex); }
            finally
            {
                lock (_downloadGate)
                {
                    if (ReferenceEquals(_downloadCts, linked))
                    {
                        _downloadCts.Dispose();
                        _downloadCts = null;
                    }
                }
            }
        }
        // Start waits on the lifecycle gate and kills/launches processes and touches files: keep that off the caller's (UI) thread.
        await Task.Run(Start, CancellationToken.None).ConfigureAwait(false);
    }

    public void Start()
    {
        _lifecycleGate.Wait();
        try
        {
            StopLocked();
            if (!Enabled) { Log("GowaService is off (WhatsApp is not enabled)."); return; }
            Log($"Starting GowaService (Mode: {(UseRemoteServer ? "Remote" : "Local")}, BaseUrl: {ActiveBaseUrl})...");
            _serviceStartedUtc = DateTime.UtcNow;
            _cts = new CancellationTokenSource();

            // A new password and webhook token for every start, before the engine and the listener that use them.
            _localPassword = MochiDock.Core.GowaLocalEngine.NewSecret();
            _localWebhookToken = MochiDock.Core.GowaLocalEngine.NewSecret();
            ApplyAuth();

            // Remote mode starts no local GOWA process. It still listens for the server's read receipts (message.ack),
            // which is the only way a message read on the phone or another PC clears its notification here.
            if (!UseRemoteServer) StartGowaProcess();
            StartWebhookServer(_cts.Token);

            var loopToken = _cts.Token;
            _ = Task.Run(() => RemoteOrFallbackPollLoopAsync(loopToken));
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public void Stop()
    {
        lock (_downloadGate)
        {
            try { _downloadCts?.Cancel(); } catch { }
        }
        _lifecycleGate.Wait();
        try
        {
            StopLocked();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private void StopLocked()
    {
        Log("Stopping GowaService...");
        var cts = _cts;
        _cts = null;
        try { cts?.Cancel(); } catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }
        finally { try { cts?.Dispose(); } catch { } }

        try
        {
            if (_httpListener != null)
            {
                if (_httpListener.IsListening)
                {
                    _httpListener.Stop();
                }
                _httpListener.Abort();
                _httpListener.Close();
                _httpListener = null;
            }
        }
        catch (Exception ex)
        {
            LogProblem($"Error stopping HttpListener: {ex.Message}");
        }

        try
        {
            if (_gowaProcess != null)
            {
                if (!_gowaProcess.HasExited)
                {
                    _gowaProcess.Kill(true);
                }
                _gowaProcess.Dispose();
            }
            _gowaProcess = null;
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }
    }

    private void StartGowaProcess()
    {
        string? exePath = GowaInstaller.ResolveLocalExecutable();
        if (exePath == null || !File.Exists(exePath))
        {
            ConnectionProblem = "Local WhatsApp engine not downloaded yet.";
            LogProblem("GOWA binary not found locally; enable Local WhatsApp in Settings to download it.");
            return;
        }

        // Stop leftovers of THIS app's own GOWA (for example after a crash) so the configured port is free. GOWA processes
        // that run from another folder (a shared server on this PC, another install) are left alone.
        foreach (var p in Process.GetProcessesByName("windows-amd64"))
        {
            using (p)
            {
                try
                {
                    string? path = p.MainModule?.FileName;
                    if (path != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase))
                        p.Kill(true);
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }
            }
        }

        // Use persistent LocalAppData directory for GOWA session storage so rebuilding/cleaning Publish never logs out
        string persistentWorkDir = Path.Combine(AppDataPaths.Local, "GOWA");
        Directory.CreateDirectory(persistentWorkDir);

        // Migrate existing storages from Publish/GOWA/storages if persistent storages doesn't exist yet
        try
        {
            string oldStorages = Path.Combine(Path.GetDirectoryName(exePath)!, "storages");
            string newStorages = Path.Combine(persistentWorkDir, "storages");
            if (Directory.Exists(oldStorages) && !Directory.Exists(newStorages))
            {
                Directory.CreateDirectory(newStorages);
                foreach (var file in Directory.GetFiles(oldStorages))
                {
                    string dest = Path.Combine(newStorages, Path.GetFileName(file));
                    File.Copy(file, dest, true);
                }
                Log($"Migrated existing GOWA session storage to {newStorages}");
            }
        }
        catch (Exception ex)
        {
            Log($"Storage migration note: {ex.Message}");
        }

        try
        {
            string args = LocalEngineArguments;   // holds the password and token: never logged
            if (DeElevatedProcessLauncher.IsElevated())
            {
                using var launched = DeElevatedProcessLauncher.LaunchDeElevated(exePath, args, persistentWorkDir);
                _gowaProcess = Process.GetProcessById(launched.ProcessId);
            }
            else
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    WorkingDirectory = persistentWorkDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = false,
                    RedirectStandardError = false
                };

                _gowaProcess = Process.Start(psi);
            }
            Log($"GOWA process started successfully on port {GowaPort} (PID: {_gowaProcess?.Id}, WorkDir: {persistentWorkDir})");
        }
        catch (Exception ex)
        {
            LogProblem($"Failed to start GOWA process: {ex.Message}");
        }
    }

    private async Task RemoteOrFallbackPollLoopAsync(CancellationToken token)
    {
        _pollStartedUtc = DateTime.UtcNow.AddSeconds(-5);
        lock (_lastSyncByDevice) { _lastSyncByDevice.Clear(); _seededDevices.Clear(); _failedChatFetches.Clear(); }

        // Initial wait for local process or network
        await Task.Delay(2500, token).ConfigureAwait(false);

        while (!token.IsCancellationRequested)
        {
            try
            {
                await CheckConnectionAsync().ConfigureAwait(false);
                _failedChecks = _isApiConnected ? 0 : _failedChecks + 1;

                if (_isApiConnected)
                {
                    // Every linked account is polled on its own, each with its own "since" time.
                    foreach (var account in _accounts)
                    {
                        try { await PollAccountAsync(account.DeviceId, token).ConfigureAwait(false); }
                        catch (System.Exception logEx) when (logEx is not OperationCanceledException) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }
                    }
                }
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }

            try
            {
                // Back off while the server stays unreachable instead of hammering it every 2.5 seconds.
                int delayMs = _failedChecks >= 4 ? 15000 : (UseRemoteServer ? 2500 : 4000);
                await Task.Delay(delayMs, token).ConfigureAwait(false);
            }
            catch { break; }
        }
    }

    internal async Task PollAccountAsync(string deviceId, CancellationToken token)
    {
        string device = ResolveDevice(deviceId);
        DateTime lastSync;
        bool seeded;
        lock (_lastSyncByDevice)
        {
            lastSync = _lastSyncByDevice.TryGetValue(device, out var stored) ? stored : _pollStartedUtc;
            seeded = _seededDevices.Contains(device);
        }

        var chats = await ReadChatPageAsync(device, ChatPage, token).ConfigureAwait(false);
        if (chats == null) return;
        // Every chat on the page is new (for example after sleep): there may be more behind it.
        if (seeded && chats.Count >= ChatPage && chats.All(c => ReadUtc(c, "last_message_time") > lastSync))
            chats = await ReadChatPageAsync(device, MaxChatPage, token).ConfigureAwait(false);
        if (chats == null) return;

        List<FailedChatFetch> retries;
        lock (_lastSyncByDevice)
            retries = _failedChatFetches.Values.Where(f => string.Equals(f.Device, device, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var retry in retries)
            await FetchChatOrRememberAsync(retry.ChatJid, retry.ChatName, retry.SinceUtc, device, token).ConfigureAwait(false);

        DateTime maxSeenTime = lastSync;
        foreach (var chat in chats)
        {
            string chatJid = chat.TryGetProperty("jid", out var jProp) ? jProp.GetString() ?? "" : "";
            string chatName = chat.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
            bool isArchived = chat.TryGetProperty("archived", out var aProp) && aProp.GetBoolean();
            LogChatFieldsOnce(chat, device);

            if (string.IsNullOrEmpty(chatJid) || chatJid.Equals("status@broadcast", StringComparison.OrdinalIgnoreCase))
                continue;

            lock (_archivedChatJids)
            {
                if (isArchived) _archivedChatJids.Add(ArchivedKey(device, chatJid));
                else _archivedChatJids.Remove(ArchivedKey(device, chatJid));
            }

            if (IgnoreArchivedChats && isArchived)
                continue;

            if (ReadUtc(chat, "last_message_time") is { } lastMsgUtc)
            {
                if (!seeded)
                {
                    if (lastMsgUtc > maxSeenTime) maxSeenTime = lastMsgUtc;
                    continue;
                }

                if (lastMsgUtc > lastSync)
                {
                    if (lastMsgUtc > maxSeenTime) maxSeenTime = lastMsgUtc;
                    if (retries.Any(f => string.Equals(f.ChatJid, chatJid, StringComparison.OrdinalIgnoreCase))) continue;   // read above, from its older point
                    await FetchChatOrRememberAsync(chatJid, chatName, lastSync, device, token).ConfigureAwait(false);
                }
            }
        }

        lock (_lastSyncByDevice)
        {
            _lastSyncByDevice[device] = maxSeenTime;
            _seededDevices.Add(device);
        }
    }

    private static DateTime? ReadUtc(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        DateTime.TryParse(value.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var utc) ? utc : null;

    /// <summary>The newest chats of an account, or null when the server did not answer with a list.</summary>
    private async Task<List<JsonElement>?> ReadChatPageAsync(string device, int limit, CancellationToken token)
    {
        using var req = DeviceRequest(HttpMethod.Get, $"/chats?limit={limit}", device);
        using var res = await _httpClient.SendAsync(req, token).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
        {
            LogProblem($"[Poll] /chats answered HTTP {(int)res.StatusCode}");
            return null;
        }
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        return ReadDataArray(doc.RootElement);
    }

    private static List<JsonElement>? ReadDataArray(JsonElement root) =>
        root.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Object &&
        results.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
            ? data.EnumerateArray().Select(e => e.Clone()).ToList()
            : null;

    /// <summary>
    /// Reads a chat's new messages. The account's "last seen" time moves on for all chats together, so a chat that could not be read
    /// is remembered with its own starting point and tried again at the next polls, for up to <see cref="FailedChatRetryFor"/>.
    /// </summary>
    private async Task FetchChatOrRememberAsync(string chatJid, string chatName, DateTime sinceUtc, string device, CancellationToken token)
    {
        bool read = await FetchAndProcessRecentChatMessagesAsync(chatJid, chatName, sinceUtc, device, token).ConfigureAwait(false);
        string key = device + "|" + chatJid;
        lock (_lastSyncByDevice)
        {
            if (token.IsCancellationRequested) return;
            if (read) { _failedChatFetches.Remove(key); return; }
            var now = DateTime.UtcNow;
            if (!_failedChatFetches.TryGetValue(key, out var known))
                _failedChatFetches[key] = new FailedChatFetch(device, chatJid, chatName, sinceUtc, now);
            else if (now - known.FirstFailedUtc > FailedChatRetryFor)
            {
                _failedChatFetches.Remove(key);
                LogProblem("[Poll] Gave up reading a chat's new messages after repeated failures.");
            }
        }
    }

    // Which fields does the server give for a chat? Logged once per account so we can tell whether WhatsApp's own mute state is available.
    private readonly HashSet<string> _chatFieldsLogged = new(StringComparer.OrdinalIgnoreCase);

    private void LogChatFieldsOnce(JsonElement chat, string device)
    {
        if (chat.ValueKind != JsonValueKind.Object) return;
        lock (_chatFieldsLogged) { if (!_chatFieldsLogged.Add(device ?? "")) return; }
        var names = chat.EnumerateObject().Select(p => p.Name).ToList();
        var muteFields = chat.EnumerateObject()
            .Where(p => p.Name.Contains("mute", StringComparison.OrdinalIgnoreCase))
            .Select(p => $"{p.Name}={p.Value}");
        Log($"[Chats] fields for account '{device}': {string.Join(", ", names)}; mute-related: {(muteFields.Any() ? string.Join(", ", muteFields) : "none")}");
    }

    /// <summary>Announces a chat's messages after <paramref name="sinceUtc"/>. False when the server did not give them (all) and they should be read again.</summary>
    private async Task<bool> FetchAndProcessRecentChatMessagesAsync(string chatJid, string chatName, DateTime sinceUtc, string device, CancellationToken token)
    {
        try
        {
            if (IgnoreArchivedChats && IsChatArchived(chatJid, device))
            {
                return true;
            }

            bool isGroup = chatJid.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase);
            if (IsChatMuted(chatJid, isGroup, device))
            {
                return true;
            }

            async Task<List<JsonElement>?> ReadPageAsync(int limit)
            {
                using var req = DeviceRequest(HttpMethod.Get, $"/chat/{Uri.EscapeDataString(chatJid)}/messages?limit={limit}", device);
                using var res = await _httpClient.SendAsync(req, token).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                {
                    LogProblem($"[Poll] Chat messages answered HTTP {(int)res.StatusCode}");
                    return null;
                }
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(token).ConfigureAwait(false));
                return ReadDataArray(doc.RootElement);
            }

            var items = await ReadPageAsync(MessagePage).ConfigureAwait(false);
            // Every message on the page is new: there may be more behind it.
            if (items != null && items.Count >= MessagePage && items.All(m => ReadUtc(m, "timestamp") > sinceUtc))
                items = await ReadPageAsync(MaxMessagePage).ConfigureAwait(false);
            if (items == null) return false;
            items.Reverse(); // Chronological order (the API returns newest first)

            string groupName = "";
            if (isGroup)
            {
                groupName = await ResolveGroupNameAsync(chatJid, device).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(groupName))
                {
                    groupName = !string.IsNullOrWhiteSpace(chatName) && !chatName.StartsWith("Group ", StringComparison.OrdinalIgnoreCase)
                        ? chatName
                        : "Group";
                }
            }

            foreach (var msg in items)
            {
                string id = msg.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                string content = msg.TryGetProperty("content", out var cProp) ? cProp.GetString() ?? "" : "";
                string senderDisplay = msg.TryGetProperty("sender_display_name", out var sProp) ? sProp.GetString() ?? "" : "";
                string participantJid = msg.TryGetProperty("sender", out var sndProp) ? sndProp.GetString() ?? "" : "";
                string tsStr = msg.TryGetProperty("timestamp", out var tsProp) ? tsProp.GetString() ?? "" : "";
                bool isFromMe = msg.TryGetProperty("is_from_me", out var fmProp) && fmProp.GetBoolean();

                if (!DateTime.TryParse(tsStr, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var msgUtc))
                {
                    continue;
                }

                if (msgUtc <= sinceUtc) continue;

                if (!string.IsNullOrEmpty(id) && !TryMarkSeen(device + "|" + id))
                {
                    // Already processed via webhook or previous poll
                    continue;
                }

                if (isFromMe)
                {
                    Log("[Poll] Outgoing reply detected - auto-dismissing chat");
                    MessageReadOrDismissed?.Invoke(chatJid, null, device);
                }
                else if (isGroup && IsSenderMuted(participantJid, device))
                {
                    // A person you silenced wrote in a group: Remote mode learns about messages only here, so the check has to be here too.
                    Log("[Poll] Ignoring a message from a muted sender");
                }
                else if (!string.IsNullOrWhiteSpace(content))
                {
                    await DispatchIncomingMessageAsync(
                        remoteId: id,
                        chatJid: chatJid,
                        participantJid: participantJid,
                        device: device,
                        isGroup: isGroup,
                        groupName: groupName,
                        displayName: senderDisplay,
                        fallbackChatName: chatName,
                        phoneFallbackJid: isGroup ? participantJid : chatJid,
                        rawMessageText: content,
                        timestampLocal: msgUtc.ToLocalTime(),
                        rememberJid: isGroup ? participantJid : chatJid,
                        rememberDisplayName: !string.IsNullOrWhiteSpace(senderDisplay) ? senderDisplay : (isGroup ? "" : chatName),
                        logPrefix: "[Poll] ").ConfigureAwait(false);
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) LogProblem($"Error fetching a chat's messages: {ex.GetType().Name}");
            return false;
        }
    }

    // Read-sync diagnostics for the WhatsApp settings: when the last receipt arrived and how many webhook calls were refused for a bad token.
    private long _lastReadReceiptTicks, _lastReceiptTicks;
    private int _rejectedWebhookCount;
    public DateTime? LastReadReceiptAtUtc => _lastReadReceiptTicks == 0 ? null : new DateTime(Interlocked.Read(ref _lastReadReceiptTicks), DateTimeKind.Utc);
    public DateTime? LastReceiptAtUtc => _lastReceiptTicks == 0 ? null : new DateTime(Interlocked.Read(ref _lastReceiptTicks), DateTimeKind.Utc);
    public int RejectedWebhookCount => Volatile.Read(ref _rejectedWebhookCount);

    private bool TokenMatches(string? presented)
    {
        string expected = UseRemoteServer ? RemoteWebhookToken : _localWebhookToken;
        return !string.IsNullOrEmpty(expected) && presented != null &&
            System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
    }

    /// <summary>The webhook address to give the shared server (this PC's address on the route to it, plus the secret), or "" when unknown.</summary>
    public string BuildReadSyncUrl()
    {
        try
        {
            if (!Uri.TryCreate(RemoteServerUrl, UriKind.Absolute, out var server) || string.IsNullOrEmpty(RemoteWebhookToken)) return "";
            var address = Dns.GetHostAddresses(server.Host).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
            if (address == null) return "";
            using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp);
            socket.Connect(address, server.Port > 0 ? server.Port : 80); // UDP connect sends nothing; it only selects the local route
            return socket.LocalEndPoint is IPEndPoint local ? $"http://{local.Address}:{WebhookPort}/webhook?token={RemoteWebhookToken}" : "";
        }
        catch { return ""; }
    }

    private void StartWebhookServer(CancellationToken token)
    {
        try
        {
            var listener = new HttpListener();
            _httpListener = listener;
            // Local GOWA talks to loopback. A shared server is on another PC, so the listener must be reachable
            // from the network. Both need a secret token (see ProcessWebhookRequestAsync): any web page open on this PC can
            // send a request to loopback too.
            string host = UseRemoteServer ? "+" : "127.0.0.1";
            listener.Prefixes.Add($"http://{host}:{WebhookPort}/");
            listener.Start();
            Log($"Webhook listener started successfully on http://{host}:{WebhookPort}/");

            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested && listener.IsListening)
                {
                    try
                    {
                        var context = await listener.GetContextAsync();
                        if (!await _webhookConcurrency.WaitAsync(0, token))
                        {
                            context.Response.StatusCode = 503;
                            context.Response.Close();
                            continue;
                        }
                        _ = ProcessWebhookRequestWithReleaseAsync(context, token);
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        if (token.IsCancellationRequested || !listener.IsListening) break;
                        LogProblem($"Webhook listener error: {ex.Message}");
                    }
                }
            }, token);
        }
        catch (Exception ex)
        {
            LogProblem($"Failed to start webhook server: {ex.Message}");
        }
    }

    /// <summary>The send time of a webhook message: payload "timestamp" (ISO text or Unix number), else the envelope's.</summary>
    private static DateTimeOffset? ReadPayloadTime(JsonElement payload, JsonElement root)
    {
        foreach (var holder in new[] { payload, root })
        {
            if (!holder.TryGetProperty("timestamp", out var ts)) continue;
            string? text = ts.ValueKind switch
            {
                JsonValueKind.String => ts.GetString(),
                JsonValueKind.Number => ts.GetRawText(),
                _ => null
            };
            var parsed = MochiDock.Core.WhatsAppMessageAgePolicy.ParseMessageTime(text);
            if (parsed != null) return parsed;
        }
        return null;
    }

    private async Task ProcessWebhookRequestWithReleaseAsync(HttpListenerContext context, CancellationToken token)
    {
        try { await ProcessWebhookRequestAsync(context, token); }
        finally { _webhookConcurrency.Release(); }
    }

    private static async Task<string?> ReadBoundedBodyAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        int total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes) return null;
            ms.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private async Task ProcessWebhookRequestAsync(HttpListenerContext context, CancellationToken token = default)
    {
        try
        {
            if (!TokenMatches(context.Request.QueryString["token"]))
            {
                Interlocked.Increment(ref _rejectedWebhookCount);
                LogProblem("[Webhook] Rejected a request without the correct token.");
                context.Response.StatusCode = 401;
                context.Response.Close();
                return;
            }

            if (context.Request.HttpMethod == "POST")
            {
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                readCts.CancelAfter(TimeSpan.FromSeconds(5));
                var body = await ReadBoundedBodyAsync(context.Request.InputStream, MaxWebhookBodyBytes, readCts.Token);
                if (body is null)
                {
                    context.Response.StatusCode = 413;
                    context.Response.Close();
                    return;
                }

                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;

                string eventType = root.TryGetProperty("event", out var ev) ? ev.GetString() ?? "" : "";
                // Each event names the account it belongs to; the shared "primary" device is never overwritten by it.
                string device = ResolveDevice(root.TryGetProperty("device_id", out var dev) ? dev.GetString() ?? "" : "");

                // Remote mode takes new messages from polling only; its webhook exists for read receipts.
                if (!UseRemoteServer && eventType.Equals("message", StringComparison.OrdinalIgnoreCase) && root.TryGetProperty("payload", out var payload))
                {
                    string from = payload.TryGetProperty("from", out var f) ? f.GetString() ?? "" : "";
                    string chatId = payload.TryGetProperty("chat_id", out var cidProp) ? cidProp.GetString() ?? "" : "";
                    if (string.IsNullOrEmpty(chatId))
                    {
                        chatId = from;
                    }

                    if (from.Equals("status@broadcast", StringComparison.OrdinalIgnoreCase) ||
                        chatId.Equals("status@broadcast", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Response.StatusCode = 200;
                        context.Response.Close();
                        return;
                    }

                    if (IgnoreArchivedChats && (IsChatArchived(chatId, device) || IsChatArchived(from, device)))
                    {
                        Log("[Webhook] Ignoring message from archived chat");
                        context.Response.StatusCode = 200;
                        context.Response.Close();
                        return;
                    }

                    var (isGroup, targetChatId) = MochiDock.Core.GowaMessageParser.ResolveWebhookChatTarget(from, chatId);

                    if (IsChatMuted(targetChatId, isGroup, device) || (isGroup ? IsSenderMuted(from, device) : IsChatMuted(from, false, device)))
                    {
                        Log("[Webhook] Ignoring message from muted chat/sender");
                        context.Response.StatusCode = 200;
                        context.Response.Close();
                        return;
                    }

                    string contactName = MochiDock.Core.GowaMessageParser.ExtractContactName(payload);
                    string messageText = MochiDock.Core.GowaMessageParser.ExtractMessageText(payload);
                    string remoteId = MochiDock.Core.GowaMessageParser.ExtractRemoteId(payload);

                    if (!string.IsNullOrEmpty(remoteId) && !TryMarkSeen(device + "|" + remoteId))
                    {
                        // Already processed
                        context.Response.StatusCode = 200;
                        context.Response.Close();
                        return;
                    }

                    bool fromMe = MochiDock.Core.GowaMessageParser.IsFromMe(payload);
                    if (!fromMe && !string.IsNullOrWhiteSpace(messageText))
                    {
                        string groupName = isGroup ? await ResolveGroupNameAsync(targetChatId, device).ConfigureAwait(false) : "";

                        // A re-linked or re-synced session replays history as webhook events: only fresh messages may notify.
                        var messageTime = ReadPayloadTime(payload, root);
                        if (!MochiDock.Core.WhatsAppMessageAgePolicy.ShouldNotify(messageTime, DateTimeOffset.Now, DateTime.UtcNow - _serviceStartedUtc))
                        {
                            Log("[Webhook] Ignoring an old or replayed message");
                            context.Response.StatusCode = 200;
                            context.Response.Close();
                            return;
                        }

                        await DispatchIncomingMessageAsync(
                            remoteId: remoteId,
                            chatJid: targetChatId,
                            participantJid: from,
                            device: device,
                            isGroup: isGroup,
                            groupName: groupName,
                            displayName: contactName,
                            fallbackChatName: null,
                            phoneFallbackJid: from,
                            rawMessageText: messageText,
                            timestampLocal: messageTime?.LocalDateTime ?? DateTime.Now,
                            rememberJid: from,
                            rememberDisplayName: contactName,
                            logPrefix: "").ConfigureAwait(false);
                    }
                    else if (fromMe)
                    {
                        string targetChat = payload.TryGetProperty("to", out var toProp) ? toProp.GetString() ?? "" : "";
                        if (string.IsNullOrEmpty(targetChat))
                        {
                            targetChat = payload.TryGetProperty("chat_id", out var cProp) ? cProp.GetString() ?? "" : "";
                        }
                        if (string.IsNullOrEmpty(targetChat))
                        {
                            targetChat = from;
                        }

                        if (!string.IsNullOrEmpty(targetChat))
                        {
                            Log("Outgoing reply detected (fromMe=true) - auto-dismissing chat");
                            MessageReadOrDismissed?.Invoke(targetChat, null, device);
                        }
                    }
                }
                else if (eventType.Equals("message.ack", StringComparison.OrdinalIgnoreCase) && root.TryGetProperty("payload", out var ackPayload))
                {
                    string receiptType = ackPayload.TryGetProperty("receipt_type", out var rt) ? rt.GetString() ?? "" : "";
                    string chatId = ackPayload.TryGetProperty("chat_id", out var cid) ? cid.GetString() ?? "" : "";
                    if (string.IsNullOrEmpty(chatId) && ackPayload.TryGetProperty("from", out var ackFrom))
                    {
                        chatId = ackFrom.GetString() ?? "";
                    }

                    Log($"WhatsApp ACK event: receipt_type='{receiptType}'");

                    long nowTicks = DateTime.UtcNow.Ticks;
                    Interlocked.Exchange(ref _lastReceiptTicks, nowTicks);
                    if (MochiDock.Core.AckReceiptPolicy.IsReadReceipt(receiptType)) Interlocked.Exchange(ref _lastReadReceiptTicks, nowTicks);

                    // "read-self" (you read it elsewhere) clears by ids, or the whole chat without ids. A plain "read" clears ONLY by ids (a contact reading
                    // your own message names ids that match no incoming notification), never a whole chat. See AckReceiptPolicy.Decide.
                    bool? ackFromMe = ackPayload.TryGetProperty("is_from_me", out var ackMine) && ackMine.ValueKind is JsonValueKind.True or JsonValueKind.False ? ackMine.GetBoolean()
                        : ackPayload.TryGetProperty("from_me", out var ackMine2) && ackMine2.ValueKind is JsonValueKind.True or JsonValueKind.False ? ackMine2.GetBoolean() : null;
                    {
                        List<string> readIds = new();
                        if (ackPayload.TryGetProperty("ids", out var idsArray) && idsArray.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var elem in idsArray.EnumerateArray())
                            {
                                string val = elem.GetString() ?? "";
                                if (!string.IsNullOrEmpty(val)) readIds.Add(val);
                            }
                        }
                        else if (ackPayload.TryGetProperty("id", out var singleId) && !string.IsNullOrEmpty(singleId.GetString()))
                        {
                            readIds.Add(singleId.GetString()!);
                        }

                        var dismissal = MochiDock.Core.AckReceiptPolicy.Decide(receiptType, ackFromMe, readIds.Count > 0);
                        if (dismissal == MochiDock.Core.ReceiptDismissal.None)
                        {
                            Log($"Receipt '{receiptType}' with {readIds.Count} message IDs does not dismiss anything");
                        }
                        else
                        {
                            Log($"Chat read detected with {readIds.Count} message IDs ({dismissal}) - triggering auto-dismissal");
                            MessageReadOrDismissed?.Invoke(chatId, dismissal == MochiDock.Core.ReceiptDismissal.ByIds ? readIds : null, device);
                        }
                    }
                }
            }

            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(s_okResponseBytes, token).ConfigureAwait(false);
            context.Response.Close();
        }
        catch (Exception ex)
        {
            LogProblem($"Error processing webhook: {ex.Message}");
            try
            {
                context.Response.StatusCode = 500;
                context.Response.Close();
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Gowa", logEx); }
        }
    }

    public async Task<bool> SendReplyAsync(string toJid, string message, string deviceId = "")
    {
        try
        {
            string activeDevice = !string.IsNullOrEmpty(deviceId) ? deviceId : ConnectedDeviceId;
            string url = $"{ActiveBaseUrl}/send/message";
            if (!string.IsNullOrEmpty(activeDevice))
            {
                url += $"?device_id={Uri.EscapeDataString(activeDevice)}";
            }

            string phone = toJid.Replace("@s.whatsapp.net", "").Replace("@c.us", "");

            var payload = new
            {
                phone = phone,
                message = message
            };

            var json = JsonSerializer.Serialize(payload);
            using var req = CreateRequest(HttpMethod.Post, url);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            if (!string.IsNullOrEmpty(activeDevice))
            {
                req.Headers.TryAddWithoutValidation("X-Device-Id", activeDevice);
            }

            using var response = await _httpClient.SendAsync(req);
            Log($"Sent WhatsApp reply, status: {response.StatusCode}");
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            LogProblem($"Error sending WhatsApp reply: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Marks messages of a chat as read on the server (GOWA <c>POST /message/:id/read</c>). WhatsApp then sends the read receipt to every
    /// linked device and the server forwards it to every MochiDock, so the notification clears on the other PCs too.
    /// Best effort: a failure is logged and never reported to the caller, because the reply that triggered it already went out.
    /// </summary>
    public async Task MarkChatReadAsync(string chatJid, IEnumerable<string> remoteIds, string deviceId = "")
    {
        string activeDevice = !string.IsNullOrEmpty(deviceId) ? deviceId : ConnectedDeviceId;
        foreach (string id in remoteIds)
        {
            try
            {
                string url = $"{ActiveBaseUrl}/message/{Uri.EscapeDataString(id)}/read";
                if (!string.IsNullOrEmpty(activeDevice)) url += $"?device_id={Uri.EscapeDataString(activeDevice)}";
                var json = JsonSerializer.Serialize(new { phone = chatJid });
                using var req = CreateRequest(HttpMethod.Post, url);
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                if (!string.IsNullOrEmpty(activeDevice)) req.Headers.TryAddWithoutValidation("X-Device-Id", activeDevice);
                using var response = await _httpClient.SendAsync(req);
                Log($"Marked message read, status: {response.StatusCode}");
                if (!response.IsSuccessStatusCode) break;   // the server does not take the call: do not repeat it for every message
            }
            catch (Exception ex)
            {
                LogProblem($"Error marking a WhatsApp message read: {ex.Message}");
                break;
            }
        }
    }

    public void OpenDashboard()
    {
        ShellLauncher.OpenUri(DashboardUrl);
    }
}
