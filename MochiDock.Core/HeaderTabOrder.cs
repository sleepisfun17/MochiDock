namespace MochiDock.Core;

public enum HeaderTabId
{
    Stats,
    Weather,
    Focus,
    Prayer,
    FileShelf,
    Clipboard,
    Today,
    Countdowns,
    Week,
    Room,
    Games,
    AiUsage,
    Script,
    Downloads,
    FxRates,
    QuickControls,
}

public sealed record HeaderTabDescriptor(
    HeaderTabId Id,
    string Label,
    string Description,
    string SettingPropertyName);

/// <summary>
/// Pure policy for the 16 toggleable feature tabs in the dock header: canonical descriptors,
/// persisted-order normalization, move/reorder helpers, and default-order detection.
/// Media and conditional notification tabs (WhatsApp, Email, Discord, Apps) stay pinned at the front.
/// </summary>
public static class HeaderTabOrder
{
    public static IReadOnlyList<HeaderTabDescriptor> All { get; } =
    [
        new(HeaderTabId.Stats, "Stats", "Hardware stats, battery and games readout.", "ShowStatsTab"),
        new(HeaderTabId.Weather, "Weather", "Current weather and forecast.", "ShowWeatherTab"),
        new(HeaderTabId.Focus, "Focus", "Focus timer.", "ShowPomodoroTab"),
        new(HeaderTabId.Prayer, "Prayer", "Prayer times tab and prayer reminders.", "EnablePrayerTimes"),
        new(HeaderTabId.FileShelf, "File shelf", "Temporary shelf for files and phone drops.", "ShowFileShelfTab"),
        new(HeaderTabId.Clipboard, "Clipboard", "Clipboard history.", "ShowClipboardTab"),
        new(HeaderTabId.Today, "Today", "The calendar, the day's agenda and your tasks.", "ShowTodayTab"),
        new(HeaderTabId.Countdowns, "Countdowns", "Countdowns to all-day events from your linked calendars, and daily habits to tick off.", "ShowCountdownsTab"),
        new(HeaderTabId.Week, "Week", "Week in review: focus, tasks, meetings, games and messages.", "ShowWeekTab"),
        new(HeaderTabId.Room, "Room", "Your mascot's room: care streak, mood today and accessories.", "ShowRoomTab"),
        new(HeaderTabId.Games, "Games", "Launch your games and see how long you played them.", "ShowGamesTab"),
        new(HeaderTabId.AiUsage, "AI usage", "Usage of AI coding tools.", "ShowAiUsageTab"),
        new(HeaderTabId.Script, "Script", "Teleprompter-style script reader.", "ShowScriptTab"),
        new(HeaderTabId.Downloads, "Downloads", "Media downloader.", "ShowDownloadsTab"),
        new(HeaderTabId.FxRates, "FX rates", "Currency rates dashboard.", "ShowFxRatesTab"),
        new(HeaderTabId.QuickControls, "Controls", "Wi-Fi, Bluetooth and built-in display brightness.", "ShowQuickControlsTab"),
    ];

    public static IReadOnlyList<HeaderTabId> DefaultOrder { get; } = All.Select(d => d.Id).ToArray();

    public static IReadOnlyList<string> DefaultOrderNames { get; } = All.Select(d => d.Id.ToString()).ToArray();

    private static readonly Dictionary<HeaderTabId, HeaderTabDescriptor> ById =
        All.ToDictionary(d => d.Id);

    private static readonly Dictionary<string, HeaderTabId> ByLabel =
        All.ToDictionary(d => d.Label, d => d.Id, StringComparer.OrdinalIgnoreCase);

    public static HeaderTabDescriptor DescriptorOf(HeaderTabId id) => ById[id];

    /// <summary>Parses either an enum name (e.g. "FileShelf") or display label (e.g. "File shelf").</summary>
    public static bool TryParse(string? raw, out HeaderTabId id)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            id = default;
            return false;
        }
        if (Enum.TryParse(trimmed, ignoreCase: true, out id) && Enum.IsDefined(id))
            return true;
        return ByLabel.TryGetValue(trimmed, out id);
    }

    /// <summary>Deduplicates valid tab names and appends any missing tabs in default order.</summary>
    public static IReadOnlyList<HeaderTabId> NormalizeOrder(IEnumerable<string>? names)
    {
        var result = new List<HeaderTabId>(DefaultOrder.Count);
        var seen = new HashSet<HeaderTabId>();
        if (names != null)
        {
            foreach (var raw in names)
            {
                if (TryParse(raw, out var id) && seen.Add(id))
                    result.Add(id);
            }
        }
        foreach (var id in DefaultOrder)
        {
            if (seen.Add(id))
                result.Add(id);
        }
        return result;
    }

    /// <summary>Deduplicates tab IDs and appends any missing tabs in default order.</summary>
    public static IReadOnlyList<HeaderTabId> NormalizeOrder(IEnumerable<HeaderTabId>? ids)
    {
        var result = new List<HeaderTabId>(DefaultOrder.Count);
        var seen = new HashSet<HeaderTabId>();
        if (ids != null)
        {
            foreach (var id in ids)
            {
                if (Enum.IsDefined(id) && seen.Add(id))
                    result.Add(id);
            }
        }
        foreach (var id in DefaultOrder)
        {
            if (seen.Add(id))
                result.Add(id);
        }
        return result;
    }

    /// <summary>Moves <paramref name="tab"/> by <paramref name="delta"/> (-1 up, +1 down), clamped to bounds.</summary>
    public static IReadOnlyList<HeaderTabId> Move(IReadOnlyList<HeaderTabId>? order, HeaderTabId tab, int delta)
    {
        var list = NormalizeOrder(order).ToList();
        int idx = list.IndexOf(tab);
        if (idx < 0 || delta == 0) return list;
        int target = Math.Clamp(idx + delta, 0, list.Count - 1);
        if (target == idx) return list;
        list.RemoveAt(idx);
        list.Insert(target, tab);
        return list;
    }

    /// <summary>Moves <paramref name="tab"/> to <paramref name="targetIndex"/>, clamped to bounds.</summary>
    public static IReadOnlyList<HeaderTabId> MoveTo(IReadOnlyList<HeaderTabId>? order, HeaderTabId tab, int targetIndex)
    {
        var list = NormalizeOrder(order).ToList();
        int idx = list.IndexOf(tab);
        if (idx < 0) return list;
        int target = Math.Clamp(targetIndex, 0, list.Count - 1);
        if (target == idx) return list;
        list.RemoveAt(idx);
        list.Insert(target, tab);
        return list;
    }

    public static bool IsDefaultOrder(IReadOnlyList<HeaderTabId>? order) =>
        NormalizeOrder(order).SequenceEqual(DefaultOrder);
}
