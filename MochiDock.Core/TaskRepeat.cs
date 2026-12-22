using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

public enum TaskRepeatKind { Daily, Weekdays, Weekly, Monthly }

/// <summary>When a task comes back. Saved as text: "daily", "weekdays", "weekly:mon,thu" or "monthly:25".</summary>
public sealed class TaskRepeatRule : IEquatable<TaskRepeatRule>
{
    static readonly string[] DayKeys = { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };   // indexed by DayOfWeek

    public TaskRepeatKind Kind { get; }
    /// <summary>Weekly only: the days, Monday first.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; }
    /// <summary>Monthly only: 1 to 31. A month without that day uses its last day.</summary>
    public int MonthDay { get; }

    TaskRepeatRule(TaskRepeatKind kind, IEnumerable<DayOfWeek>? days = null, int monthDay = 0)
    {
        Kind = kind;
        Days = (days ?? Array.Empty<DayOfWeek>()).Distinct().OrderBy(d => ((int)d + 6) % 7).ToArray();
        MonthDay = monthDay;
    }

    public static readonly TaskRepeatRule Daily = new(TaskRepeatKind.Daily);
    public static readonly TaskRepeatRule Weekdays = new(TaskRepeatKind.Weekdays);
    public static TaskRepeatRule Weekly(params DayOfWeek[] days) =>
        days.Length == 0 ? throw new ArgumentException("A weekly rule needs a day.", nameof(days)) : new(TaskRepeatKind.Weekly, days);
    public static TaskRepeatRule Monthly(int day) =>
        day is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(day)) : new(TaskRepeatKind.Monthly, monthDay: day);

    /// <summary>Reads the saved text. Null for anything unknown, so a damaged or newer file loads as a task that does not repeat.</summary>
    public static TaskRepeatRule? Parse(string? text)
    {
        var parts = (text ?? "").Trim().ToLowerInvariant().Split(':', 2);
        switch (parts[0])
        {
            case "daily" when parts.Length == 1: return Daily;
            case "weekdays" when parts.Length == 1: return Weekdays;
            case "weekly" when parts.Length == 2:
                var days = parts[1].Split(',').Select(k => Array.IndexOf(DayKeys, k.Trim())).ToArray();
                return days.Contains(-1) ? null : Weekly(days.Select(d => (DayOfWeek)d).ToArray());
            case "monthly" when parts.Length == 2:
                return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int day) && day is >= 1 and <= 31 ? Monthly(day) : null;
            default: return null;
        }
    }

    public override string ToString() => Kind switch
    {
        TaskRepeatKind.Daily => "daily",
        TaskRepeatKind.Weekdays => "weekdays",
        TaskRepeatKind.Weekly => "weekly:" + string.Join(",", Days.Select(d => DayKeys[(int)d])),
        _ => "monthly:" + MonthDay.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>"every day", "every Monday", "every Mon, Thu", "every month on the 25th". Quick add reads the same words back.</summary>
    public string Text => Kind switch
    {
        TaskRepeatKind.Daily => "every day",
        TaskRepeatKind.Weekdays => "every weekday",
        TaskRepeatKind.Weekly => Days.Count == 1 ? $"every {Days[0]}" : "every " + string.Join(", ", Days.Select(d => d.ToString()[..3])),
        _ => $"every month on the {Ordinal(MonthDay)}"
    };

    static string Ordinal(int n) => n + ((n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    public bool Matches(DateTime date) => Kind switch
    {
        TaskRepeatKind.Daily => true,
        TaskRepeatKind.Weekdays => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
        TaskRepeatKind.Weekly => Days.Contains(date.DayOfWeek),
        _ => date.Day == Math.Min(MonthDay, DateTime.DaysInMonth(date.Year, date.Month))
    };

    public DateTime FirstOnOrAfter(DateTime date)
    {
        var day = date.Date;
        while (!Matches(day)) day = day.AddDays(1);
        return day;
    }

    /// <summary>
    /// The occurrence after <paramref name="scheduled"/> that is still ahead of <paramref name="now"/>: missed ones are skipped, so a
    /// daily task ignored for a week comes back once. It follows the schedule, not the moment the task was ticked off.
    /// </summary>
    public DateTime Next(DateTime scheduled, bool allDay, DateTime now)
    {
        var time = allDay ? TimeSpan.Zero : scheduled.TimeOfDay;
        var from = scheduled.Date.AddDays(1);
        var earliest = allDay ? now.Date.AddDays(1) : now.TimeOfDay < time ? now.Date : now.Date.AddDays(1);
        return FirstOnOrAfter(from > earliest ? from : earliest).Add(time);
    }

    public bool Equals(TaskRepeatRule? other) => other is not null && ToString() == other.ToString();
    public override bool Equals(object? obj) => Equals(obj as TaskRepeatRule);
    public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// The repeat of a saved task: its rule and the occurrence it stands for. The occurrence keeps its own time, so snoozing or moving
/// one Monday does not move the Mondays after it.
/// </summary>
public sealed record TaskRepeat(string Rule, DateTime Scheduled, bool AllDay)
{
    public TaskRepeatRule? ParsedRule() => TaskRepeatRule.Parse(Rule);

    public TaskRepeat? Next(DateTime now) =>
        ParsedRule() is { } rule ? this with { Scheduled = rule.Next(Scheduled, AllDay, now) } : null;
}

/// <summary>A parsed task line: title, due time and the repeat, or null for a one-off task.</summary>
public readonly record struct ParsedRepeatingTask(string Title, DateTime? DueTime, bool AllDay, TaskRepeat? Repeat);

/// <summary>Reads "every Monday" and the like (English and Indonesian) out of quick-add text.</summary>
public static class TaskRepeatInput
{
    const string DayWord = @"(?:mon(?:days?)?|tue(?:s(?:days?)?)?|wed(?:nesdays?)?|thu(?:rs?(?:days?)?)?|fri(?:days?)?|sat(?:urdays?)?|sun(?:days?)?|senin|selasa|rabu|kamis|jum'?at|sabtu|minggu)";
    static readonly Regex Phrase = new(
        @"\b(?:every|setiap|tiap)\s+(?:" +
        @"(?<weekdays>weekdays?|hari\s+kerja)" +
        @"|(?<week>week|minggu)(?!\s*(?:,|&|and\b|dan\b))" +
        @"|(?:hari\s+)?(?<day>" + DayWord + @")\b(?:\s*(?:,|&|\band\b|\bdan\b)\s*(?:(?:and|dan)\s+)?(?<day>" + DayWord + @")\b)*" +
        @"|(?:month|bulan)(?:\s+(?:on\s+)?(?:the\s+)?(?:(?:tanggal|tgl)\s+)?(?<date>\d{1,2})(?:st|nd|rd|th)?\b(?!:)(?!\s*(?:am|pm|m|min|mins|menit|h|hr|hours|jam)\b))?(?<month>)" +
        @"|(?<date>\d{1,2})(?:st|nd|rd|th)(?:\s+of\s+(?:the|every|each)\s+month)?(?<month>)" +
        @"|(?<daily>day|hari)" +
        @")\b|\b(?<weekdays>weekdays)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Takes the repeat words out of the text. "every week" and "every month" repeat on the day of <paramref name="baseDate"/>.</summary>
    public static (string Text, TaskRepeatRule? Rule) Extract(string input, DateTime baseDate)
    {
        string text = (input ?? "").Trim();
        var m = Phrase.Match(text);
        if (!m.Success) return (text, null);

        TaskRepeatRule? rule = null;
        if (m.Groups["weekdays"].Success) rule = TaskRepeatRule.Weekdays;
        else if (m.Groups["week"].Success) rule = TaskRepeatRule.Weekly(baseDate.DayOfWeek);
        else if (m.Groups["day"].Success) rule = TaskRepeatRule.Weekly(m.Groups["day"].Captures.Select(c => ToDay(c.Value)).ToArray());
        else if (m.Groups["month"].Success)
        {
            int day = m.Groups["date"].Success ? int.Parse(m.Groups["date"].Value, CultureInfo.InvariantCulture) : baseDate.Day;
            if (day is >= 1 and <= 31) rule = TaskRepeatRule.Monthly(day);
        }
        else rule = TaskRepeatRule.Daily;

        string rest = Regex.Replace(text.Remove(m.Index, m.Length), @"\s{2,}", " ").Trim();
        // Only the words "Every Monday": that is the title, there is nothing to repeat.
        return rule is null || rest.Length == 0 ? (text, null) : (rest, rule);
    }

    static DayOfWeek ToDay(string word) => word.ToLowerInvariant() switch
    {
        "senin" => DayOfWeek.Monday,
        "selasa" => DayOfWeek.Tuesday,
        "rabu" => DayOfWeek.Wednesday,
        "kamis" => DayOfWeek.Thursday,
        "jumat" or "jum'at" => DayOfWeek.Friday,
        "sabtu" => DayOfWeek.Saturday,
        "minggu" => DayOfWeek.Sunday,
        var w => w[..3] switch
        {
            "mon" => DayOfWeek.Monday,
            "tue" => DayOfWeek.Tuesday,
            "wed" => DayOfWeek.Wednesday,
            "thu" => DayOfWeek.Thursday,
            "fri" => DayOfWeek.Friday,
            "sat" => DayOfWeek.Saturday,
            _ => DayOfWeek.Sunday
        }
    };

    /// <summary>A new task. A repeating one starts on its first matching day from the selected date, all day when no time is given.</summary>
    public static ParsedRepeatingTask ParseNew(string input, DateTime now, int? explicitDueMinutes = null, DateTime? selectedDate = null)
    {
        var baseDate = (selectedDate ?? now).Date;
        var (rest, rule) = Extract(input, baseDate);
        var parsed = AgendaLogic.ParseTaskInput(rest, now, explicitDueMinutes, selectedDate);
        if (rule is null) return new(parsed.Title, parsed.DueTime, parsed.AllDay, null);
        var (due, allDay) = Start(rule, parsed.DueTime, parsed.AllDay, baseDate);
        return new(parsed.Title, due, allDay, new TaskRepeat(rule.ToString(), due, allDay));
    }

    /// <summary>
    /// An edited task. With the same repeat words only this occurrence moves to the selected day; a changed time also applies to the
    /// later ones. New repeat words start the schedule again, and removed words make it a one-off task.
    /// </summary>
    public static ParsedRepeatingTask ParseEdit(string input, DateTime now, int? explicitDueMinutes, DateTime selectedDate,
        DateTime? originalDue, bool originalAllDay, TaskRepeat? original)
    {
        var (rest, rule) = Extract(input, selectedDate.Date);
        if (rule is null || original?.ParsedRule() is not { } oldRule || !rule.Equals(oldRule))
        {
            if (rule is not null) return ParseNew(input, now, explicitDueMinutes, selectedDate);
            var once = AgendaLogic.ParseTaskEdit(rest, now, explicitDueMinutes, selectedDate, originalDue, originalAllDay);
            return new(once.Title, once.DueTime, once.AllDay, null);
        }

        var parsed = AgendaLogic.ParseTaskEdit(rest, now, explicitDueMinutes, selectedDate, originalDue, originalAllDay);
        var due = parsed.DueTime ?? selectedDate.Date;
        bool allDay = parsed.AllDay || parsed.DueTime is null;
        bool sameTime = allDay == originalAllDay && (allDay || Minute(due) == Minute(originalDue ?? due));
        var repeat = sameTime ? original : original with { Scheduled = original.Scheduled.Date + (allDay ? TimeSpan.Zero : due.TimeOfDay), AllDay = allDay };
        return new(parsed.Title, due, allDay, repeat);
    }

    // The edit box shows hours and minutes only, so a snoozed 09:10:42 comes back as 09:10.
    static int Minute(DateTime t) => (int)t.TimeOfDay.TotalMinutes;

    /// <summary>The due time and repeat for a rule picked from the menu. The task keeps its day when the rule allows it.</summary>
    public static (DateTime Due, bool AllDay) Start(TaskRepeatRule rule, DateTime? due, bool allDay, DateTime baseDate)
    {
        bool whole = allDay || due is null;
        var from = due ?? baseDate;
        return (rule.FirstOnOrAfter(from) + (whole ? TimeSpan.Zero : from.TimeOfDay), whole);
    }

    /// <summary>The composer text of a task: "Pay rent 09:00 every month on the 25th".</summary>
    public static string FormatForEdit(string title, DateTime? due, bool allDay, TaskRepeat? repeat)
    {
        string text = AgendaLogic.FormatTaskForEdit(title, due, allDay);
        return repeat?.ParsedRule() is { } rule ? $"{text} {rule.Text}" : text;
    }

    /// <summary>The menu's choices for a task on <paramref name="day"/>, plus its current rule when that is another one.</summary>
    public static IReadOnlyList<TaskRepeatRule> Choices(DateTime day, TaskRepeatRule? current)
    {
        var choices = new List<TaskRepeatRule> { TaskRepeatRule.Daily, TaskRepeatRule.Weekdays, TaskRepeatRule.Weekly(day.DayOfWeek), TaskRepeatRule.Monthly(day.Day) };
        if (current is not null && !choices.Contains(current)) choices.Add(current);
        return choices;
    }
}
