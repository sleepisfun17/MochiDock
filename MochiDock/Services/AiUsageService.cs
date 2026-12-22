using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// How far a provider reading can be trusted. Anything but Ok comes with a status line and usually a hint. LastSeen is a
/// saved reading of a tool that is not running: real figures, but not live, so it never alerts and is not styled as live.
/// </summary>
public enum AiProviderState { Ok, SignedOut, Expired, Disabled, Unreadable, Offline, LastSeen }

/// <summary>A usage endpoint answered "too many requests" (HTTP 429); RetryAfter is the server's own hint, if it sent one.</summary>
internal sealed class UsageRateLimitedException(TimeSpan? retryAfter) : Exception("Usage endpoint is rate-limiting requests.")
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>One bar on the AI card: the limit's name, the spent share (0..1), when it renews as text, and optional pace info.</summary>
public record AiUsageWindow(string Label, double UsedRatio, string ResetsInText, DateTimeOffset? RenewsAt = null, TimeSpan? WindowSpan = null, AiWindowPace? Pace = null);

/// <summary>What the AI card shows for one tool. Windows are empty whenever no real figure is known.</summary>
public record AiProviderSnapshot(string ProviderId, string ProviderName, string Plan, string MaskedAccount, List<AiUsageWindow> Windows, string StatusMessage, bool IsError, AiProviderState State = AiProviderState.Ok, string Hint = "", string TokenSummary = "", string LimitRatio = "", IReadOnlyList<AiProjectUsageRow>? ProjectBreakdown = null);

/// <summary>
/// Reads plan usage from the AI coding tools signed in on this PC, using each tool's own saved sign-in. Sign-ins are only
/// read, never renewed, stored or logged. Reads happen while the AI card is on screen (or, with alerts on, every few minutes),
/// and each provider is asked at most once per spacing interval.
/// </summary>
public class AiUsageService : IDisposable
{
    private static readonly TimeSpan BusyToolSpacing = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CalmToolSpacing = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ManualSpacing = TimeSpan.FromSeconds(15);
    // Anthropic's usage endpoint is shared with Claude Code and trips its limit easily, so a manual refresh waits longer.
    private static readonly TimeSpan ClaudeManualSpacing = AiUsageBackoff.ClaudeMinAttemptFloor;
    private static readonly TimeSpan VisiblePeriod = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan BackgroundPeriod = TimeSpan.FromMinutes(5);

    private const string LiveStatus = "Live";
    private const string NotSignedInStatus = "Not signed in";
    private const string LoginExpiredStatus = "Login expired";
    private const string RetryHint = "MochiDock will ask again in a few minutes.";
    private const string RateLimitedStatus = "Rate-limited";
    private const string RateLimitedHint = "The provider limits how often usage can be read. MochiDock will ask again shortly.";

    /// <summary>One tool MochiDock knows how to read.</summary>
    private sealed record Provider(string Id, string Name, TimeSpan Spacing, Func<CancellationToken, Task<AiProviderSnapshot?>> Read, TimeSpan? ManualSpacing = null);

    /// <summary>What is remembered per tool between reads.</summary>
    private sealed class Memory
    {
        public DateTimeOffset AskedAt;
        public AiProviderSnapshot? Latest;
        public AiProviderSnapshot? LastHealthy;
        public DateTimeOffset LastHealthyAt;
        public int RateLimitFailures;
        public DateTimeOffset BlockedUntil;
    }

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly IReadOnlyList<Provider> _providers;
    private readonly Dictionary<string, Memory> _memory = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly AiUsageAlertPolicy _alertPolicy = new();
    private readonly AiUsageResetPolicy _resetPolicy = new();
    private readonly AiLimitHistory _limitHistory = new();
    private readonly object _gate = new();
    private static string BackoffPath => Path.Combine(AppDataPaths.Local, "ai-backoff.json");
    private System.Threading.Timer? _ticker;
    private bool _cardVisible;
    private bool _alertsOn;
    private bool _disposed;

    public event Action? Refreshed;

    /// <summary>Raised (possibly on a background thread) when a provider newly falls under the low-usage limit.</summary>
    public event Action<AiUsageAlertReading>? LowUsageDetected;

    /// <summary>Raised (possibly on a background thread) when a used quota window rolls over to a fresh cycle.</summary>
    public event Action<AiUsageResetEvent>? QuotaResetDetected;

    /// <summary>While on, reads continue in the background (every 5 minutes) so alerts do not need the AI card open.</summary>
    public bool AlertsEnabled
    {
        get { lock (_gate) return _alertsOn; }
        set
        {
            lock (_gate)
            {
                if (_alertsOn == value) return;
                _alertsOn = value;
                if (!value) _alertPolicy.Reset();
                ApplyScheduleLocked();
            }
        }
    }

    private bool _externalConsumer;

    /// <summary>
    /// A dashboard client (the local dashboard pipe) shows AI usage: reads continue at the background pace (every 5 minutes)
    /// while it is connected, as they do for alerts.
    /// </summary>
    public bool HasExternalConsumer
    {
        get { lock (_gate) return _externalConsumer; }
        set
        {
            lock (_gate)
            {
                if (_externalConsumer == value) return;
                _externalConsumer = value;
                ApplyScheduleLocked();
            }
        }
    }

    public List<AiProviderSnapshot> Snapshots { get; private set; } = new();
    public bool IsRefreshing { get; private set; }
    public bool HasRefreshed { get; private set; }
    public string LastUpdatedText { get; private set; } = "";

    /// <summary>Providers the user hid; they are not read at all.</summary>
    public List<string> HiddenProviders { get; set; } = new();

    public AiUsageService(HttpClient? client = null)
    {
        _ownsHttp = client == null;
        _http = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(AppUserAgent.Value);
        _providers = new Provider[]
        {
            new("antigravity", "Antigravity", CalmToolSpacing, ReadAntigravityAsync),
            new("codex", "Codex", BusyToolSpacing, ReadCodexAsync),
            new("claude", "Claude Code", BusyToolSpacing, ReadClaudeAsync, ClaudeManualSpacing),
            new("cursor", "Cursor", CalmToolSpacing, ReadCursorAsync),
            new("gemini", "Gemini CLI", CalmToolSpacing, ReadGeminiAsync),
            new("copilot", "GitHub Copilot", CalmToolSpacing, ReadCopilotAsync),
        };
        LoadBackoff();
    }

    // ---- scheduling ---------------------------------------------------------------------------------------------------

    /// <summary>The AI card reports whether it is on screen; reading follows it.</summary>
    public void SetVisible(bool visible)
    {
        lock (_gate)
        {
            if (_disposed || _cardVisible == visible) return;
            _cardVisible = visible;
            ApplyScheduleLocked();
        }
    }

