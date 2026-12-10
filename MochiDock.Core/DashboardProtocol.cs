using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MochiDock.Core;

// The local dashboard protocol (for WigiDash, Stream Deck, Rainmeter or a script): newline-delimited UTF-8 JSON over the local named pipe \\.\pipe\MochiDock.Dashboard.
// Outbound, MochiDock sends one "state" object per line; inbound, the client sends one command object per line and gets an "ack".
// Pure code (no pipes, no WPF), so the wire format is unit-tested in MochiDock.Tests.

public sealed record DashboardMedia(bool IsPlaying, string Title, string Artist, string Album, double PositionSec, double DurationSec, string? ThumbnailBase64);

/// <summary>Null values mean "no reading", never zero: GPU load is null without a GPU counter, RAM is null before the first sample.</summary>
public sealed record DashboardSystem(double? CpuPercent, double? GpuPercent, double? RamUsedGb, double? RamTotalGb, int? VolumePercent, bool? IsMuted);

public sealed record DashboardStatus(string ActiveMode, int NotificationCount, string HeadlineText);

public sealed record DashboardState(DashboardMedia Media, DashboardSystem System, DashboardStatus Status)
{
    [JsonPropertyOrder(-1)]
    public string Type => "state";
}

public enum DashboardCommandKind { PlayPause, NextTrack, PrevTrack, ToggleMute, SetVolume, CustomAction }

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
    /// Parses one inbound line. Accepted: {"cmd":"play_pause"}, "next_track", "prev_track", "toggle_mute",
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
    /// and "clear_media". Returns the card name for "show:", null otherwise.
    /// </summary>
    public static string? ShowCardTarget(string actionId) =>
        actionId.StartsWith("show:", StringComparison.OrdinalIgnoreCase) && actionId.Length > 5 ? actionId[5..].Trim() : null;
}
