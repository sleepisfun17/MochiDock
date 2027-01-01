using System.Text.Json;
using System.Text.Json.Nodes;

namespace MochiDock.Core;

/// <summary>
/// The portable export file (Settings &gt; Data &amp; diagnostics): settings without secrets, the task list, and in a part of their own
/// the values that only make sense on the PC that wrote them. Pure JSON logic; reading and writing files is done by the app.
/// </summary>
public static class SettingsTransfer
{
    /// <summary>Format marker of the export file. A plain settings.json (exports before this format) has no marker.</summary>
    public const string Format = "MochiDock-export/1";
    const string FormatPrefix = "MochiDock-export/";

    /// <summary>
    /// Settings keys (as serialized in settings.json) that are never exported and that an import never overwrites: secrets, and values
    /// that only record what this installation did or how Windows is set up.
    /// </summary>
    public static IReadOnlyList<string> NeverKeys { get; } =
    [
        "RemoteWebhookToken", "PrivacyScreenPinHash", "StartWithWindows", "SnoozeUntilTicks",
        "LastUpdateCheckUtc", "LastAnnouncedUpdate", "DismissedUpdateVersion", "LastSeenVersion",
        "SettingsWindowWidth", "SettingsWindowHeight",
    ];

    /// <summary>
    /// Keys tied to this PC's monitors, files, ports or devices. They are exported in their own part of the file, which is only read
    /// back on the PC that wrote it; any other PC keeps its own values.
    /// </summary>
    public static IReadOnlyList<string> ThisPcKeys { get; } =
    [
        "TargetMonitor", "TopMargin", "GamingTopOffset", "IslandHorizontalRatio", "PreferredGamingResolution",
        "PrayerAudioWavPath", "DownloadDirectory", "MyDaysFolder", "LinkedGroups", "GowaPort", "WebhookPort", "EnableDashboardPipe",
        "PowerComponents", "HiddenDeviceBatteryKeys", "AudioCycleDeviceIds", "PinnedAppVolumes", "CompanionLeft", "CompanionTop",
        "PrivacyScreenOtherDisplays", "DeskScenes", "TaskbarMonitor", "TaskbarOffsetPx", "TaskbarLeftOffsetPx", "TaskbarVerticalOffsetPx",
        "PerformanceMode",
    ];

    /// <summary>Everything another PC's export never changes here.</summary>
    public static IReadOnlyList<string> LocalOnlyKeys { get; } = [.. NeverKeys, .. ThisPcKeys];

    /// <summary>The taskbar's items and look. Exports made before 0.27.1 left them out; importing such a file keeps what this PC has.</summary>
    public static IReadOnlyList<string> TaskbarKeys { get; } =
    [
        "TaskbarShowCpuLoad", "TaskbarShowCpuTemp", "TaskbarShowGpuLoad", "TaskbarShowGpuTemp",
        "TaskbarShowMemory", "TaskbarShowDisk", "TaskbarShowUpload", "TaskbarShowDownload",
        "TaskbarShowPrayer", "TaskbarShowWeatherTemp", "TaskbarShowWeatherWind", "TaskbarShowWeatherGusts",
        "TaskbarBlockOrder", "TaskbarBlockZones", "TaskbarPlacement",
        "TaskbarFontFamily", "TaskbarFontSize", "TaskbarFontBold", "TaskbarBlockSpacing", "TaskbarStableWidth",
        "TaskbarLabelColor", "TaskbarValueColor", "TaskbarNetworkArrows", "TaskbarNetworkUnit",
        "TaskbarCompactLabels", "TaskbarRefreshSeconds", "TaskbarBatteryLayout",
        "TaskbarPrayerDisplay", "TaskbarPrayerApproachMinutes", "TaskbarPrayerElapsedMinutes", "TaskbarPrayerAlternateSeconds", "TaskbarPrayerAlertStyle", "TaskbarWeatherIcon",
        "ShowDeviceBatteriesOnTaskbar", "ShowDeviceBatteryBackground",
    ];

    /// <summary>Present and true in every settings file that holds the current taskbar keys.</summary>
    const string TaskbarMarker = "TaskbarItemsMigrated";

    private static readonly string[] LegacyTaskbarKeys =
    [
        "TaskbarShowSystem", "TaskbarShowMemoryDisk", "TaskbarShowNetwork", "TaskbarShowWeather",
    ];

    /// <summary>Whether these settings bring their own taskbar (an export from 0.27.1 on, or a whole settings.json).</summary>
    public static bool HasTaskbar(JsonObject settings) =>
        settings.TryGetPropertyValue(TaskbarMarker, out var node) && node is JsonValue value && value.TryGetValue<bool>(out bool on) && on;

    /// <summary>Removes the local-only keys from <paramref name="settings"/> and returns it.</summary>
    public static JsonObject Strip(JsonObject settings)
    {
        foreach (var key in LocalOnlyKeys) settings.Remove(key);
        foreach (var key in LegacyTaskbarKeys) settings.Remove(key);
        return settings;
    }

