using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>
/// One of the user's own days or breaks (Settings > Calendar > My days). A deleted one stays as a mark, so a linked PC that still has it
/// does not bring it back. Every change replaces the record and moves <see cref="Changed"/> on; between PCs the newest one wins.
/// </summary>
public sealed record MyDay
{
    public const string Off = "off", Leave = "leave", Work = "work";

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    /// <summary><see cref="Off"/>, <see cref="Leave"/> (有給推奨日: a work day unless leave is taken) or <see cref="Work"/>.</summary>
    public string Kind { get; init; } = Off;
    /// <summary>First and last day, yyyy-MM-dd.</summary>
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public bool Yearly { get; init; }
    /// <summary>For <see cref="Leave"/>: the days on which leave is taken, yyyy-MM-dd with commas between.</summary>
    public string Taken { get; init; } = "";
    public bool Deleted { get; init; }
    /// <summary>When it was last changed, in UTC milliseconds.</summary>
    public long Changed { get; init; }
}

public enum MyDayStatus { Off, LeaveTaken, LeaveRecommended, Work }

public readonly record struct MyDayHit(MyDay Day, MyDayStatus Status)
{
    public bool IsOff => Status is MyDayStatus.Off or MyDayStatus.LeaveTaken;
    /// <summary>"年末年始 · day off" for the calendar.</summary>
    public string Text => Day.Name + Status switch
    {
        MyDayStatus.Off => " · day off",
        MyDayStatus.LeaveTaken => " · on leave",
        MyDayStatus.LeaveRecommended => " · leave recommended",
        _ => " · work day"
    };
}

/// <summary>The rules for the user's own days: which one counts on a date, and how two lists become one. Pure, except for the list in use.</summary>
public static class MyDays
{
    public const int MaxEntries = 500, MaxLength = 92, MaxName = 40;
    static readonly TimeSpan KeepDeleted = TimeSpan.FromDays(730);
    static volatile IReadOnlyList<MyDay> _current = Array.Empty<MyDay>();
    static volatile bool _tasksFollow;

    /// <summary>The list in use, like <see cref="HolidayEngine.Data"/>.</summary>
    public static IReadOnlyList<MyDay> Current => _current;
    /// <summary>Hands over the list, and whether tasks that repeat on weekdays follow it.</summary>
    public static void Use(IEnumerable<MyDay> days, bool tasksFollow)
    {
        _current = days.ToArray();
        _tasksFollow = tasksFollow;
    }

