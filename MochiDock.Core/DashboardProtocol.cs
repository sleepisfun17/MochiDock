using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MochiDock.Core;

// The local dashboard protocol (for WigiDash, Stream Deck, Rainmeter or a script): newline-delimited UTF-8 JSON over the local named pipe \\.\pipe\MochiDock.Dashboard.
// Outbound, MochiDock sends one "state" object per line; inbound, the client sends one command object per line and gets an "ack".
// Pure code (no pipes, no WPF), so the wire format is unit-tested in MochiDock.Tests.

/// <summary><paramref name="ArtId"/> names the picture and changes with it; null without one. See <see cref="DashboardLine"/>.</summary>
public sealed record DashboardMedia(bool IsPlaying, string Title, string Artist, string Album, double PositionSec, double DurationSec, string? ThumbnailBase64,
    string? ArtId = null);

/// <summary>Null values mean "no reading", never zero: GPU load is null without a GPU counter, RAM is null before the first sample.</summary>
public sealed record DashboardSystem(double? CpuPercent, double? GpuPercent, double? RamUsedGb, double? RamTotalGb, int? VolumePercent, bool? IsMuted);

public sealed record DashboardStatus(string ActiveMode, int NotificationCount, string HeadlineText);

public sealed record DashboardWeather(double? TempC, string Condition, string IconKind, string City);

/// <summary>One FX pair as the FX card shows it: the latest value and its 24-hour change in percent (null when unknown).</summary>
public sealed record DashboardFxPair(string Pair, double? Value, double? ChangePercent);

/// <summary>The pairs chosen in MochiDock's FX settings, in card order; Value is null until the first quote arrives.</summary>
public sealed record DashboardFx(string SelectedPair, IReadOnlyList<DashboardFxPair> Pairs, DashboardFxChart? Chart = null);

/// <summary>
/// History of the pair a dashboard asked for with "fx:chart:&lt;pair&gt;:&lt;span&gt;": values oldest first, at most
/// <see cref="DashboardProtocol.MaxChartPoints"/>, rounded like the quotes; From/To are the first and last bar times (ISO 8601).
/// Low/Avg/High are over every bar, not only the sampled ones, so they match the FX card.
/// </summary>
public sealed record DashboardFxChart(string Pair, string Span, IReadOnlyList<double> Values, string From, string To,
    double Low, double Avg, double High);

public sealed record DashboardPrayer(string NextName, string NextTime, int? MinutesLeft, string City);

public sealed record DashboardToday(int TotalCount, string? NextTime, string? NextTitle, string? SecondTime, string? SecondTitle);

/// <summary>One usage window of an AI provider ("5h", "Weekly"): used share 0-1 and the reset text the AI card shows.</summary>
public sealed record DashboardAiWindow(string Label, double UsedRatio, string ResetsIn);

/// <summary>An AI provider as the AI card shows it. State is AiProviderState's name ("Ok", "SignedOut", "Offline", ...).</summary>
public sealed record DashboardAiProvider(string Name, string Plan, string State, IReadOnlyList<DashboardAiWindow> Windows);

/// <summary>AI usage per visible provider, most headroom first; Updated is the card's "updated" text ("" before the first read).</summary>
public sealed record DashboardAi(string Updated, IReadOnlyList<DashboardAiProvider> Providers);

/// <summary>Phase is "Stopped", "Working", "Break" or "Paused"; times are whole seconds.</summary>
public sealed record DashboardPomodoro(string Phase, int RemainingSec, int TotalSec);

public sealed record DashboardState(
    DashboardMedia Media,
    DashboardSystem System,
    DashboardStatus Status,
    DashboardWeather? Weather = null,
    DashboardFx? Fx = null,
    DashboardPrayer? Prayer = null,
    DashboardToday? Today = null,
    DashboardAi? Ai = null,
    DashboardPomodoro? Pomodoro = null,
    DashboardAgents? Agents = null)
{
    [JsonPropertyOrder(-1)]
    public string Type => "state";
}

