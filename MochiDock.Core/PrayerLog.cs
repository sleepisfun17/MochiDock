using System.Globalization;

namespace MochiDock.Core;

public enum PrayerMark { None, Prayed, Missed, MadeUp }

/// <summary>The saved prayer log: a day ("2026-12-22") and one letter per prayer, "PPM--".</summary>
public sealed class PrayerLogData
{
    public SortedDictionary<string, string> Days { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Rules of the optional prayer log. Only what the user marks counts: a prayer without a mark is "not logged", never assumed missed.
/// </summary>
public static class PrayerLog
{
    public static readonly IReadOnlyList<string> Prayers = new[] { "Fajr", "Dhuhr", "Asr", "Maghrib", "Isha" };
    const string Letters = "-PMQ";   // indexed by PrayerMark

    static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    static PrayerMark Read(string? marks, int prayer) =>
        marks is not null && prayer < marks.Length ? (PrayerMark)Math.Max(0, Letters.IndexOf(marks[prayer])) : PrayerMark.None;

    public static PrayerMark Get(PrayerLogData data, DateTime day, int prayer) => Read(data.Days.GetValueOrDefault(Key(day)), prayer);

    public static void Set(PrayerLogData data, DateTime day, int prayer, PrayerMark mark)
    {
        string? saved = data.Days.GetValueOrDefault(Key(day));
        var marks = Enumerable.Range(0, Prayers.Count).Select(i => Letters[(int)(i == prayer ? mark : Read(saved, i))]).ToArray();
        if (marks.All(m => m == '-')) data.Days.Remove(Key(day));
        else data.Days[Key(day)] = new string(marks);
    }

    /// <summary>A click: not logged, prayed, missed, and back. One made up goes back to missed.</summary>
    public static PrayerMark After(PrayerMark mark) => mark switch
    {
        PrayerMark.None => PrayerMark.Prayed,
        PrayerMark.Prayed => PrayerMark.Missed,
        PrayerMark.MadeUp => PrayerMark.Missed,
        _ => PrayerMark.None
    };

    /// <summary>How many of each prayer are missed and not made up yet, over the whole log.</summary>
    public static IReadOnlyList<int> Owed(PrayerLogData data) =>
        Enumerable.Range(0, Prayers.Count).Select(p => data.Days.Values.Count(marks => Read(marks, p) == PrayerMark.Missed)).ToArray();

    /// <summary>Marks the oldest missed one of this prayer as made up. False when none is owed.</summary>
    public static bool MakeUp(PrayerLogData data, int prayer)
    {
        string? day = data.Days.Where(d => Read(d.Value, prayer) == PrayerMark.Missed).Select(d => d.Key).FirstOrDefault();
        if (day is null) return false;
        Set(data, DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture), prayer, PrayerMark.MadeUp);
        return true;
    }

    /// <summary>Drops days with an unreadable date, so a file edited by hand cannot break the log.</summary>
    public static PrayerLogData Clean(PrayerLogData? data)
    {
        var clean = new PrayerLogData();
        foreach (var (day, marks) in data?.Days ?? new())
            if (marks is not null && DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) clean.Days[day] = marks;
        return clean;
    }
}
