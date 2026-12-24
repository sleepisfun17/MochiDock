using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MochiDock.Core;

/// <summary>
/// The fasting records and the prayer log as the texts that linked PCs compare (<see cref="LinkRecords"/>): one for each day, and one for
/// each prayer of a day, so marks made on two PCs are both kept. Which reminder was shown stays on each PC.
/// </summary>
public static class WorshipLink
{
    const string Ramadan = "Fasting/ramadan/", Qadha = "Fasting/qadha/", Prayer = "PrayerLog/";
    const string Owed = "Fasting/owed", Offset = "Fasting/ramadan-start", InARow = "Fasting/in-a-row";
    static readonly int UsualInARow = new FastingData().MaxConsecutiveFastingDays;

    static string Text(string value) => JsonValue.Create(value).ToJsonString();
    static bool IsDay(string day) => ActivityLedger.ParseKey(day) != null;

    public static Dictionary<string, string> Flatten(FastingData data)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (day, status) in data.RamadanDays) if (IsDay(day) && !string.IsNullOrEmpty(status)) flat[Ramadan + day] = Text(status);
        foreach (var (day, status) in data.QadhaDays)
            if (IsDay(day) && !string.IsNullOrEmpty(status))
                flat[Qadha + day] = data.PinnedDays.Contains(day) ? new JsonObject { ["ByHand"] = status }.ToJsonString() : Text(status);
        // Like the parts of a task, these are only there when they are not the usual.
        if (data.OpeningQadhaBalance > 0) flat[Owed] = Number(data.OpeningQadhaBalance);
        if (data.RamadanStartOffsetDays != 0) flat[Offset] = Number(data.RamadanStartOffsetDays);
        if (data.MaxConsecutiveFastingDays != UsualInARow) flat[InARow] = Number(data.MaxConsecutiveFastingDays);
        return flat;
    }

    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static Dictionary<string, string> Flatten(PrayerLogData data)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var day in data.Days.Keys)
            if (ActivityLedger.ParseKey(day) is { } date)
                for (int prayer = 0; prayer < PrayerLog.Prayers.Count; prayer++)
                    if (PrayerLog.Get(data, date, prayer) is var mark and not PrayerMark.None) flat[Prayer + day + "/" + Number(prayer)] = Text(mark.ToString());
        return flat;
    }

    public static bool IsFasting(string key) => key.StartsWith("Fasting/", StringComparison.Ordinal);
    public static bool IsPrayer(string key) => key.StartsWith(Prayer, StringComparison.Ordinal);

    public static bool Usable(string key, string value)
    {
        try
        {
            if (IsPrayer(key)) Set(new PrayerLogData(), key, value); else Set(new FastingData(), key, value);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException) { return false; }
    }

    /// <summary>Puts one record in; null takes it away. A kind that only a newer version knows is left alone.</summary>
    public static void Set(FastingData data, string key, string? value)
    {
        var node = value == null ? null : JsonNode.Parse(value);
        if (key.StartsWith(Ramadan, StringComparison.Ordinal))
            FastingPolicy.SetRamadanDay(data, Day(key[Ramadan.Length..]), node == null ? null : Status(node, FastingPolicy.StatusFasted, FastingPolicy.StatusMissed));
        else if (key.StartsWith(Qadha, StringComparison.Ordinal))
        {
            var day = Day(key[Qadha.Length..]);
            var byHand = (node as JsonObject)?["ByHand"];
            string? status = node == null ? null : Status(byHand ?? node, FastingPolicy.StatusPlanned, FastingPolicy.StatusDone);
            FastingPolicy.SetDay(data, day, null);
            if (status == null) return;
            if (byHand != null) FastingPolicy.PlanByHand(data, day);
            FastingPolicy.SetDay(data, day, status);
        }
        else if (key == Owed) data.OpeningQadhaBalance = Math.Max(0, node?.GetValue<int>() ?? 0);
        else if (key == Offset) data.RamadanStartOffsetDays = Math.Clamp(node?.GetValue<int>() ?? 0, -2, 2);
        else if (key == InARow) data.MaxConsecutiveFastingDays = Math.Clamp(node?.GetValue<int>() ?? UsualInARow, 1, 3);
    }

    public static void Set(PrayerLogData data, string key, string? value)
    {
        var parts = key.Split('/');
        if (parts.Length != 3 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int prayer) || prayer >= PrayerLog.Prayers.Count)
            throw new FormatException("Not a prayer: " + key);
        var mark = PrayerMark.None;
        if (value != null && !Enum.TryParse(JsonNode.Parse(value)!.GetValue<string>(), out mark) || !Enum.IsDefined(mark)) throw new FormatException("Not a mark.");
        PrayerLog.Set(data, Day(parts[1]), prayer, mark);
    }

    static DateTime Day(string text) => ActivityLedger.ParseKey(text) ?? throw new FormatException("Not a day: " + text);

    static string Status(JsonNode node, params string[] known) =>
        node.GetValue<string>() is var status && known.Contains(status) ? status : throw new FormatException("Not a status.");

    /// <summary>When a PC links and both have the day: a fast that was done counts more than a plan for it.</summary>
    internal static bool KeepsMine(string key, string mine, IEnumerable<string> theirs) =>
        key.StartsWith(Qadha, StringComparison.Ordinal) && mine.Contains(FastingPolicy.StatusDone, StringComparison.Ordinal)
        && !theirs.Any(t => t.Contains(FastingPolicy.StatusDone, StringComparison.Ordinal));

    /// <summary>
    /// Before linking with PCs that have a plan: takes the later days out that were planned automatically here. Two automatic plans
    /// together would be more fasts than are owed. Days planned by hand stay.
    /// </summary>
    public static void DropOwnPlan(FastingData data, IEnumerable<LinkFile> others, DateTime today)
    {
        string from = Qadha + ActivityLedger.Key(today);
        if (!others.Any(f => f.Values.Any(v => v.Key.StartsWith(Qadha, StringComparison.Ordinal) && string.CompareOrdinal(v.Key, from) > 0
            && v.Value.Value?.Contains(FastingPolicy.StatusPlanned, StringComparison.Ordinal) == true))) return;
        foreach (var day in data.QadhaDays.Where(d => d.Value == FastingPolicy.StatusPlanned && !data.PinnedDays.Contains(d.Key)
            && string.CompareOrdinal(d.Key, ActivityLedger.Key(today)) > 0).Select(d => d.Key).ToList()) data.QadhaDays.Remove(day);
    }
}