/// <summary>
/// One state ready to send: with the album art, or without it for a client that asked for "art_once" and already has this picture
/// (thumbnailBase64 is then null while artId still names it). The art is most of a state's size.
/// </summary>
public sealed class DashboardLine
{
    readonly Lazy<string> _full;

    public DashboardLine(string line) { WithoutArt = line; ArtId = ""; _full = new Lazy<string>(line); }

    public DashboardLine(DashboardState state)
    {
        ArtId = state.Media.ThumbnailBase64 is { Length: > 0 } ? state.Media.ArtId ?? "" : "";
        // Without an id a client could not tell which picture is meant, so such a state is only ever sent whole.
        WithoutArt = DashboardProtocol.Serialize(ArtId.Length > 0 ? state with { Media = state.Media with { ThumbnailBase64 = null } } : state);
        string whole = WithoutArt;
        _full = ArtId.Length > 0 ? new Lazy<string>(() => DashboardProtocol.Serialize(state)) : new Lazy<string>(whole);
    }

    /// <summary>Also what tells two states apart: a new picture has a new id.</summary>
    public string WithoutArt { get; }
    public string ArtId { get; }

    public string For(bool artOnce, string lastArtId) =>
        artOnce && ArtId.Length > 0 && ArtId == lastArtId ? WithoutArt : _full.Value;
}

public enum DashboardCommandKind { PlayPause, NextTrack, PrevTrack, ToggleMute, SetVolume, CustomAction, ArtOnce }

public sealed record DashboardCommand(DashboardCommandKind Kind, int? Value = null, string? ActionId = null);

public static class DashboardProtocol
{
    public const string PipeName = "MochiDock.Dashboard";

    /// <summary>Longest inbound line accepted; a client that sends more without a newline is disconnected.</summary>
    public const int MaxCommandLineBytes = 4096;

    /// <summary>Longest edge of the album art sent as thumbnailBase64.</summary>
    public const int ThumbnailMaxEdge = 160;

