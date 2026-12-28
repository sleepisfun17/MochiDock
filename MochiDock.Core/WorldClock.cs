using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>One city of the world clock: one of <see cref="SecondClock.Cities"/>, and the name the user gave it ("Mom"), or empty.</summary>
public sealed record WorldClockCity
{
    public string City { get; init; } = "";
    public string Label { get; init; } = "";
    public string Name => Label.Length > 0 ? Label : City;
}

public enum WorldClockHour { Asleep, Awake, Work }

/// <summary>One line of the timeline. <paramref name="Midnight"/> is where the date changes there, as a part of the user's own day; null when that is at its edge.</summary>
public sealed record WorldClockRow(string Name, string Detail, string Time, IReadOnlyList<WorldClockHour> Hours, double? Midnight, string Spoken);

/// <summary>The user's own day, <paramref name="Length"/> long (23 or 25 hours when the clocks change), and every city beside it.</summary>
public sealed record WorldClockDay(DateTimeOffset Start, TimeSpan Length, IReadOnlyList<WorldClockRow> Rows, string Shared)
{
    static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    public double PartOf(DateTimeOffset at) => Math.Clamp((at - Start) / Length, 0, 1);
    public bool Contains(DateTimeOffset at) => at >= Start && at < Start + Length;

    /// <summary>The nearest quarter of an hour at a part of the day.</summary>
    public DateTimeOffset At(double part) => Quarter((int)Math.Round(Math.Clamp(part, 0, 1) * Length / Step));

    /// <summary>The next (1) or previous (-1) quarter of an hour, within the day.</summary>
    public DateTimeOffset Next(DateTimeOffset at, int direction)
    {
        double quarters = (at - Start) / Step;
        return Quarter(direction > 0 ? (int)Math.Floor(quarters) + 1 : (int)Math.Ceiling(quarters) - 1);
    }

    DateTimeOffset Quarter(int index) => Start + Step * Math.Clamp(index, 0, (int)(Length / Step) - 1);
}

/// <summary>The World clock page of the Today card: which hours are day, work and night in other cities, next to the user's own day.</summary>
public static class WorldClock
{
    public const int MaxCities = 6, MaxLabel = 24, MaxFound = 5;
    const int WakeHour = 7, SleepHour = 23, WorkStart = 9, WorkEnd = 18;