    /// <summary>
    /// Gives <paramref name="imported"/> this PC's value for every local-only key, taken from <paramref name="current"/>, or from
    /// <paramref name="thisPc"/> (see <see cref="ReadThisPc"/>) where the file was written on this PC. A key neither has is removed,
    /// so the setting falls back to its default. A file without the taskbar keeps the current one. Returns <paramref name="imported"/>.
    /// </summary>
    public static JsonObject Merge(JsonObject imported, JsonObject? current, JsonObject? thisPc = null)
    {
        void Take(string key, JsonObject? from)
        {
            imported.Remove(key);
            if (from != null && from.TryGetPropertyValue(key, out var value)) imported[key] = value?.DeepClone();
        }
        foreach (var key in NeverKeys) Take(key, current);
        foreach (var key in ThisPcKeys) Take(key, thisPc?.ContainsKey(key) == true ? thisPc : current);

        bool ownTaskbar = HasTaskbar(imported);
        if (!ownTaskbar)
            foreach (var key in TaskbarKeys.Append(TaskbarMarker)) Take(key, current);
        bool migrated = ownTaskbar || (current != null && HasTaskbar(current));
        foreach (var key in LegacyTaskbarKeys) Take(key, migrated ? null : current);
        return imported;
    }

    /// <summary>
    /// Builds the export document from the current settings (copies are stripped) and the task list. With a <paramref name="pcId"/> the
    /// values of <see cref="ThisPcKeys"/> are added in a part of their own, marked with it.
    /// </summary>
    public static JsonObject BuildExport(JsonObject settings, JsonArray tasks, string pcId = "")
    {
        var export = new JsonObject
        {
            ["format"] = Format,
            ["settings"] = Strip((JsonObject)settings.DeepClone()),
            ["tasks"] = tasks.DeepClone(),
        };
        if (pcId.Length > 0)
        {
            var values = new JsonObject();
            foreach (var key in ThisPcKeys)
                if (settings.TryGetPropertyValue(key, out var value)) values[key] = value?.DeepClone();
            export["thisPc"] = new JsonObject { ["id"] = pcId, ["settings"] = values };
        }
        return export;
    }

    /// <summary>The part of an export with the PC's own values, or null when another PC (or an older version) wrote the file.</summary>
    public static JsonObject? ReadThisPc(string json, string pcId)
    {
        if (pcId.Length == 0) return null;
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject;
        if (root?["thisPc"] is not JsonObject part || part["id"] is not JsonValue id || !id.TryGetValue<string>(out var written) ||
            !string.Equals(written, pcId, StringComparison.Ordinal) || part["settings"] is not JsonObject settings) return null;
        part.Remove("settings");
        return settings;
    }

    /// <summary>
    /// Reads an export file or an older plain settings.json. Returns the settings object and the tasks (null for a plain
    /// settings.json, which carries none). Throws <see cref="JsonException"/> for anything else.
    /// </summary>
    public static (JsonObject Settings, JsonArray? Tasks) Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })
                   as JsonObject ?? throw new JsonException("Settings must be an object.");
        if (!root.TryGetPropertyValue("format", out var formatNode))
            return (root, null);

        string? format = formatNode is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        if (format == null || !format.StartsWith(FormatPrefix, StringComparison.Ordinal))
            throw new JsonException("This is not a MochiDock export file.");
        if (format != Format)
            throw new JsonException("This export was made by a newer MochiDock. Update MochiDock and try again.");
        if (root["settings"] is not JsonObject settings)
            throw new JsonException("The export file has no settings.");

        JsonArray? tasks = null;
        if (root.TryGetPropertyValue("tasks", out var tasksNode) && tasksNode != null)
        {
            tasks = tasksNode as JsonArray ?? throw new JsonException("Tasks in the export file must be a list.");
            if (tasks.Any(t => t is not JsonObject)) throw new JsonException("Every task in the export file must be an object.");
        }
        // Detach both so callers can modify them or attach them elsewhere.
        root.Remove("settings");
        if (tasks != null) root.Remove("tasks");
        return (settings, tasks);
    }

    /// <summary>
    /// Merges imported items into local ones by id: an imported item replaces the local item with the same id (in place),
    /// local items missing from the import are kept, and imported items new to this PC come first, in file order.
    /// Ids compare ordinally; when the import repeats an id, its last item wins.
    /// </summary>
    public static List<T> MergeById<T>(IEnumerable<T> local, IEnumerable<T> imported, Func<T, string> id)
    {
        var incoming = new Dictionary<string, T>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var item in imported)
        {
            string key = id(item);
            if (!incoming.ContainsKey(key)) order.Add(key);
            incoming[key] = item;
        }

        var localList = local.ToList();
        var localIds = new HashSet<string>(localList.Select(id), StringComparer.Ordinal);
        var result = order.Where(k => !localIds.Contains(k)).Select(k => incoming[k]).ToList();
        result.AddRange(localList.Select(item => incoming.TryGetValue(id(item), out var replacement) ? replacement : item));
        return result;
    }
}