    // Card on screen: soon, then every 2 minutes. Card hidden with alerts on (or a dashboard client connected): after 30 s, then every 5 minutes. Otherwise idle.
    private void ApplyScheduleLocked()
    {
        if (_disposed) return;
        (TimeSpan First, TimeSpan Every)? plan = _cardVisible ? (TimeSpan.FromSeconds(1), VisiblePeriod)
            : _alertsOn || _externalConsumer ? (TimeSpan.FromSeconds(30), BackgroundPeriod)
            : null;
        if (plan is not { } p)
        {
            _ticker?.Dispose();
            _ticker = null;
            return;
        }
        _ticker ??= new System.Threading.Timer(_ => _ = RefreshAllAsync(force: false));
        _ticker.Change(p.First, p.Every);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _ticker?.Dispose();
            _ticker = null;
        }
        _shutdown.Cancel();
        _shutdown.Dispose();
        if (_ownsHttp) _http.Dispose();
        GC.SuppressFinalize(this);
    }

    // ---- refreshing ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads every visible provider whose last read is older than its spacing (15 s for a manual refresh) and publishes the
    /// results, most headroom first. Concurrent calls are dropped while one runs.
    /// </summary>
    public async Task RefreshAllAsync(List<string>? hiddenProviders = null, bool force = true)
    {
        CancellationToken token;
        lock (_gate)
        {
            if (_disposed || IsRefreshing) return;
            IsRefreshing = true;
            token = _shutdown.Token;
        }
        var hidden = new HashSet<string>(hiddenProviders ?? HiddenProviders ?? new(), StringComparer.OrdinalIgnoreCase);
        bool publish = false;
        try
        {
            var reads = _providers.Where(p => !hidden.Contains(p.Id)).Select(p => ReadOrReuseAsync(p, force, token));
            var found = (await Task.WhenAll(reads)).OfType<AiProviderSnapshot>().ToList();
            if (token.IsCancellationRequested) return;

            Snapshots = AiUsageParsing.RankByHeadroom(found, s => s.ProviderId, s => s.Windows.Select(w => w.UsedRatio).ToList());
            HasRefreshed = true;
            LastUpdatedText = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            publish = true;
            RaiseLowUsageAlerts(Snapshots);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLog.Warn("AiUsage", ex);
            publish = true;
        }
        catch (OperationCanceledException) { }
        finally
        {
            lock (_gate) IsRefreshing = false;
            if (publish && !token.IsCancellationRequested) Refreshed?.Invoke();
        }
    }

    // Returns the remembered reading when it is recent enough, otherwise reads. Readers report trouble as a state; a lost
    // connection shows the last healthy reading marked offline, and anything unexpected leaves the provider out.
    private async Task<AiProviderSnapshot?> ReadOrReuseAsync(Provider provider, bool manual, CancellationToken token)
    {
        var spacing = manual ? provider.ManualSpacing ?? ManualSpacing : provider.Spacing;
        Memory memory;
        int failuresBefore;
        lock (_gate)
        {
            if (_memory.TryGetValue(provider.Id, out var known)) memory = known;
            else _memory[provider.Id] = memory = new Memory();
            var now = DateTimeOffset.UtcNow;
            // After a 429 the provider is left alone until its back-off ends, even for a manual refresh.
            if (memory.BlockedUntil > now) return memory.Latest;
            if (memory.AskedAt != default && now - memory.AskedAt < spacing) return memory.Latest;
            failuresBefore = memory.RateLimitFailures;
        }

        AiProviderSnapshot? reading;
        try
        {
            reading = await provider.Read(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (UsageRateLimitedException limited)
        {
            NoteRateLimited(provider.Id, limited.RetryAfter);
            reading = RateLimitedCopy(provider, memory);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            reading = OfflineCopy(memory);
        }
        catch (Exception ex)
        {
            AppLog.Warn("AiUsage", $"{provider.Id} reader failed: {ex.GetType().Name}");
            reading = null;
        }

        if (reading is not null && string.IsNullOrEmpty(reading.TokenSummary) && provider.Id is ClaudeId or CodexId or AntigravityId)
        {
            var (summary, breakdown) = ReadLocalTokenInfo(provider.Id);
            if (!string.IsNullOrEmpty(summary)) reading = reading with { TokenSummary = summary, ProjectBreakdown = breakdown };
        }
        if (reading is { Windows.Count: > 0 })
        {
            var stamp = DateTimeOffset.UtcNow;
            if (reading is { State: AiProviderState.Ok, IsError: false }) _limitHistory.Record(provider.Id, reading.Windows, stamp);
            string ratio = _limitHistory.Describe(provider.Id, reading.Windows, stamp);
            if (ratio != reading.LimitRatio) reading = reading with { LimitRatio = ratio };
        }

        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            memory.AskedAt = now;
            memory.Latest = reading;
            if (reading is { State: AiProviderState.Ok, IsError: false, Windows.Count: > 0 })
            {
                memory.LastHealthy = reading;
                memory.LastHealthyAt = now;
            }
            // A read that was not rate-limited (no new 429 noted meanwhile) ends the back-off streak.
            if (memory.RateLimitFailures == failuresBefore && reading is { State: AiProviderState.Ok, IsError: false }) memory.RateLimitFailures = 0;
        }
        return reading;
    }

    private AiProviderSnapshot? OfflineCopy(Memory memory) => StaleCopy(memory, "Offline", "");

    // The last healthy bars marked as old, so a temporary refusal never wipes the card.
    private AiProviderSnapshot? StaleCopy(Memory memory, string label, string hint)
    {
        lock (_gate)
        {
            if (memory.LastHealthy is not { } healthy) return null;
            string when = memory.LastHealthyAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
            return healthy with { StatusMessage = $"{label}, as of {when}", IsError = true, State = AiProviderState.Offline, Hint = hint };
        }
    }

    private void NoteRateLimited(string providerId, TimeSpan? retryAfter)
    {
        lock (_gate)
        {
            if (!_memory.TryGetValue(providerId, out var memory)) return;
            memory.RateLimitFailures++;
            memory.BlockedUntil = DateTimeOffset.UtcNow + AiUsageBackoff.Delay(memory.RateLimitFailures, retryAfter);
            SaveBackoffLocked();
        }
    }

    private void LoadBackoff()
    {
        try
        {
            if (!File.Exists(BackoffPath)) return;
            var entries = AiUsageBackoff.Parse(File.ReadAllText(BackoffPath), DateTimeOffset.UtcNow);
            lock (_gate)
            {
                foreach (var (id, entry) in entries)
                {
                    if (!_memory.TryGetValue(id, out var memory)) _memory[id] = memory = new Memory();
                    memory.RateLimitFailures = entry.Failures;
                    memory.BlockedUntil = entry.BlockedUntil;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void SaveBackoffLocked()
    {
        try
        {
            var map = _memory
                .Where(kv => kv.Value.BlockedUntil > DateTimeOffset.UtcNow)
                .ToDictionary(kv => kv.Key, kv => new AiBackoffEntry(kv.Value.RateLimitFailures, kv.Value.BlockedUntil), StringComparer.OrdinalIgnoreCase);
            Directory.CreateDirectory(AppDataPaths.Local);
            string temp = BackoffPath + ".tmp";
            File.WriteAllText(temp, AiUsageBackoff.Serialize(map, DateTimeOffset.UtcNow));
            File.Move(temp, BackoffPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private AiProviderSnapshot RateLimitedCopy(Provider provider, Memory memory) =>
        StaleCopy(memory, RateLimitedStatus, RateLimitedHint)
        ?? Trouble(provider.Id, provider.Name, AiProviderState.Unreadable, RateLimitedStatus, RateLimitedHint);

    private void RaiseLowUsageAlerts(IEnumerable<AiProviderSnapshot> snapshots)
    {
        if (!AlertsEnabled) return;
        // Only fresh, healthy readings count: an offline copy must not alert again, and Antigravity's figures are estimates.
        var readings = new List<AiUsageAlertReading>();
        foreach (var s in snapshots)
        {
            if (s.State != AiProviderState.Ok || s.Windows.Count == 0 || s.ProviderId == "antigravity") continue;
            var mostSpent = s.Windows.MaxBy(w => w.UsedRatio)!;
            double left = Math.Round(100.0 - Math.Clamp(mostSpent.UsedRatio * 100.0, 0, 100), 2);
            readings.Add(new AiUsageAlertReading(s.ProviderId, s.ProviderName, mostSpent.Label, left));
        }
        foreach (var alert in _alertPolicy.Evaluate(readings))
        {
            try { LowUsageDetected?.Invoke(alert); }
            catch (Exception ex) { AppLog.Warn("AiUsage", ex); }
        }
        var now = DateTimeOffset.UtcNow;
        foreach (var s in snapshots)
        {
            bool fresh = s.State == AiProviderState.Ok && !s.IsError && s.Windows.Count > 0;
            var inputs = s.Windows.Select(w => new AiResetWindowInput(w.Label, w.UsedRatio, w.RenewsAt)).ToList();
            foreach (var reset in _resetPolicy.Observe(s.ProviderId, s.ProviderName, fresh, inputs, now))
            {
                try { QuotaResetDetected?.Invoke(reset); }
                catch (Exception ex) { AppLog.Warn("AiUsage", ex); }
            }
        }
    }

    // ---- building snapshots ---------------------------------------------------------------------------------------------

    private static AiProviderSnapshot Healthy(string id, string name, string plan, string account, IEnumerable<QuotaGauge> gauges, string status = LiveStatus) =>
        new(id, name, plan, account, Bars(gauges), status, false);

    private static AiProviderSnapshot Trouble(string id, string name, AiProviderState state, string status, string hint, string plan = "", string account = "") =>
        new(id, name, plan, account, new List<AiUsageWindow>(), status, true, state, hint);

    private static List<AiUsageWindow> Bars(IEnumerable<QuotaGauge> gauges)
    {
        var now = DateTimeOffset.Now;
        return AiUsageParsing.OrderByWindowLength(gauges)
            .Select(g =>
            {
                var span = UsageLabels.SpanOf(g.Label);
                var pace = AiUsagePace.Compute(g.Used, span, g.RenewsAt, now);
                return new AiUsageWindow(g.Label, g.Used, AiUsageParsing.RenewalText(g.RenewsAt, now), g.RenewsAt, span, pace);
            })
            .ToList();
    }

    // Answers that are not a usable success. Null means the body can be parsed.
    private static AiProviderSnapshot? RejectedAnswer(string id, string name, HttpStatusCode code, string expiredHint, string plan = "", string account = "")
    {
        if (code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return Trouble(id, name, AiProviderState.Expired, LoginExpiredStatus, expiredHint, plan, account);
        if ((int)code >= 400)
            return Trouble(id, name, AiProviderState.Unreadable, $"Error {(int)code}", RetryHint, plan, account);
        return null;
    }

    private async Task<(HttpStatusCode Code, string Body)> FetchAsync(HttpRequestMessage request, CancellationToken token)
    {
        using (request)
        using (var response = await _http.SendAsync(request, token))
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                TimeSpan? wait = retry?.Delta ?? (retry?.Date is { } at && at > DateTimeOffset.UtcNow ? at - DateTimeOffset.UtcNow : null);
                throw new UsageRateLimitedException(wait);
            }
            return (response.StatusCode, await response.Content.ReadAsStringAsync(token));
        }
    }

    private static HttpRequestMessage Get(string url, string? authorization)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (authorization != null) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private static HttpRequestMessage PostJson(string url, string json, string? authorization = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (authorization != null) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        return request;
    }

    private static string HomeFolder => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string RoamingFolder => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string LocalFolder => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static JsonDocument? LoadJson(string path)
    {
        try { return File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? StringAt(JsonElement element, params string[] path)
    {
        foreach (var step in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(step, out element)) return null;
        }
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }

    private static long? LongAt(JsonElement element, params string[] path)
    {
        foreach (var step in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(step, out element)) return null;
        }
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var n) ? n : null;
    }

    /// <summary>"jane.doe@example.com" -> "ja***@example.com"; anything that is not an address becomes "".</summary>
    private static string HideAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return "";
        int at = address.IndexOf('@');
        return at < 1 ? "" : string.Concat(address.AsSpan(0, Math.Min(2, at)), "***", address.AsSpan(at));
    }

    private static string Capital(string? word)
    {
        if (string.IsNullOrWhiteSpace(word)) return "";
        var w = word.Trim();
        return char.ToUpperInvariant(w[0]) + w[1..];
    }

    private static string Clock(DateTimeOffset moment, DateTimeOffset now)
    {
        var local = moment.ToLocalTime();
        return local.ToString(local.Date == now.ToLocalTime().Date ? "HH:mm" : "MMM d HH:mm", CultureInfo.InvariantCulture);
    }

    // ---- Claude Code (and the Claude desktop app) -----------------------------------------------------------------------

    private const string ClaudeId = "claude", ClaudeName = "Claude Code";
    private const string ClaudeSignInHint = "Sign in to Claude Code or the Claude app to see your limits.";
    private const string ClaudeRenewHint = "Start Claude Code or the Claude app; they renew their login (MochiDock never does) and the app records usage every 15 minutes.";
    private const string ClaudeAppOldHint = "Start the Claude app for a newer reading; it records usage only while it runs.";
    private static readonly TimeSpan ClaudeAppCurrent = TimeSpan.FromMinutes(90);
    private static readonly TimeSpan ClaudeAppOldest = TimeSpan.FromDays(7);
    private static readonly TimeSpan FiveHours = TimeSpan.FromHours(5);

    private async Task<AiProviderSnapshot?> ReadClaudeAsync(CancellationToken token)
    {
        string configDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(HomeFolder, ".claude");
        string credentialsPath = Path.Combine(configDir, ".credentials.json");
        string profilePath = Path.Combine(HomeFolder, ".claude.json");
        string account = ClaudeAccount(profilePath);
        string? orgId = ClaudeOrganizationId(profilePath);

        // Tier 1: Claude Desktop Chromium Simple Cache (avoids hitting Anthropic's OAuth API and 429 limits).
        if (await ClaudeDesktopCacheReadingAsync(orgId, "", account, token) is { } cached)
            return cached;

        if (!File.Exists(credentialsPath))
        {
            // Some people only use the Claude app, which keeps its own usage history.
            return await ClaudeAppReadingAsync("", account, token)
                ?? (File.Exists(profilePath) || Directory.Exists(configDir) ? Trouble(ClaudeId, ClaudeName, AiProviderState.SignedOut, NotSignedInStatus, ClaudeSignInHint) : null);
        }

        string accessToken, plan;
        DateTimeOffset? expiresAt = null;
        try
        {
            using var creds = JsonDocument.Parse(await File.ReadAllTextAsync(credentialsPath, token));
            var root = creds.RootElement;
            accessToken = StringAt(root, "claudeAiOauth", "accessToken") ?? "";
            plan = Capital(StringAt(root, "claudeAiOauth", "subscriptionType"));
            if (LongAt(root, "claudeAiOauth", "expiresAt") is { } ms && ms > 0) expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            return Trouble(ClaudeId, ClaudeName, AiProviderState.Unreadable, "Login unreadable", "Claude Code's saved login file could not be read.");
        }

        if (string.IsNullOrWhiteSpace(accessToken))
            return await ClaudeAppReadingAsync(plan, account, token)
                ?? Trouble(ClaudeId, ClaudeName, AiProviderState.SignedOut, NotSignedInStatus, ClaudeSignInHint, plan, account);
        if (expiresAt is { } exp && exp <= DateTimeOffset.UtcNow)
            return await ClaudeAppReadingAsync(plan, account, token)
                ?? Trouble(ClaudeId, ClaudeName, AiProviderState.Expired, LoginExpiredStatus, ClaudeRenewHint, plan, account);

        var request = Get("https://api.anthropic.com/api/oauth/usage", "Bearer " + accessToken);
        request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
        HttpStatusCode code;
        string body;
        try
        {
            (code, body) = await FetchAsync(request, token);
        }
        catch (UsageRateLimitedException limited)
        {
            // The Claude app's own history is a fine stand-in; with none, the caller shows the last reading or "Rate-limited".
            if (await ClaudeAppReadingAsync(plan, account, token) is not { } appReading) throw;
            NoteRateLimited(ClaudeId, limited.RetryAfter);
            return appReading;
        }
        if (code is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return await ClaudeAppReadingAsync(plan, account, token)
                ?? Trouble(ClaudeId, ClaudeName, AiProviderState.Expired, LoginExpiredStatus, ClaudeRenewHint, plan, account);
        if (RejectedAnswer(ClaudeId, ClaudeName, code, ClaudeRenewHint, plan, account) is { } rejected) return rejected;

        var limits = AiUsageParsing.ReadClaudeLimits(body);
        return limits.Count == 0
            ? Trouble(ClaudeId, ClaudeName, AiProviderState.Unreadable, "No limits reported", "Anthropic's answer listed no limits for this account.", plan, account)
            : Healthy(ClaudeId, ClaudeName, plan, account, limits);
    }

    private static string ClaudeAccount(string profilePath)
    {
        using var profile = LoadJson(profilePath);
        return profile is null ? "" : HideAddress(StringAt(profile.RootElement, "oauthAccount", "emailAddress"));
    }

    private static string? ClaudeOrganizationId(string profilePath)
    {
        using var profile = LoadJson(profilePath);
        return profile is null ? null : StringAt(profile.RootElement, "oauthAccount", "organizationUuid");
    }

    private static byte[]? DecompressZstd(byte[] data)
    {
        try
        {
            using var decompressor = new ZstdSharp.Decompressor();
            var span = decompressor.Unwrap(data);
            return span.Length > ChromiumSimpleCache.MaxDecompressedBytes ? null : span.ToArray();
        }
        catch (Exception) { return null; }
    }

    private static IEnumerable<string> ClaudeDesktopCacheDirs()
    {
        var dirs = new List<string> { Path.Combine(RoamingFolder, "Claude", "Cache", "Cache_Data") };
        try
        {
            string dataRoot = Path.Combine(LocalFolder, "Claude-Data");
            if (Directory.Exists(dataRoot))
                dirs.AddRange(Directory.GetDirectories(dataRoot).Select(d => Path.Combine(d, "Cache", "Cache_Data")));

            string packagesRoot = Path.Combine(LocalFolder, "Packages");
            if (Directory.Exists(packagesRoot))
                dirs.AddRange(Directory.GetDirectories(packagesRoot, "Claude_*")
                    .Select(d => Path.Combine(d, "LocalCache", "Roaming", "Claude", "Cache", "Cache_Data")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return dirs.Where(Directory.Exists);
    }

    private static Task<AiProviderSnapshot?> ClaudeDesktopCacheReadingAsync(string? expectedOrg, string plan, string account, CancellationToken token)
    {
        return Task.Run<AiProviderSnapshot?>(() =>
        {
            var candidates = new List<FileInfo>();
            foreach (var dir in ClaudeDesktopCacheDirs())
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(dir, "*_0"))
                    {
                        var info = new FileInfo(path);
                        if (info.Length > ChromiumSimpleCache.HeaderBytes && info.Length <= ChromiumSimpleCache.MaxEntryBytes)
                            candidates.Add(info);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }

            if (candidates.Count == 0) return null;
            var freshCutoffUtc = DateTime.UtcNow - TimeSpan.FromMinutes(30);
            var recent = candidates.OrderByDescending(f => f.LastWriteTimeUtc).Take(4000).ToList();
            byte[] headerBuf = new byte[ChromiumSimpleCache.HeaderBytes];

            foreach (var file in recent)
            {
                if (token.IsCancellationRequested) return null;
                if (file.LastWriteTimeUtc < freshCutoffUtc) break;
                try
                {
                    using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (stream.Read(headerBuf, 0, headerBuf.Length) != headerBuf.Length) continue;
                    if (ChromiumSimpleCache.ReadKeyLength(headerBuf) is not { } keyLen) continue;
                    byte[] keyBuf = new byte[keyLen];
                    if (stream.Read(keyBuf, 0, keyLen) != keyLen) continue;
                    string key = Encoding.UTF8.GetString(keyBuf);
                    string? org = ChromiumSimpleCache.ExtractUsageOrganization(key);
                    if (org is null) continue;
                    if (!string.IsNullOrEmpty(expectedOrg) && !string.Equals(org, expectedOrg, StringComparison.OrdinalIgnoreCase)) continue;

                    stream.Position = 0;
                    byte[] all = new byte[stream.Length];
                    int total = 0;
                    while (total < all.Length)
                    {
                        int n = stream.Read(all, total, all.Length - total);
                        if (n <= 0) break;
                        total += n;
                    }
                    var entry = ChromiumSimpleCache.ParseEntry(all.AsSpan(0, total), DecompressZstd);
                    if (entry is null) continue;
                    if (!string.IsNullOrEmpty(expectedOrg) && !string.Equals(entry.OrganizationId, expectedOrg, StringComparison.OrdinalIgnoreCase)) continue;

                    var limits = AiUsageParsing.ReadClaudeLimits(entry.JsonBody);
                    if (limits.Count == 0) continue;

                    var takenAt = entry.ResponseDate ?? new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
                    var age = DateTimeOffset.UtcNow - takenAt;
                    if (age <= TimeSpan.FromMinutes(30))
                        return Healthy(ClaudeId, ClaudeName, plan, account, limits, "Live, via Claude app");
                    return null;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            return null;
        }, token);
    }

    /// <summary>
    /// The Claude desktop app writes plain usage percentages (no tokens) to plan-usage-history.json about every 15 minutes
    /// while it runs. The newest copy is used. Recent samples count as live; older ones (up to a week) are shown dated and
    /// as Offline so they never raise alerts, without the 5-hour figure once that window has surely passed.
    /// </summary>
    private static async Task<AiProviderSnapshot?> ClaudeAppReadingAsync(string plan, string account, CancellationToken token)
    {
        var path = NewestClaudeAppHistory();
        if (path is null) return null;
        string json;
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            json = await reader.ReadToEndAsync(token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("AiUsage", e);
            return null;
        }

        var now = DateTimeOffset.Now;
        if (AiUsageParsing.ReadClaudeAppHistory(json, now, ClaudeAppOldest) is not { } sample) return null;
        var age = now - sample.TakenAt;
        if (age <= ClaudeAppCurrent)
        {
            var gauges = sample.Gauges();
            return gauges.Count == 0 ? null : Healthy(ClaudeId, ClaudeName, plan, account, gauges, "Live, via Claude app");
        }

        var older = sample.Gauges(includeFiveHour: age <= FiveHours);
        if (older.Count == 0) return null;
        return new AiProviderSnapshot(ClaudeId, ClaudeName, plan, account, Bars(older), $"Claude app, {Clock(sample.TakenAt, now)}", false, AiProviderState.Offline, ClaudeAppOldHint);
    }

    private static string? NewestClaudeAppHistory()
    {
        const string fileName = "plan-usage-history.json";
        var places = new List<string>
        {
            Path.Combine(RoamingFolder, "Claude", fileName),
            Path.Combine(RoamingFolder, "Claude-3p", fileName),
        };
        try
        {
            string dataRoot = Path.Combine(LocalFolder, "Claude-Data");
            if (Directory.Exists(dataRoot)) places.AddRange(Directory.GetDirectories(dataRoot).Select(d => Path.Combine(d, fileName)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return places.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    // ---- Codex --------------------------------------------------------------------------------------------------------

    private const string CodexId = "codex", CodexName = "Codex";
    private const int RolloutTailBytes = 64 * 1024;

    private async Task<AiProviderSnapshot?> ReadCodexAsync(CancellationToken token)
    {
        string codexDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(HomeFolder, ".codex");
        string authPath = Path.Combine(codexDir, "auth.json");
        string sessionsDir = Path.Combine(codexDir, "sessions");
        if (!File.Exists(authPath) && !Directory.Exists(sessionsDir)) return null;

        string accessToken = "", accountId = "";
        using (var auth = LoadJson(authPath))
        {
            if (auth != null)
            {
                accessToken = StringAt(auth.RootElement, "tokens", "access_token") ?? "";
                accountId = StringAt(auth.RootElement, "tokens", "account_id") ?? "";
            }
        }

        // The ChatGPT usage service first; if it cannot answer, the newest rate-limit event Codex wrote to its session logs.
        var reading = await CodexOnlineAsync(accessToken, accountId, token);
        if (reading != null) return Healthy(CodexId, CodexName, reading.Plan, "", reading.Gauges);

        reading = await CodexFromLogsAsync(sessionsDir, token);
        if (reading != null) return Healthy(CodexId, CodexName, reading.Plan, "", reading.Gauges, "Live, from session log");

        return new AiProviderSnapshot(CodexId, CodexName, "", "", new List<AiUsageWindow>(), "No usage yet", false);
    }

    private async Task<PlanReading?> CodexOnlineAsync(string accessToken, string accountId, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(accessToken)) return null;
        var request = Get("https://chatgpt.com/backend-api/wham/usage", "Bearer " + accessToken);
        if (!string.IsNullOrWhiteSpace(accountId)) request.Headers.TryAddWithoutValidation("ChatGPT-Account-Id", accountId);
        try
        {
            var (code, body) = await FetchAsync(request, token);
            return (int)code is >= 200 and < 300 ? AiUsageParsing.ReadCodexUsage(body) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<PlanReading?> CodexFromLogsAsync(string sessionsDir, CancellationToken token)
    {
        var newest = new List<FileInfo>();
        string? codexHome = Path.GetDirectoryName(sessionsDir);
        if (!string.IsNullOrEmpty(codexHome))
        {
            string stateDb = Path.Combine(codexHome, "state_5.sqlite");
            if (File.Exists(stateDb))
            {
                try
                {
                    using var conn = new SqliteConnection($"Data Source={stateDb};Mode=ReadOnly;Pooling=False;");
                    await conn.OpenAsync(token);
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT rollout_path FROM threads WHERE archived = 0 ORDER BY updated_at DESC LIMIT 8";
                    await using var reader = await cmd.ExecuteReaderAsync(token);
                    while (await reader.ReadAsync(token))
                    {
                        if (!reader.IsDBNull(0))
                        {
                            string p = reader.GetString(0);
                            if (File.Exists(p)) newest.Add(new FileInfo(p));
                        }
                    }
                }
                catch (SqliteException) { }
            }
        }

        if (newest.Count == 0 && Directory.Exists(sessionsDir))
        {
            try
            {
                newest = new DirectoryInfo(sessionsDir).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                    .OrderByDescending(f => f.LastWriteTimeUtc).Take(4).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        if (newest.Count == 0) return null;

        foreach (var file in newest)
        {
            string tail;
            try
            {
                await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Seek(-Math.Min(stream.Length, RolloutTailBytes), SeekOrigin.End);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                tail = await reader.ReadToEndAsync(token);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }

            var lines = tail.Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                var line = lines[i];
                if (!line.Contains("token_count", StringComparison.Ordinal) || !line.Contains("rate_limits", StringComparison.Ordinal)) continue;
                if (AiUsageParsing.ReadCodexRolloutLine(line) is { } reading) return reading;
            }
        }
        return null;
    }

    // ---- Cursor -------------------------------------------------------------------------------------------------------

    private const string CursorId = "cursor", CursorName = "Cursor";
    private const string CursorRenewHint = "Start Cursor to renew its login.";
    private const string SealedTokenPrefix = "cursor-safe-storage:v1:";

    private async Task<AiProviderSnapshot?> ReadCursorAsync(CancellationToken token)
    {
        string cursorDir = Path.Combine(RoamingFolder, "Cursor");
        string databasePath = Path.Combine(cursorDir, "User", "globalStorage", "state.vscdb");
        if (!File.Exists(databasePath)) return null;

        string? accessToken, email, membership;
        try
        {
            // Large and held open by Cursor: three keys are read in place, never copied.
            using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False;");
            await connection.OpenAsync(token);
            accessToken = await StoredValueAsync(connection, "cursorAuth/accessToken", token);
            email = await StoredValueAsync(connection, "cursorAuth/cachedEmail", token);
            membership = await StoredValueAsync(connection, "cursorAuth/stripeMembershipType", token);
        }
        catch (SqliteException)
        {
            return Trouble(CursorId, CursorName, AiProviderState.Unreadable, "Database busy", "Cursor is holding its database right now. " + RetryHint);
        }

        string account = HideAddress(email);
        string plan = Capital(membership);
        accessToken = accessToken?.Trim();
        if (string.IsNullOrEmpty(accessToken))
            return Trouble(CursorId, CursorName, AiProviderState.SignedOut, NotSignedInStatus, "Sign in to Cursor to see your limits.", plan, account);

        if (accessToken.StartsWith(SealedTokenPrefix, StringComparison.Ordinal))
        {
            accessToken = OpenSealedSecret(accessToken[SealedTokenPrefix.Length..], Path.Combine(cursorDir, "Local State"));
            if (string.IsNullOrEmpty(accessToken))
                return Trouble(CursorId, CursorName, AiProviderState.Unreadable, "Login locked", "Cursor's protected login could not be opened for this Windows user.", plan, account);
        }

        var session = AiUsageParsing.ReadCursorSession(accessToken);
        if (session is null || !AiUsageParsing.IsCookieSafeToken(accessToken))
            return Trouble(CursorId, CursorName, AiProviderState.Unreadable, "Unknown login format", "Cursor's saved login is not in a form MochiDock understands.", plan, account);
        if (session.ExpiresAt <= DateTimeOffset.UtcNow.AddMinutes(1))
            return Trouble(CursorId, CursorName, AiProviderState.Expired, LoginExpiredStatus, CursorRenewHint, plan, account);

        var request = Get("https://cursor.com/api/usage-summary", null);
        request.Headers.TryAddWithoutValidation("Cookie", $"WorkosCursorSessionToken={session.UserId}%3A%3A{accessToken}");
        var (code, body) = await FetchAsync(request, token);
        if (RejectedAnswer(CursorId, CursorName, code, CursorRenewHint, plan, account) is { } rejected) return rejected;

        if (AiUsageParsing.ReadCursorSummary(body) is not { } reading)
            return Trouble(CursorId, CursorName, AiProviderState.Unreadable, "No limits reported", "Cursor's answer had no usage in it.", plan, account);
        return Healthy(CursorId, CursorName, reading.Plan.Length > 0 ? reading.Plan : plan, account, reading.Gauges);
    }

    private static async Task<string?> StoredValueAsync(SqliteConnection connection, string key, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM ItemTable WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        return (await command.ExecuteScalarAsync(token))?.ToString();
    }

    /// <summary>
    /// Opens a secret sealed with Electron safeStorage on Windows. Format "v10" | 12-byte nonce | AES-256-GCM ciphertext | 16-byte tag,
    /// keyed by Local State's os_crypt.encrypted_key ("DPAPI" + a blob only this Windows user can open). Without "v10" the whole
    /// value is a DPAPI blob. Returns null when anything does not fit.
    /// </summary>
    internal static string? OpenSealedSecret(string sealedBase64, string localStatePath)
    {
        try
        {
            var sealedBytes = AiUsageParsing.DecodeBase64Url(sealedBase64);
            if (sealedBytes is not { Length: > 0 }) return null;
            if (!sealedBytes.AsSpan().StartsWith("v10"u8))
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(sealedBytes, null, DataProtectionScope.CurrentUser));

            const int NonceSize = 12, TagSize = 16, Header = 3;
            if (sealedBytes.Length < Header + NonceSize + TagSize) return null;
            if (!File.Exists(localStatePath) || new FileInfo(localStatePath).Length > 1024 * 1024) return null;
            using var state = LoadJson(localStatePath);
            var wrappedKey = state is null ? null : AiUsageParsing.DecodeBase64Url(StringAt(state.RootElement, "os_crypt", "encrypted_key") ?? "");
            if (wrappedKey is null || wrappedKey.Length <= 5 || !wrappedKey.AsSpan().StartsWith("DPAPI"u8)) return null;
            byte[] key = ProtectedData.Unprotect(wrappedKey.AsSpan(5).ToArray(), null, DataProtectionScope.CurrentUser);

            var body = sealedBytes.AsSpan(Header);
            var plain = new byte[body.Length - NonceSize - TagSize];
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(body[..NonceSize], body[NonceSize..^TagSize], body[^TagSize..], plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // ---- Gemini CLI ---------------------------------------------------------------------------------------------------

    private const string GeminiId = "gemini", GeminiName = "Gemini CLI";
    private const string GeminiSignInHint = "Sign in with the Gemini CLI to see your limits.";
    private const string GeminiRenewHint = "Run the Gemini CLI to renew its login.";
    private const string GeminiPersonalHint = "Google reports Gemini CLI limits only for Workspace and enterprise accounts, not personal ones.";
    private const string CodeAssistBase = "https://cloudcode-pa.googleapis.com/v1internal";

    private async Task<AiProviderSnapshot?> ReadGeminiAsync(CancellationToken token)
    {
        string geminiDir = Path.Combine(Environment.GetEnvironmentVariable("GEMINI_CLI_HOME") ?? HomeFolder, ".gemini");
        string credsPath = Path.Combine(geminiDir, "oauth_creds.json");
        string settingsPath = Path.Combine(geminiDir, "settings.json");

        // API keys, Vertex and Cloud Shell sign-ins carry no plan limits to read.
        using (var settings = LoadJson(settingsPath))
        {
            string method = settings is null ? "" : StringAt(settings.RootElement, "security", "auth", "selectedType") ?? "";
            if (new[] { "api-key", "vertex", "cloud-shell" }.Any(kind => method.Contains(kind, StringComparison.OrdinalIgnoreCase))) return null;
        }
        if (!File.Exists(credsPath))
            return File.Exists(settingsPath) ? Trouble(GeminiId, GeminiName, AiProviderState.SignedOut, NotSignedInStatus, GeminiSignInHint) : null;

        string accessToken;
        DateTimeOffset? expiresAt = null;
        try
        {
            using var creds = JsonDocument.Parse(await File.ReadAllTextAsync(credsPath, token));
            accessToken = StringAt(creds.RootElement, "access_token") ?? "";
            if (LongAt(creds.RootElement, "expiry_date") is { } ms && ms > 0) expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(ms);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            return Trouble(GeminiId, GeminiName, AiProviderState.Unreadable, "Login unreadable", "The Gemini CLI's saved login file could not be read.");
        }
        if (string.IsNullOrWhiteSpace(accessToken)) return Trouble(GeminiId, GeminiName, AiProviderState.SignedOut, NotSignedInStatus, GeminiSignInHint);
        if (expiresAt is { } exp && exp <= DateTimeOffset.UtcNow) return Trouble(GeminiId, GeminiName, AiProviderState.Expired, LoginExpiredStatus, GeminiRenewHint);

        string bearer = "Bearer " + accessToken;
        var (loadCode, loadBody) = await FetchAsync(PostJson(CodeAssistBase + ":loadCodeAssist",
            """{"metadata":{"ideType":"IDE_UNSPECIFIED","platform":"PLATFORM_UNSPECIFIED","pluginType":"GEMINI"}}""", bearer), token);
        if (AiUsageParsing.IsPersonalGeminiRefusal(loadBody))
            return Trouble(GeminiId, GeminiName, AiProviderState.Disabled, "Unavailable", GeminiPersonalHint);
        if (RejectedAnswer(GeminiId, GeminiName, loadCode, GeminiRenewHint) is { } loadRejected) return loadRejected;

        var account = AiUsageParsing.ReadCodeAssistAccount(loadBody);
        string tier = account.Tier ?? "";
        if (string.IsNullOrEmpty(account.ProjectId))
            return Trouble(GeminiId, GeminiName, AiProviderState.Unreadable, "No Code Assist project", "Google reported no Code Assist project for this account.", tier);

        var (quotaCode, quotaBody) = await FetchAsync(PostJson(CodeAssistBase + ":retrieveUserQuota",
            JsonSerializer.Serialize(new { project = account.ProjectId }), bearer), token);
        if (AiUsageParsing.IsPersonalGeminiRefusal(quotaBody))
            return Trouble(GeminiId, GeminiName, AiProviderState.Disabled, "Unavailable", GeminiPersonalHint, tier);
        if (RejectedAnswer(GeminiId, GeminiName, quotaCode, GeminiRenewHint, tier) is { } quotaRejected) return quotaRejected;

        var gauges = AiUsageParsing.ReadGeminiQuota(quotaBody);
        return gauges.Count == 0
            ? Trouble(GeminiId, GeminiName, AiProviderState.Unreadable, "No limits reported", "Google listed no model limits for this account.", tier)
            : Healthy(GeminiId, GeminiName, tier, "", gauges);
    }

    // ---- GitHub Copilot ---------------------------------------------------------------------------------------------------

    private const string CopilotId = "copilot", CopilotName = "GitHub Copilot";

    private async Task<AiProviderSnapshot?> ReadCopilotAsync(CancellationToken token)
    {
        string copilotDir = Path.Combine(LocalFolder, "github-copilot");
        var files = new[] { "apps.json", "hosts.json" }.Select(f => Path.Combine(copilotDir, f)).Where(File.Exists).ToList();
        if (files.Count == 0) return null;

        string? oauthToken = null;
        foreach (var file in files)
        {
            using var doc = LoadJson(file);
            if (doc?.RootElement.ValueKind != JsonValueKind.Object) continue;
            oauthToken = doc.RootElement.EnumerateObject()
                .Select(entry => StringAt(entry.Value, "oauth_token"))
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
            if (oauthToken != null) break;
        }
        oauthToken ??= await ReadGitHubCliTokenAsync(token);
        if (oauthToken is null)
            return Trouble(CopilotId, CopilotName, AiProviderState.SignedOut, NotSignedInStatus, "Sign in to GitHub Copilot in your editor or run gh auth login.");

        var (code, body) = await FetchAsync(Get("https://api.github.com/copilot_internal/user", "token " + oauthToken), token);
        if (RejectedAnswer(CopilotId, CopilotName, code, "Sign in to GitHub Copilot again in your editor.") is { } rejected) return rejected;

        if (AiUsageParsing.ReadCopilot(body) is not { } reading)
            return Trouble(CopilotId, CopilotName, AiProviderState.Unreadable, "Answer unreadable", "GitHub's answer could not be read.");
        return Healthy(CopilotId, CopilotName, reading.Plan, "", reading.Gauges, reading.Gauges.Count > 0 ? LiveStatus : "No limits reported");
    }

    private static async Task<string?> ReadGitHubCliTokenAsync(CancellationToken token)
    {
        string? envToken = Environment.GetEnvironmentVariable("GH_TOKEN") ?? Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(envToken)) return envToken.Trim();

        string[] hostFiles =
        {
            Path.Combine(RoamingFolder, "GitHub CLI", "hosts.yml"),
            Path.Combine(HomeFolder, ".config", "gh", "hosts.yml")
        };
        foreach (var path in hostFiles)
        {
            try
            {
                if (File.Exists(path))
                {
                    string? parsed = AiProfileDiscovery.ParseGitHubHostsYmlToken(await File.ReadAllTextAsync(path, token));
                    if (!string.IsNullOrWhiteSpace(parsed)) return parsed;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var proc = DeElevatedProcessLauncher.LaunchDeElevatedWithOutput("gh", "auth token --hostname github.com");
            string? output = proc.StandardOutput != null ? await proc.StandardOutput.ReadToEndAsync(cts.Token) : null;
            await proc.WaitForExitAsync(cts.Token);
            string? trimmed = output?.Trim();
            return !string.IsNullOrWhiteSpace(trimmed) && !trimmed.Contains(' ') ? trimmed : null;
        }
        catch (Exception) { return null; }
    }

    // ---- Antigravity IDE ----------------------------------------------------------------------------------------------------

    private const string AntigravityId = "antigravity", AntigravityName = "Antigravity", AntigravityAccount = "This PC";
    private const string AntigravityStartHint = "Start Antigravity to update its quota.";

    // The card leaves out the shared Claude/GPT-OSS pool to stay compact.
    private const bool ShowAntigravityPartnerPool = false;

    private static string AntigravitySavedPath => Path.Combine(AppDataPaths.Local, "antigravity-last.json");

    private async Task<AiProviderSnapshot?> ReadAntigravityAsync(CancellationToken token)
    {
        string agentDir = Path.Combine(HomeFolder, ".gemini", "antigravity");
        string statePath = Path.Combine(RoamingFolder, "Antigravity IDE", "User", "globalStorage", "state.vscdb");
        var kept = LoadAntigravitySaved();
        if (!Directory.Exists(agentDir) && !File.Exists(statePath) && kept is null) return null;

        // While the IDE runs, its local language server answers instantly; otherwise try `agy usage --json` (de-elevated).
        if (await AntigravityLiveAsync(agentDir, token) is { } live)
            return SaveAndReturnAntigravity(live);
        if (await AntigravityCliAsync(token) is { } cli)
            return SaveAndReturnAntigravity(cli);
        return kept is not null
            ? AntigravityLastSeen(kept.Plan, kept.Gauges, kept.SeenAt)
            : await AntigravityFallbackAsync(statePath, token);
    }

    private static string? ResolveAgyCliPath()
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe");
        if (File.Exists(local)) return local;
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(dir, "agy.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private async Task<AntigravityLiveReading?> AntigravityCliAsync(CancellationToken token)
    {
        string? exe = ResolveAgyCliPath();
        if (exe == null) return null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            using var proc = DeElevatedProcessLauncher.LaunchDeElevatedWithOutput(exe, "usage --json");
            string? output = proc.StandardOutput != null ? await proc.StandardOutput.ReadToEndAsync(cts.Token) : null;
            await proc.WaitForExitAsync(cts.Token);
            return AiUsageParsing.ReadAntigravityCliUsage(output, DateTimeOffset.UtcNow, ShowAntigravityPartnerPool);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private AiProviderSnapshot SaveAndReturnAntigravity(AntigravityLiveReading live)
    {
        SaveAntigravityReading(new AntigravitySavedReading(DateTimeOffset.UtcNow, live.Plan, live.Gauges.ToList()));
        var (summary, breakdown) = ReadLocalTokenInfo(AntigravityId);
        return Healthy(AntigravityId, AntigravityName, live.Plan, AntigravityAccount, live.Gauges) with { TokenSummary = summary, ProjectBreakdown = breakdown };
    }

    private async Task<AiProviderSnapshot> AntigravityFallbackAsync(string statePath, CancellationToken token)
    {
        var stored = new List<QuotaGauge>();
        if (File.Exists(statePath))
        {
            try
            {
                using var connection = new SqliteConnection($"Data Source={statePath};Mode=ReadOnly;Pooling=False;");
                await connection.OpenAsync(token);
                var value = await StoredValueAsync(connection, "antigravityUnifiedStateSync.userStatus", token);
                stored = AiUsageParsing.ReadAntigravityStoredStatus(value, DateTimeOffset.UtcNow, ShowAntigravityPartnerPool);
            }
            catch (SqliteException e) { AppLog.Warn("AiUsage", e); }
        }
        if (stored.Count > 0) return AntigravityLastSeen("", stored, new DateTimeOffset(File.GetLastWriteTimeUtc(statePath), TimeSpan.Zero));
        var (summary, breakdown) = ReadLocalTokenInfo(AntigravityId);
        return Trouble(AntigravityId, AntigravityName, AiProviderState.Unreadable, "No quota found", "Start Antigravity IDE or agy CLI once so it saves its quota.", "", AntigravityAccount) with { TokenSummary = summary, ProjectBreakdown = breakdown };
    }

    private AiProviderSnapshot AntigravityLastSeen(string plan, IEnumerable<QuotaGauge> gauges, DateTimeOffset seenAt)
    {
        var now = DateTimeOffset.UtcNow;
        var (summary, breakdown) = ReadLocalTokenInfo(AntigravityId);
        return new AiProviderSnapshot(AntigravityId, AntigravityName, plan, AntigravityAccount, Bars(AiUsageParsing.AgeSavedGauges(gauges, now)),
            $"Last seen {Clock(seenAt, now)}", false, AiProviderState.LastSeen, AntigravityStartHint, summary, ProjectBreakdown: breakdown);
    }

    private static AntigravitySavedReading? LoadAntigravitySaved()
    {
        try { return File.Exists(AntigravitySavedPath) ? AntigravitySavedReading.Parse(File.ReadAllText(AntigravitySavedPath)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Written after each live read (at most once per reader spacing, so "Last seen" stays exact), through a temp file.
    private static void SaveAntigravityReading(AntigravitySavedReading reading)
    {
        try
        {
            Directory.CreateDirectory(AppDataPaths.Local);
            string temp = AntigravitySavedPath + ".tmp";
            File.WriteAllText(temp, reading.Serialize());
            File.Move(temp, AntigravitySavedPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("AiUsage", $"Antigravity reading not saved: {e.GetType().Name}");
        }
    }

    // The language server announces itself in daemon/hub_<port>.json (pid, httpPort, csrfToken) across IDE, agy CLI, and T3 Code ACP.
    private async Task<AntigravityLiveReading?> AntigravityLiveAsync(string agentDir, CancellationToken token)
    {
        var daemonDirs = new List<string>
        {
            Path.Combine(agentDir, "daemon"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "daemon"),
        };
        string t3Providers = Path.Combine(HomeFolder, ".t3", "userdata", "providers", "antigravity");
        if (Directory.Exists(t3Providers))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(t3Providers))
                    daemonDirs.Add(Path.Combine(dir, "daemon"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        var hubs = new List<FileInfo>();
        foreach (var dir in daemonDirs)
        {
            if (!Directory.Exists(dir)) continue;
            try { hubs.AddRange(new DirectoryInfo(dir).GetFiles("hub_*.json")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        hubs = hubs.OrderByDescending(f => f.LastWriteTimeUtc).Take(8).ToList();

        foreach (var hub in hubs)
        {
            int port;
            string csrf;
            using (var doc = LoadJson(hub.FullName))
            {
                if (doc is null) continue;
                var root = doc.RootElement;
                if (LongAt(root, "httpPort") is not { } p || p is < 1 or > 65535) continue;
                if (StringAt(root, "csrfToken") is not { Length: > 0 } t) continue;
                // A file left behind by an IDE that has exited points at nothing.
                if (LongAt(root, "pid") is { } pid && !IsRunning(pid)) continue;
                (port, csrf) = ((int)p, t);
            }

            var statusBody = await AskLanguageServerAsync(port, csrf, "GetUserStatus", """{"metadata":{"ideName":"antigravity","extensionName":"antigravity"}}""", token);
            if (statusBody is null || AiUsageParsing.ReadAntigravityLive(statusBody, DateTimeOffset.UtcNow, ShowAntigravityPartnerPool) is not { } live) continue;

            // The quota summary has the 7-day and 5-hour limits of the IDE's usage panel; per-model figures are the fallback.
            var summaryBody = await AskLanguageServerAsync(port, csrf, "RetrieveUserQuotaSummary", "{}", token);
            var summary = summaryBody is null ? new List<QuotaGauge>() : AiUsageParsing.ReadAntigravityQuotaSummary(summaryBody, DateTimeOffset.UtcNow, ShowAntigravityPartnerPool);
            return summary.Count > 0 ? live with { Gauges = summary } : live;
        }
        return null;
    }

    private async Task<string?> AskLanguageServerAsync(int port, string csrf, string method, string json, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var request = PostJson($"http://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}", json);
        request.Headers.TryAddWithoutValidation("x-codeium-csrf-token", csrf);
        request.Headers.TryAddWithoutValidation("Connect-Protocol-Version", "1");
        try
        {
            var (code, body) = await FetchAsync(request, deadline.Token);
            return (int)code is >= 200 and < 300 ? body : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !token.IsCancellationRequested)
        {
            return null;
        }
    }

    private readonly Dictionary<string, (DateTime LastWriteUtc, long Length, AiTokenTotals Today, AiTokenTotals Week)> _tokenFileCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Scans recent (7-day) local CLI JSONL session logs for Claude Code, Codex, or Antigravity/T3 and formats a compact token summary.</summary>
    private string ReadLocalTokenSummary(string providerId) => ReadLocalTokenInfo(providerId).Summary;

    private (string Summary, IReadOnlyList<AiProjectUsageRow> Breakdown) ReadLocalTokenInfo(string providerId)
    {
        var dirs = new List<string>();
        Func<string, (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)?> parser;
        switch (providerId)
        {
            case ClaudeId:
                string claudeDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(HomeFolder, ".claude");
                dirs.Add(Path.Combine(claudeDir, "projects"));
                parser = AiTokenUsage.ParseClaudeEntry;
                break;
            case CodexId:
                string codexDir = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(HomeFolder, ".codex");
                dirs.Add(Path.Combine(codexDir, "sessions"));
                parser = line => AiTokenUsage.ParseCodexLine(line) is { } p ? (p.Timestamp, p.Tokens, (string?)null) : null;
                break;
            case AntigravityId:
                dirs.Add(Path.Combine(HomeFolder, ".gemini", "antigravity"));
                dirs.Add(Path.Combine(HomeFolder, ".t3", "userdata", "providers", "antigravity"));
                parser = line => AiTokenUsage.ParseAntigravityLine(line) is { } p ? (p.Timestamp, p.Tokens, (string?)null) : null;
                break;
            default:
                return ("", Array.Empty<AiProjectUsageRow>());
        }

        var nowUtc = DateTime.UtcNow;
        var weekCutoffUtc = nowUtc.AddDays(-7);
        var todayUtcStart = DateTime.Today.ToUniversalTime();

        var files = new List<FileInfo>();
        foreach (var root in dirs)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                IEnumerable<string> scanRoots = providerId == CodexId
                    ? RecentCodexSessionDirs(root, nowUtc, 8)
                    : new[] { root };
                foreach (var scanRoot in scanRoots)
                {
                    foreach (var path in EnumerateJsonlFiles(scanRoot, providerId == AntigravityId))
                    {
                        try
                        {
                            var info = new FileInfo(path);
                            if (info.LastWriteTimeUtc >= weekCutoffUtc && info.Length is > 0 and <= 4 * 1024 * 1024)
                                files.Add(info);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                        if (files.Count >= 120) break;
                    }
                    if (files.Count >= 120) break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        var today = default(AiTokenTotals);
        var week = default(AiTokenTotals);
        var byProject = new List<(string Project, long TodayTokens, long WeekTokens)>();
        foreach (var file in files.OrderByDescending(f => f.LastWriteTimeUtc).Take(60))
        {
            AiTokenTotals fileToday, fileWeek;
            if (_tokenFileCache.TryGetValue(file.FullName, out var cached) &&
                cached.LastWriteUtc == file.LastWriteTimeUtc &&
                cached.Length == file.Length)
            {
                fileToday = cached.Today;
                fileWeek = cached.Week;
            }
            else
            {
                try
                {
                    using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(stream);
                    (fileToday, fileWeek) = AiTokenUsage.SumLines(ReadLines(reader), parser, file.LastWriteTimeUtc, todayUtcStart, weekCutoffUtc);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                _tokenFileCache[file.FullName] = (file.LastWriteTimeUtc, file.Length, fileToday, fileWeek);
            }

            today = today.Add(fileToday);
            week = week.Add(fileWeek);
            long tSum = fileToday.InputTokens + fileToday.OutputTokens;
            long wSum = fileWeek.InputTokens + fileWeek.OutputTokens;
            if (tSum > 0 || wSum > 0)
            {
                string projFolder = ProjectFolderForLog(providerId, file, dirs);
                byProject.Add((projFolder, tSum, wSum));
            }
        }

        return (AiTokenUsage.FormatSummary(today, week), AiProjectAttribution.Rollup(byProject));
    }

    private static readonly HashSet<string> SkippedAntigravityDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        "browser_recordings", "scratch", "code_tracker", "implicit"
    };

    private static IEnumerable<string> RecentCodexSessionDirs(string sessionsRoot, DateTime nowUtc, int days)
    {
        var dirs = new List<string>();
        var today = nowUtc.ToLocalTime().Date;
        for (int i = 0; i < days; i++)
        {
            var d = today.AddDays(-i);
            string p = Path.Combine(sessionsRoot, d.ToString("yyyy", CultureInfo.InvariantCulture), d.ToString("MM", CultureInfo.InvariantCulture), d.ToString("dd", CultureInfo.InvariantCulture));
            if (Directory.Exists(p)) dirs.Add(p);
        }
        return dirs.Count > 0 ? dirs : new[] { sessionsRoot };
    }

    private static IEnumerable<string> EnumerateJsonlFiles(string root, bool skipAntigravityNoise)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            string current = stack.Pop();
            IEnumerable<string> subdirs;
            IEnumerable<string> files;
            try { subdirs = Directory.EnumerateDirectories(current); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var sub in subdirs)
            {
                if (skipAntigravityNoise && SkippedAntigravityDirs.Contains(Path.GetFileName(sub))) continue;
                stack.Push(sub);
            }
            try { files = Directory.EnumerateFiles(current, "*.jsonl"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var f in files) yield return f;
        }
    }

    private static string ProjectFolderForLog(string providerId, FileInfo file, IReadOnlyList<string> roots)
    {
        if (providerId == ClaudeId)
        {
            foreach (var root in roots)
            {
                if (file.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    string rel = Path.GetRelativePath(root, file.FullName);
                    int sep = rel.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
                    if (sep > 0) return rel[..sep];
                }
            }
        }
        return file.Directory?.Name ?? "Unknown";
    }

    private static IEnumerable<string> ReadLines(StreamReader reader)
    {
        string? line;
        while ((line = reader.ReadLine()) != null) yield return line;
    }

    private static bool IsRunning(long pid)
    {
        if (pid is <= 0 or > int.MaxValue) return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return !process.HasExited;
        }
        catch (Exception) { return false; }
    }
}