    /// <summary>The bridge samples the dock at most this often (about 6-7 states a second) and sends only when something changed.</summary>
    public static readonly TimeSpan MinSendInterval = TimeSpan.FromMilliseconds(150);

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
    };

    /// <summary>One line of JSON, without the trailing newline. System.Text.Json escapes control characters, so the line never contains '\n'.</summary>
    public static string Serialize(DashboardState state) => JsonSerializer.Serialize(state, Json);

    public static string Ack(string command, bool ok, string? error = null) =>
        JsonSerializer.Serialize(new { type = "ack", command, ok, error }, Json);

    /// <summary>Rounds the position so a playing track changes the state about every 0.1 s, not every tick.</summary>
    public static double RoundSeconds(double seconds) => double.IsFinite(seconds) && seconds > 0 ? Math.Round(seconds, 1) : 0;

    public static double? RoundOne(double? value) => value is { } v && double.IsFinite(v) ? Math.Round(v, 1) : null;

    /// <summary>
    /// Parses one inbound line. Accepted: {"cmd":"play_pause"}, "next_track", "prev_track", "toggle_mute", "art_once" (see DashboardLine),
    /// {"cmd":"set_volume","value":0-100} and {"cmd":"custom_action","actionId":"..."}. "type" is accepted as an alias of "cmd".
    /// </summary>
    public static bool TryParseCommand(string? line, out DashboardCommand? command, out string error)
    {
        command = null;
        error = "";
        if (string.IsNullOrWhiteSpace(line)) { error = "empty line"; return false; }
        if (line.Length > MaxCommandLineBytes) { error = "line too long"; return false; }
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = "not a JSON object"; return false; }
            string? name = ReadString(root, "cmd") ?? ReadString(root, "type");
            switch (name?.Trim().ToLowerInvariant())
            {
                case "play_pause": command = new(DashboardCommandKind.PlayPause); return true;
                case "next_track": command = new(DashboardCommandKind.NextTrack); return true;
                case "prev_track": command = new(DashboardCommandKind.PrevTrack); return true;
                case "toggle_mute": command = new(DashboardCommandKind.ToggleMute); return true;
                case "art_once": command = new(DashboardCommandKind.ArtOnce); return true;
                case "set_volume":
                    if (!TryReadVolume(root, out int volume)) { error = "set_volume needs a numeric value 0-100"; return false; }
                    command = new(DashboardCommandKind.SetVolume, Value: volume);
                    return true;
                case "custom_action":
                    string? id = ReadString(root, "actionId")?.Trim();
                    if (string.IsNullOrEmpty(id) || id.Length > 128) { error = "custom_action needs an actionId"; return false; }
                    command = new(DashboardCommandKind.CustomAction, ActionId: id);
                    return true;
                case null or "": error = "missing cmd"; return false;
                default: error = "unknown cmd"; return false;
            }
        }
        catch (JsonException) { error = "invalid JSON"; return false; }
    }

    /// <summary>The command name echoed in an ack; a bounded, printable copy of what the client sent.</summary>
    public static string CommandName(string? line)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(line) || line.Length > MaxCommandLineBytes) return "";
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return "";
            var name = ReadString(doc.RootElement, "cmd") ?? ReadString(doc.RootElement, "type") ?? "";
            return name.Length > 64 ? name[..64] : name;
        }
        catch (JsonException) { return ""; }
    }

    static string? ReadString(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static bool TryReadVolume(JsonElement root, out int volume)
    {
        volume = 0;
        if (!root.TryGetProperty("value", out var value)) return false;
        double raw;
        if (value.ValueKind == JsonValueKind.Number) raw = value.GetDouble();
        else if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) raw = parsed;
        else return false;
        if (!double.IsFinite(raw)) return false;
        volume = (int)Math.Round(Math.Clamp(raw, 0, 100));
        return true;
    }

    /// <summary>
    /// Custom action ids the dock understands: "show:&lt;Card&gt;" (Media, Hardware, Weather, ... as in IslandCardType, ignoring case)
    /// "agent:open:&lt;id&gt;" / "agent:dismiss:&lt;id&gt;" (see DashboardAgentList), "clear_media", "pomodoro:toggle" (start 25 min / pause / resume), "pomodoro:reset" and "fx:chart:&lt;pair&gt;:&lt;7D|1M|1Y&gt;" / "fx:chart:off".
    /// Returns the card name for "show:", null otherwise.
    /// </summary>
    public static string? ShowCardTarget(string actionId) =>
        actionId.StartsWith("show:", StringComparison.OrdinalIgnoreCase) && actionId.Length > 5 ? actionId[5..].Trim() : null;

    public const int MaxChartPoints = 96;

    /// <summary>
    /// Parses "fx:chart:USD/JPY:1M" into ("USD/JPY", "1M"); "fx:chart:off" gives ("", ""). Null when the id is not an FX chart request.
    /// </summary>
    public static (string Pair, string Span)? FxChartTarget(string actionId)
    {
        const string prefix = "fx:chart:";
        if (!actionId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string rest = actionId[prefix.Length..].Trim();
        if (rest.Equals("off", StringComparison.OrdinalIgnoreCase)) return ("", "");
        int colon = rest.LastIndexOf(':');
        if (colon <= 0 || colon == rest.Length - 1) return null;
        string pair = rest[..colon].Trim().ToUpperInvariant(), span = rest[(colon + 1)..].Trim().ToUpperInvariant();
        if (pair.Length is 0 or > 16 || span is not ("7D" or "1M" or "1Y")) return null;
        return (pair, span);
    }

    /// <summary>Evenly picks at most <paramref name="max"/> values, always keeping the first and the last.</summary>
    public static IReadOnlyList<double> Downsample(IReadOnlyList<double> values, int max)
    {
        if (values.Count <= max || max < 2) return values.ToArray();
        var result = new double[max];
        for (int i = 0; i < max; i++)
            result[i] = values[(int)Math.Round(i * (values.Count - 1) / (double)(max - 1))];
        return result;
    }
}