    public static string Format(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static DateTime? ParseDate(string? text) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>What the user's own days say about a date, or null when they say nothing. A single day beats a longer break, then the newest wins.</summary>
    public static MyDayHit? On(DateTime date) => On(_current, date);

    public static MyDayHit? On(IReadOnlyList<MyDay> days, DateTime date)
    {
        MyDay? best = null;
        int bestLength = 0;
        foreach (var day in days)
        {
            if (day.Deleted || Occurrence(day, date.Date) is not { } o) continue;
            int length = (o.To - o.From).Days;
            if (best == null || length < bestLength || (length == bestLength && day.Changed > best.Changed)) (best, bestLength) = (day, length);
        }
        if (best == null) return null;
        return new(best, best.Kind switch
        {
            MyDay.Work => MyDayStatus.Work,
            MyDay.Leave => IsTaken(best, date) ? MyDayStatus.LeaveTaken : MyDayStatus.LeaveRecommended,
            _ => MyDayStatus.Off
        });
    }

    /// <summary>Whether a task that repeats on weekdays comes on this date.</summary>
    public static bool IsTaskWeekday(DateTime date) => _tasksFollow && On(date) is { } mine ? !mine.IsOff
        : date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    static bool IsTaken(MyDay day, DateTime date) => day.Taken.Split(',').Contains(Format(date));

    /// <summary>The occurrence that covers the date, or null.</summary>
    static (DateTime From, DateTime To)? Occurrence(MyDay day, DateTime date)
    {
        if (ParseDate(day.From) is not { } from || ParseDate(day.To) is not { } to) return null;
        if (!day.Yearly) return date >= from && date <= to ? (from, to) : null;
        // A break over New Year began the year before.
        for (int year = date.Year; year >= date.Year - 1 && year >= from.Year; year--)
        {
            var start = OnYear(from, year);
            var end = start + (to - from);
            if (date >= start && date <= end) return (start, end);
        }
        return null;
    }

    static DateTime OnYear(DateTime d, int year) => new(year, d.Month, Math.Min(d.Day, DateTime.DaysInMonth(year, d.Month)));

    /// <summary>The first occurrence that has not ended yet, or null when it is over.</summary>
    public static (DateTime From, DateTime To)? NextOrNow(MyDay day, DateTime today)
    {
        if (ParseDate(day.From) is not { } from || ParseDate(day.To) is not { } to) return null;
        today = today.Date;
        if (!day.Yearly || to >= today) return to >= today ? (from, to) : null;
        for (int year = today.Year - 1; ; year++)
        {
            var start = OnYear(from, year);
            if (start + (to - from) >= today) return (start, start + (to - from));
        }
    }

    /// <summary>The days off ahead for the Countdowns tab, each by its first day: the next one, and all within <paramref name="days"/> days.</summary>
    public static IReadOnlyList<UpcomingCountdown> Countdowns(IReadOnlyList<MyDay> days, DateTime today, int within = 60)
    {
        today = today.Date;
        return days.Where(d => !d.Deleted && d.Kind == MyDay.Off)
            .Select(d => (Day: d, Start: NextOrNow(d, today)?.From))
            // Under way: a yearly one is next year's business, and that is too far to matter here.
            .Where(x => x.Start >= today).OrderBy(x => x.Start)
            .Where((x, i) => i == 0 || x.Start <= today.AddDays(within))
            .Select(x => new UpcomingCountdown("myday-" + x.Day.Id, x.Day.Name, x.Start!.Value, (x.Start.Value - today).Days, true)).ToList();
    }

    // ---- Changing the list ----

    /// <summary>A change is always newer than what it replaces, even when a PC's clock is behind.</summary>
    static long Stamp(DateTimeOffset now, long before = 0) => Math.Max(now.ToUnixTimeMilliseconds(), before + 1);

    /// <summary>Adds the day, or replaces the one with its id.</summary>
    public static List<MyDay> Set(IReadOnlyList<MyDay> days, MyDay day, DateTimeOffset now) =>
        days.Where(d => d.Id != day.Id).Append(day with { Changed = Stamp(now, days.FirstOrDefault(d => d.Id == day.Id)?.Changed ?? 0) }).ToList();

    public static List<MyDay> Delete(IReadOnlyList<MyDay> days, string id, DateTimeOffset now) =>
        days.Select(d => d.Id == id && !d.Deleted ? d with { Deleted = true, Changed = Stamp(now, d.Changed) } : d).ToList();

    /// <summary>Marks one calendar day as a kind: changes the single day already there, or adds one (over a break too).</summary>
    public static List<MyDay> Mark(IReadOnlyList<MyDay> days, DateTime date, string kind, DateTimeOffset now)
    {
        string text = Format(date);
        var there = days.FirstOrDefault(d => !d.Deleted && !d.Yearly && d.From == text && d.To == text);
        string name = there != null && there.Name != DefaultName(there.Kind) ? there.Name : DefaultName(kind);
        return Set(days, (there ?? new MyDay()) with { Name = name, Kind = kind, From = text, To = text, Taken = "" }, now);
    }

    public static string DefaultName(string kind) => kind switch { MyDay.Work => "Work day", MyDay.Leave => "有給推奨日", _ => "Day off" };

    public static List<MyDay> SetTaken(IReadOnlyList<MyDay> days, string id, DateTime date, bool taken, DateTimeOffset now)
    {
        if (days.FirstOrDefault(d => d.Id == id) is not { } day) return days.ToList();
        var dates = day.Taken.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(t => t != Format(date));
        if (taken) dates = dates.Append(Format(date)).Order(StringComparer.Ordinal);
        return Set(days, day with { Taken = string.Join(',', dates) }, now);
    }

    /// <summary>Drops what cannot be read or is long gone, and puts the list in one fixed order.</summary>
    public static List<MyDay> Clean(IEnumerable<MyDay?>? days, DateTimeOffset now)
    {
        long oldest = (now - KeepDeleted).ToUnixTimeMilliseconds();
        return (days ?? []).Where(d => d is { Id.Length: > 0 and <= 64 } && d.Kind is MyDay.Off or MyDay.Leave or MyDay.Work
                && ParseDate(d.From) is { } from && ParseDate(d.To) is { } to && to >= from && (to - from).Days < MaxLength && !(d.Deleted && d.Changed < oldest))
            .Select(d => d! with { Name = CleanName(d.Name, d.Kind), Taken = d.Taken ?? "" })
            .GroupBy(d => d.Id).Select(g => g.Aggregate(Newer))
            .OrderBy(d => d.Deleted).ThenByDescending(d => d.Changed).Take(MaxEntries)
            .OrderBy(d => d.From, StringComparer.Ordinal).ThenBy(d => d.Id, StringComparer.Ordinal).ToList();
    }

    public static string CleanName(string? name, string kind)
    {
        string text = Regex.Replace(name ?? "", @"[\s\p{C}]+", " ").Trim();
        if (text.Length > MaxName) text = text[..(char.IsHighSurrogate(text[MaxName - 1]) ? MaxName - 1 : MaxName)].TrimEnd();
        return text.Length == 0 ? DefaultName(kind) : text;
    }

    // The same answer on every PC, also for two changes in the same millisecond.
    static MyDay Newer(MyDay a, MyDay b) => a.Changed != b.Changed ? a.Changed > b.Changed ? a : b
        : string.CompareOrdinal(JsonSerializer.Serialize(a), JsonSerializer.Serialize(b)) >= 0 ? a : b;

    /// <summary>Two PCs' lists as one: for each day the newest change.</summary>
    public static List<MyDay> Merge(IEnumerable<MyDay> a, IEnumerable<MyDay> b, DateTimeOffset now) => Clean(a.Concat(b), now);

    /// <summary>
    /// Adds the days of a pasted code or an import. Unlike <see cref="Merge"/> it brings back a day that was deleted here, because it was
    /// asked for. Returns how many are new or changed.
    /// </summary>
    public static (List<MyDay> Days, int Added, int Updated) Add(IReadOnlyList<MyDay> days, IEnumerable<MyDay> incoming, DateTimeOffset now)
    {
        var result = days.ToDictionary(d => d.Id);
        int added = 0, updated = 0;
        foreach (var day in Clean(incoming, now).Where(d => !d.Deleted))
        {
            result.TryGetValue(day.Id, out var mine);
            if (mine is null or { Deleted: true })
            {
                // The same day entered by hand on both PCs is one day.
                if (result.Values.Any(d => !d.Deleted && (d.Name, d.Kind, d.From, d.To, d.Yearly) == (day.Name, day.Kind, day.From, day.To, day.Yearly))) continue;
                result[day.Id] = day with { Changed = Stamp(now, mine?.Changed ?? 0) };
                added++;
            }
            else if (day.Changed > mine.Changed && day with { Changed = 0 } != mine with { Changed = 0 }) { result[day.Id] = day; updated++; }
        }
        return (Clean(result.Values, now), added, updated);
    }

    /// <summary>Goes back to an earlier list as a new change, so a linked PC follows instead of undoing it.</summary>
    public static List<MyDay> Restore(IReadOnlyList<MyDay> current, IReadOnlyList<MyDay> copy, DateTimeOffset now)
    {
        var old = Clean(copy, now).ToDictionary(d => d.Id);
        var result = current.Select(d => !old.Remove(d.Id, out var before) ? (d.Deleted ? d : d with { Deleted = true, Changed = Stamp(now, d.Changed) })
            : before with { Changed = 0 } == d with { Changed = 0 } ? d : before with { Changed = Stamp(now, d.Changed) }).ToList();
        return Clean(result.Concat(old.Values), now);
    }

    // ---- The code to copy to another PC ----

    const string CodeStart = "MOCHIDAYS1.";
    const int MaxJson = 1_000_000;

    /// <summary>The days as one short text; deleted ones are left out.</summary>
    public static string ToCode(IEnumerable<MyDay> days)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize))
            deflate.Write(JsonSerializer.SerializeToUtf8Bytes(days.Where(d => !d.Deleted)));
        return CodeStart + Convert.ToBase64String(packed.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>Reads a code; spaces and line breaks a chat app put in do not matter. Null when it is not one, or is cut off.</summary>
    public static List<MyDay>? FromCode(string? text, DateTimeOffset now)
    {
        if (text is null or { Length: > MaxJson }) return null;
        string code = Regex.Replace(text, @"\s+", "");
        if (!code.StartsWith(CodeStart, StringComparison.OrdinalIgnoreCase)) return null;
        code = code[CodeStart.Length..].Replace('-', '+').Replace('_', '/');
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(code.PadRight((code.Length + 3) / 4 * 4, '='))), CompressionMode.Decompress);
            var json = new byte[MaxJson];
            int length = deflate.ReadAtLeast(json, MaxJson, throwOnEndOfStream: false);
            return length == MaxJson ? null : Clean(JsonSerializer.Deserialize<List<MyDay?>>(json.AsSpan(0, length)), now);
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or JsonException) { return null; }
    }

    // ---- The file in a shared folder ----

    const string FileFormat = "MochiDock-days/1";
    public const string FilePattern = "MochiDock-days-*.json";
    public const int MaxFileBytes = MaxJson;
    sealed record SharedFile(string Format, string Pc, List<MyDay?>? Days);

    /// <summary>Each PC writes only its own file, so no sync tool ever sees two PCs change the same one.</summary>
    public static string FileName(string pc) => $"MochiDock-days-{pc}.json";

    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string ToFile(string pc, IReadOnlyList<MyDay> days) => JsonSerializer.Serialize(new SharedFile(FileFormat, pc, [.. days]), Readable);

    /// <summary>Null for a file that is not whole yet, or that a newer MochiDock wrote in another format.</summary>
    public static (string Pc, List<MyDay> Days)? FromFile(string json, DateTimeOffset now)
    {
        try
        {
            return JsonSerializer.Deserialize<SharedFile>(json) is { Format: FileFormat, Pc: { } pc, Days: { } days } ? (pc, Clean(days, now)) : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>Reads the dates typed for My days: "12/29-1/3", "2027/1/16, 2027/2/20", "8/12-16", "12月29日〜1月3日". Month before day.</summary>
public static class MyDayInput
{
    const string Date = @"(?:(?<y#>\d{4})[/\-.年])?(?<m#>\d{1,2})[/\-.月](?<d#>\d{1,2})日?";
    static readonly Regex Single = new("^" + Date.Replace("#", "1") + "$", RegexOptions.CultureInvariant);
    static readonly Regex Range = new("^" + Date.Replace("#", "1") + @"\s*(?:[-–—~〜～]|to|から)\s*(?:" +
        Date.Replace("#", "2") + @"|(?<d2>\d{1,2})日?)(?:まで)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The days or breaks, or null when a part cannot be read. A date without a year is the next one that is not over.</summary>
    public static IReadOnlyList<(DateTime From, DateTime To)>? Parse(string? text, DateTime today)
    {
        var result = new List<(DateTime, DateTime)>();
        foreach (string part in (text ?? "").Normalize(NormalizationForm.FormKC).Split([',', '、', ';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Single.Match(part);
            if (!m.Success) m = Range.Match(part);
            if (!m.Success || Read(m, today.Date) is not { } days || (days.To - days.From).Days >= MyDays.MaxLength) return null;
            if (!result.Contains(days)) result.Add(days);
        }
        return result.Count is 0 or > 60 ? null : result;
    }

    static (DateTime From, DateTime To)? Read(Match m, DateTime today)
    {
        int? Number(string group) => m.Groups[group].Success ? int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture) : null;
        int month = Number("m1")!.Value, day = Number("d1")!.Value;
        int endMonth = Number("m2") ?? month, endDay = Number("d2") ?? day;
        // Without a year, 29 February waits for a leap year.
        for (int year = Number("y1") ?? today.Year - 1, last = Number("y1") ?? today.Year + 8; year <= last; year++)
        {
            if (Make(year, month, day) is not { } from) continue;
            int endYear = Number("y2") ?? (endMonth < month || (endMonth == month && endDay < day && m.Groups["m2"].Success) ? year + 1 : year);
            if (Make(endYear, endMonth, endDay) is not { } to || to < from) continue;
            if (m.Groups["y1"].Success || to >= today) return (from, to);
        }
        return null;
    }

    static DateTime? Make(int year, int month, int day) =>
        year is >= 2000 and <= 2200 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;
}