    /// <summary>Awake from 7 to 23; work from 9 to 18 on Monday to Friday.</summary>
    public static WorldClockHour Kind(DateTimeOffset there) =>
        there.Hour is < WakeHour or >= SleepHour ? WorldClockHour.Asleep
        : there.Hour is >= WorkStart and < WorkEnd && there.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) ? WorldClockHour.Work
        : WorldClockHour.Awake;

    /// <summary>The day of <paramref name="now"/> in <paramref name="local"/>, with the times at <paramref name="at"/>. The first row is the user.</summary>
    public static WorldClockDay Build(DateTimeOffset now, DateTimeOffset at, TimeZoneInfo local, IEnumerable<WorldClockCity> cities)
    {
        var date = TimeZoneInfo.ConvertTime(now, local).Date;
        var start = StartOfDay(date, local);
        var length = StartOfDay(date.AddDays(1), local) - start;
        var here = TimeZoneInfo.ConvertTime(at, local);
        var zones = new List<TimeZoneInfo> { local };
        var rows = new List<WorldClockRow> { new("You", here.ToString("ddd", CultureInfo.InvariantCulture), Clock(here), Hours(start, length, local), null, $"You, {here.ToString("dddd HH:mm", CultureInfo.InvariantCulture)}") };
        foreach (var city in cities)
        {
            if (SecondClock.ZoneOf(city.City) is not { } zone) continue;   // Windows does not know it
            var there = TimeZoneInfo.ConvertTime(at, zone);
            var ahead = there.Offset - here.Offset;
            zones.Add(zone);
            rows.Add(new(city.Name, $"{there.ToString("ddd", CultureInfo.InvariantCulture)}, {Difference(ahead)}", Clock(there), Hours(start, length, zone), Midnight(start, length, zone),
                $"{city.Name}, {there.ToString("dddd HH:mm", CultureInfo.InvariantCulture)}, {SpokenDifference(ahead)}"));
        }
        return new(start, length, rows, zones.Count > 1 ? Shared(start, length, zones) : "");
    }

    static string Clock(DateTimeOffset time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
    static string Number(TimeSpan ahead) => Math.Abs(ahead.TotalHours).ToString("0.##", CultureInfo.InvariantCulture);
    static string Difference(TimeSpan ahead) => ahead == TimeSpan.Zero ? "same time" : $"{(ahead > TimeSpan.Zero ? "+" : "−")}{Number(ahead)} h";
    static string SpokenDifference(TimeSpan ahead) => ahead == TimeSpan.Zero ? "same time as you"
        : $"{Number(ahead)} {(ahead.Duration() == TimeSpan.FromHours(1) ? "hour" : "hours")} {(ahead > TimeSpan.Zero ? "ahead" : "behind")}";

    // A day can start later than midnight where the clocks change at midnight, and midnight can come twice: then the first counts.
    static DateTimeOffset StartOfDay(DateTime date, TimeZoneInfo zone)
    {
        var start = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(start)) start = start.AddMinutes(15);
        return new(start, zone.IsAmbiguousTime(start) ? zone.GetAmbiguousTimeOffsets(start).Max() : zone.GetUtcOffset(start));
    }

    // Judged at the middle of the hour, which is also right for zones that are half an hour off.
    static WorldClockHour[] Hours(DateTimeOffset start, TimeSpan length, TimeZoneInfo zone) =>
        Enumerable.Range(0, (int)Math.Ceiling(length.TotalHours)).Select(h => Kind(TimeZoneInfo.ConvertTime(start.AddHours(h + 0.5), zone))).ToArray();

    static double? Midnight(DateTimeOffset start, TimeSpan length, TimeZoneInfo zone)
    {
        double part = (StartOfDay(TimeZoneInfo.ConvertTime(start, zone).Date.AddDays(1), zone) - start) / length;
        return part is > 0 and < 1 ? part : null;
    }

    // The user is one of them, so a stretch never runs over the user's own midnight.
    static string Shared(DateTimeOffset start, TimeSpan length, List<TimeZoneInfo> zones)
    {
        var stretches = new List<string>();
        DateTimeOffset? from = null;
        for (var t = start; t <= start + length; t = t.AddMinutes(15))
        {
            bool awake = t < start + length && zones.TrueForAll(z => Kind(TimeZoneInfo.ConvertTime(t, z)) != WorldClockHour.Asleep);
            if (awake) from ??= t;
            else if (from is { } began)
            {
                stretches.Add($"{Clock(TimeZoneInfo.ConvertTime(began, zones[0]))}–{Clock(TimeZoneInfo.ConvertTime(t, zones[0]))}");
                from = null;
            }
        }
        return stretches.Count == 0 ? "No hour when everyone is awake" : $"Everyone awake {string.Join(" and ", stretches)} your time";
    }

    // ---- The list in the settings ----

    /// <summary>The saved list without unknown and repeated cities.</summary>
    public static List<WorldClockCity> Clean(IEnumerable<WorldClockCity?>? cities) =>
        (cities ?? []).Where(c => c != null).Select(c => new WorldClockCity { City = SecondClock.Normalize(c!.City), Label = CleanLabel(c.Label) })
            .Where(c => c.City.Length > 0).DistinctBy(c => c.City).Take(MaxCities)
            .Select(c => c.Label == c.City ? c with { Label = "" } : c).ToList();

    public static List<WorldClockCity> Add(IReadOnlyList<WorldClockCity> cities, string city) => Clean(cities.Append(new WorldClockCity { City = city }));
    public static List<WorldClockCity> Remove(IReadOnlyList<WorldClockCity> cities, string city) => cities.Where(c => c.City != city).ToList();
    public static List<WorldClockCity> Rename(IReadOnlyList<WorldClockCity> cities, string city, string? label) =>
        Clean(cities.Select(c => c.City == city ? c with { Label = label ?? "" } : c));

    /// <summary>One place up (-1) or down (1).</summary>
    public static List<WorldClockCity> Move(IReadOnlyList<WorldClockCity> cities, string city, int by)
    {
        var list = cities.ToList();
        int from = list.FindIndex(c => c.City == city), to = from + by;
        if (from >= 0 && to >= 0 && to < list.Count) (list[from], list[to]) = (list[to], list[from]);
        return list;
    }

    /// <summary>Cities whose name or country starts with the text, then those with a later word that does.</summary>
    public static IReadOnlyList<string> Find(string? text, IEnumerable<WorldClockCity> chosen)
    {
        string typed = (text ?? "").Trim();
        if (typed.Length == 0) return [];
        var taken = chosen.Select(c => c.City).ToHashSet();
        bool Starts(string value) => value.StartsWith(typed, StringComparison.OrdinalIgnoreCase);
        int Rank(string city) => Starts(city) ? 0 : Starts(SecondClock.CountryOf(city)) ? 1
            : (city + " " + SecondClock.CountryOf(city) + " " + SecondClock.OtherNames(city)).Split(' ').Any(Starts) ? 2 : 3;
        return SecondClock.Cities.Where(c => !taken.Contains(c)).Select(c => (City: c, Rank: Rank(c))).Where(c => c.Rank < 3)
            .OrderBy(c => c.Rank).Select(c => c.City).Take(MaxFound).ToList();
    }

    static string CleanLabel(string? label)
    {
        string text = Regex.Replace(label ?? "", @"[\s\p{C}]+", " ").Trim();
        return text.Length <= MaxLabel ? text : text[..(char.IsHighSurrogate(text[MaxLabel - 1]) ? MaxLabel - 1 : MaxLabel)].TrimEnd();
    }
}
