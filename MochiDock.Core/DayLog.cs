using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MochiDock.Core;

/// <summary>One line of the day log. <see cref="At"/> is the time on the clock where it was written, without a time zone.</summary>
public sealed record DayLogEntry(string Id, DateTime At, string Text);

/// <summary>The saved day log: a day ("2026-12-22") and its lines, oldest first.</summary>
public sealed class DayLogData
{
    public SortedDictionary<string, List<DayLogEntry>> Days { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Rules of the optional day log: what the user wrote down for a day. Also the log as the texts that linked PCs and a phone compare
/// (<see cref="LinkRecords"/>): <c>DayLog/yyyy-MM-dd/id</c> with <c>{"At":"2026-12-22T09:12:00","Text":"..."}</c>, one for each line.
/// </summary>
public static class DayLog
{
    public const int MaxLength = 2000;
    const string Prefix = "DayLog/", Moment = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF";

    public static IReadOnlyList<DayLogEntry> On(DayLogData data, DateTime day) => data.Days.GetValueOrDefault(ActivityLedger.Key(day)) ?? [];

    /// <summary>A new line for <paramref name="day"/> with the time it is now. Null when there is nothing in <paramref name="text"/>.</summary>
    public static DayLogEntry? Write(DayLogData data, DateTime day, string text, DateTime now)
    {
        var at = day.Date + new TimeSpan(now.Hour, now.Minute, now.Second);
        var entry = new DayLogEntry(Guid.NewGuid().ToString("N"), DateTime.SpecifyKind(at, DateTimeKind.Unspecified), Tidy(text));
        if (entry.Text.Length == 0) return null;
        Put(data, day, entry);
        return entry;
    }

    /// <summary>Puts a line in, in place of the one with the same id.</summary>
    public static void Put(DayLogData data, DateTime day, DayLogEntry entry)
    {
        var lines = On(data, day).Where(e => e.Id != entry.Id).Append(entry with { Text = Tidy(entry.Text) });
        data.Days[ActivityLedger.Key(day)] = Order(lines);
    }

    public static bool Remove(DayLogData data, DateTime day, string id)
    {
        if (!data.Days.TryGetValue(ActivityLedger.Key(day), out var lines) || lines.RemoveAll(e => e.Id == id) == 0) return false;
        if (lines.Count == 0) data.Days.Remove(ActivityLedger.Key(day));
        return true;
    }

    static string Tidy(string? text)
    {
        string tidy = (text ?? "").Replace("\r\n", "\n").Trim();
        return tidy.Length > MaxLength ? tidy[..MaxLength].TrimEnd() : tidy;
    }

    static List<DayLogEntry> Order(IEnumerable<DayLogEntry> lines) => lines.OrderBy(e => e.At).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();

    /// <summary>The day as Markdown, for a notes app or a report. The phone writes the same.</summary>
    public static string Markdown(DateTime day, IEnumerable<DayLogEntry> lines, IEnumerable<string> done)
    {
        var text = new StringBuilder("# " + ActivityLedger.Key(day) + "\n");
        var (written, finished) = (lines.ToList(), done.ToList());
        if (finished.Count > 0) text.Append("\n## Done\n");
        foreach (string title in finished) text.Append("- [x] ").Append(title).Append('\n');
        if (written.Count > 0) text.Append("\n## Log\n");
        foreach (var line in written) text.Append("- ").Append(line.At.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(' ').Append(line.Text.Replace("\n", "\n  ")).Append('\n');
        return text.ToString();
    }

    /// <summary>Drops what cannot be read, so a file edited by hand cannot break the log.</summary>
    public static DayLogData Clean(DayLogData? data)
    {
        var clean = new DayLogData();
        foreach (var (day, lines) in data?.Days ?? new())
        {
            if (ActivityLedger.ParseKey(day) == null) continue;
            var good = Order((lines ?? []).Where(e => e != null && IsId(e.Id) && Tidy(e.Text).Length > 0).DistinctBy(e => e.Id).Select(e => e with { Text = Tidy(e.Text) }));
            if (good.Count > 0) clean.Days[day] = good;
        }
        return clean;
    }

    static bool IsId(string? id) => !string.IsNullOrWhiteSpace(id) && !id.Contains('/');

    // ---- Linked with other PCs and a phone ----------------------------------------------------------------------------

    public static bool IsEntry(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

    public static Dictionary<string, string> Flatten(DayLogData data)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (day, lines) in data.Days)
            foreach (var line in lines)
                flat[Prefix + day + "/" + line.Id] = new JsonObject { ["At"] = line.At.ToString(Moment, CultureInfo.InvariantCulture), ["Text"] = line.Text }.ToJsonString();
        return flat;
    }

    public static bool Usable(string key, string value)
    {
        try { Set(new DayLogData(), key, value); return true; }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException) { return false; }
    }

    /// <summary>Puts one linked line in; null takes it away.</summary>
    public static void Set(DayLogData data, string key, string? value)
    {
        var parts = key.Split('/');
        if (parts.Length != 3 || !IsId(parts[2]) || ActivityLedger.ParseKey(parts[1]) is not { } day) throw new FormatException("Not a line of the day log: " + key);
        if (value == null) { Remove(data, day, parts[2]); return; }
        if (JsonNode.Parse(value) is not JsonObject line || line["At"] is not { } at || line["Text"] is not { } text) throw new FormatException("Not a line.");
        var entry = new DayLogEntry(parts[2], DateTime.ParseExact(at.GetValue<string>(), Moment, CultureInfo.InvariantCulture), Tidy(text.GetValue<string>()));
        if (entry.Text.Length == 0) throw new FormatException("An empty line.");
        Put(data, day, entry);
    }
}
