using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

public enum TaskRepeatKind { Daily, Weekdays, Weekly, Monthly, Yearly }

/// <summary>
/// When a task comes back. Saved as text: "daily", "weekdays", "weekly:mon,thu", "monthly:25" or "yearly:03-12"; "daily/2" and
/// "weekly/2:mon" skip days and weeks, and ";until=2027-06-30" ends any of them.
/// </summary>
public sealed class TaskRepeatRule : IEquatable<TaskRepeatRule>
{
    public const int MaxInterval = 99;
    const string UntilMark = ";until=", SavedDate = "yyyy-MM-dd";
    static readonly string[] DayKeys = { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };   // indexed by DayOfWeek

    public TaskRepeatKind Kind { get; }
    /// <summary>Weekly only: the days, Monday first.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; private init; } = Array.Empty<DayOfWeek>();
    /// <summary>Monthly and yearly: 1 to 31. A month without that day uses its last day.</summary>
    public int MonthDay { get; private init; }
    /// <summary>Yearly only: 1 to 12.</summary>
    public int Month { get; private init; }
    /// <summary>Daily and weekly: 2 for every second day or week, counted from the occurrence before.</summary>
    public int Interval { get; private init; } = 1;
    /// <summary>The last day an occurrence may fall on, or null.</summary>
    public DateTime? Until { get; private init; }

    TaskRepeatRule(TaskRepeatKind kind) => Kind = kind;

    public static readonly TaskRepeatRule Daily = new(TaskRepeatKind.Daily);
    public static readonly TaskRepeatRule Weekdays = new(TaskRepeatKind.Weekdays);
    public static TaskRepeatRule EveryDays(int interval) => new(TaskRepeatKind.Daily) { Interval = CheckInterval(interval) };
    public static TaskRepeatRule Weekly(params DayOfWeek[] days) => EveryWeeks(1, days);
    public static TaskRepeatRule EveryWeeks(int interval, params DayOfWeek[] days) =>
        days.Length == 0 ? throw new ArgumentException("A weekly rule needs a day.", nameof(days))
        : new(TaskRepeatKind.Weekly) { Interval = CheckInterval(interval), Days = days.Distinct().OrderBy(d => ((int)d + 6) % 7).ToArray() };
    public static TaskRepeatRule Monthly(int day) =>
        day is < 1 or > 31 ? throw new ArgumentOutOfRangeException(nameof(day)) : new(TaskRepeatKind.Monthly) { MonthDay = day };
    public static TaskRepeatRule Yearly(int month, int day) =>
        IsYearDay(month, day) ? new(TaskRepeatKind.Yearly) { Month = month, MonthDay = day } : throw new ArgumentOutOfRangeException(nameof(day));

    /// <summary>The same rule with another end date; null for no end.</summary>
    public TaskRepeatRule EndingOn(DateTime? until) =>
        new(Kind) { Days = Days, MonthDay = MonthDay, Month = Month, Interval = Interval, Until = until?.Date };

    static int CheckInterval(int n) => n is >= 1 and <= MaxInterval ? n : throw new ArgumentOutOfRangeException(nameof(n));
    /// <summary>True for a day some year has; 29 February counts.</summary>
    public static bool IsYearDay(int month, int day) => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2028, month);

    /// <summary>Reads the saved text. Null for anything unknown, so a damaged or newer file loads as a task that does not repeat.</summary>
    public static TaskRepeatRule? Parse(string? text)
    {
        string saved = (text ?? "").Trim().ToLowerInvariant();
        int mark = saved.IndexOf(UntilMark, StringComparison.Ordinal);
        if (mark < 0) return ParseDays(saved);
        return DateTime.TryParseExact(saved[(mark + UntilMark.Length)..], SavedDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var until)
            ? ParseDays(saved[..mark])?.EndingOn(until) : null;
    }

    static TaskRepeatRule? ParseDays(string text)
    {
        static bool Number(string s, out int n) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        var parts = text.Split(':', 2);
        string? value = parts.Length == 2 ? parts[1] : null;
        var kind = parts[0].Split('/', 2);
        int interval = 1;
        if (kind.Length == 2 && !(kind[0] is "daily" or "weekly" && Number(kind[1], out interval) && interval is >= 1 and <= MaxInterval)) return null;
        switch (kind[0])
        {
            case "daily" when value is null: return EveryDays(interval);
            case "weekdays" when value is null: return Weekdays;
            case "weekly" when value is not null:
                var days = value.Split(',').Select(k => Array.IndexOf(DayKeys, k.Trim())).ToArray();
                return days.Contains(-1) ? null : EveryWeeks(interval, days.Select(d => (DayOfWeek)d).ToArray());
            case "monthly" when value is not null:
                return Number(value, out int day) && day is >= 1 and <= 31 ? Monthly(day) : null;
            case "yearly" when value is not null:
                var date = value.Split('-');
                return date.Length == 2 && Number(date[0], out int month) && Number(date[1], out int monthDay) && IsYearDay(month, monthDay)
                    ? Yearly(month, monthDay) : null;
            default: return null;
        }
    }

    public override string ToString()
    {
        string every = Interval > 1 ? "/" + Interval.ToString(CultureInfo.InvariantCulture) : "";
        return Kind switch
        {
            TaskRepeatKind.Daily => "daily" + every,
            TaskRepeatKind.Weekdays => "weekdays",
            TaskRepeatKind.Weekly => $"weekly{every}:" + string.Join(",", Days.Select(d => DayKeys[(int)d])),
            TaskRepeatKind.Monthly => "monthly:" + MonthDay.ToString(CultureInfo.InvariantCulture),
            _ => string.Create(CultureInfo.InvariantCulture, $"yearly:{Month:00}-{MonthDay:00}")
        } + (Until is { } until ? UntilMark + until.ToString(SavedDate, CultureInfo.InvariantCulture) : "");
    }

    /// <summary>
    /// "every day", "every Monday", "every 2 weeks on Mon, Thu", "every month on the 25th", "every year on 12 March", with
    /// "until 30 Jun 2027" when it ends. Quick add reads the same words back.
    /// </summary>
    public string Text
    {
        get
        {
            string days = Days.Count == 1 ? Days[0].ToString() : string.Join(", ", Days.Select(d => d.ToString()[..3]));
            return Kind switch
            {
                TaskRepeatKind.Daily => Interval == 1 ? "every day" : $"every {Interval} days",
                TaskRepeatKind.Weekdays => "every weekday",
                TaskRepeatKind.Weekly => Interval == 1 ? $"every {days}" : $"every {Interval} weeks on {days}",
                TaskRepeatKind.Monthly => $"every month on the {Ordinal(MonthDay)}",
                _ => $"every year on {MonthDay} {CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(Month)}"
            } + (Until is { } until ? " until " + until.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "");
        }
    }

    static string Ordinal(int n) => n + ((n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>
    /// Whether the rule falls on <paramref name="date"/>. Every second day or week is counted from <paramref name="from"/>, an
    /// occurrence of the same task; weeks begin on Monday.
    /// </summary>
    bool Matches(DateTime date, DateTime from) => Kind switch
    {
        TaskRepeatKind.Daily => (date.Date - from.Date).Days % Interval == 0,
        TaskRepeatKind.Weekdays => MyDays.IsTaskWeekday(date),
        TaskRepeatKind.Weekly => Days.Contains(date.DayOfWeek) && (Week(date) - Week(from)) % Interval == 0,
        _ => (Kind == TaskRepeatKind.Monthly || date.Month == Month) && date.Day == Math.Min(MonthDay, DateTime.DaysInMonth(date.Year, date.Month))
    };

    static int Week(DateTime date) => (date.Date - DateTime.MinValue).Days / 7;   // 1 January 0001 was a Monday

    /// <summary>The first day of a new series.</summary>
    public DateTime FirstOnOrAfter(DateTime date)
    {
        var day = date.Date;
        while (!(Kind == TaskRepeatKind.Weekly ? Days.Contains(day.DayOfWeek) : Matches(day, date)) && !GaveUp(date, day)) day = day.AddDays(1);
        return day;
    }

    // A whole year marked as days off would leave no weekday to find.
    bool GaveUp(DateTime start, DateTime day) => Kind == TaskRepeatKind.Weekdays && (day - start).TotalDays > 366;

    /// <summary>
    /// The occurrence after <paramref name="scheduled"/> that is still ahead of <paramref name="now"/>, or null past the end date:
    /// missed ones are skipped, so a daily task ignored for a week comes back once. It follows the schedule, not the moment the task
    /// was ticked off.
    /// </summary>
    public DateTime? Next(DateTime scheduled, bool allDay, DateTime now)
    {
        var time = allDay ? TimeSpan.Zero : scheduled.TimeOfDay;
        var day = scheduled.Date.AddDays(1);
        var earliest = allDay ? now.Date.AddDays(1) : now.TimeOfDay < time ? now.Date : now.Date.AddDays(1);
        if (day < earliest) day = earliest;
        var start = day;
        while (!Matches(day, scheduled) && !GaveUp(start, day)) day = day.AddDays(1);
        return day > Until ? null : day.Add(time);
    }

    /// <summary>
    /// The later occurrences in the days from <paramref name="from"/> up to, not including, <paramref name="to"/>, to mark ahead of time.
    /// None for every day and every weekday: a mark on each day would say nothing.
    /// </summary>
    public IEnumerable<DateTime> Upcoming(DateTime scheduled, DateTime from, DateTime to, DateTime today)
    {
        if (Kind == TaskRepeatKind.Weekdays || (Kind == TaskRepeatKind.Daily && Interval == 1)) yield break;
        var day = new[] { scheduled.Date.AddDays(1), today.Date.AddDays(1), from.Date }.Max();
        for (; day < to.Date && !(day > Until); day = day.AddDays(1))
            if (Matches(day, scheduled)) yield return day;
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

    /// <summary>The next occurrence, or null when the rule is unknown or has ended.</summary>
    public TaskRepeat? Next(DateTime now) =>
        ParsedRule()?.Next(Scheduled, AllDay, now) is { } next ? this with { Scheduled = next } : null;

    /// <summary>The later occurrences in a range of days, with their time.</summary>
    public IEnumerable<DateTime> Upcoming(DateTime from, DateTime to, DateTime today) =>
        ParsedRule()?.Upcoming(Scheduled, from, to, today).Select(day => day + (AllDay ? TimeSpan.Zero : Scheduled.TimeOfDay))
        ?? Enumerable.Empty<DateTime>();
}

/// <summary>A parsed task line: title, due time and the repeat, or null for a one-off task.</summary>
public readonly record struct ParsedRepeatingTask(string Title, DateTime? DueTime, bool AllDay, TaskRepeat? Repeat);

/// <summary>Reads "every Monday" and the like (English and Indonesian) out of quick-add text.</summary>
public static class TaskRepeatInput
{
    internal const string DayWord = @"(?:mon(?:days?)?|tue(?:s(?:days?)?)?|wed(?:nesdays?)?|thu(?:rs?(?:days?)?)?|fri(?:days?)?|sat(?:urdays?)?|sun(?:days?)?|senin|selasa|rabu|kamis|jum'?at|sabtu|minggu)";
    const string DayList = @"(?:hari\s+)?(?<day>" + DayWord + @")\b(?:\s*(?:,|&|\band\b|\bdan\b)\s*(?:(?:and|dan)\s+)?(?<day>" + DayWord + @")\b)*";
    const string MonthWord = @"(?<mon>jan(?:uary|uari)?|feb(?:ruary|ruari)?|mar(?:ch|et)?|apr(?:il)?|may|mei|june?|juni|july?|juli|aug(?:ust)?|agu(?:stus)?|ags|sep(?:t(?:ember)?)?|o[ck]t(?:ober)?|nov(?:ember)?|de[cs](?:ember)?)\b";
    // "12 March", "12th of March", "March 12", "tanggal 12 maret"; not the 12 of "March 12:00".
    internal const string DayMonth = @"(?:(?:the|tanggal|tgl)\s+)?(?:(?<date>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?" + MonthWord +
        "|" + MonthWord + @"\s+(?:the\s+)?(?<date>\d{1,2})(?:st|nd|rd|th)?\b(?!:)(?!\s*(?:am|pm)\b))";
    static readonly Regex Phrase = new(
        @"\b(?:every|setiap|tiap)\s+(?:" +
        @"(?<weekdays>weekdays?|hari\s+kerja)" +
        @"|(?:(?<n>\d{1,2})|other|second)\s+(?:(?<weeks>weeks?|minggu)\b(?:\s+(?:(?:on|pada)\s+)?" + DayList + @")?|(?<days>days?|hari)(?!\s+kerja))" +
        @"|other\s+(?<weeks>)" + DayList +
        @"|(?<week>week|minggu)(?!\s*(?:,|&|and\b|dan\b))" +
        "|" + DayList +
        @"|(?:year|tahun)(?:\s+(?:(?:on|pada)\s+)?" + DayMonth + @")?(?<year>)" +
        "|" + DayMonth + @"(?<year>)" +
        @"|(?:month|bulan)(?:\s+(?:on\s+)?(?:the\s+)?(?:(?:tanggal|tgl)\s+)?(?<date>\d{1,2})(?:st|nd|rd|th)?\b(?!:)(?!\s*(?:am|pm|m|min|mins|menit|h|hr|hours|jam)\b))?(?<month>)" +
        @"|(?<date>\d{1,2})(?:st|nd|rd|th)(?:\s+of\s+(?:the|every|each)\s+month)?(?<month>)" +
        @"|(?<daily>day|hari)" +
        @")\b|\b(?<weekdays>weekdays)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // The end of a repeat: "until 30 June", "until 30 June 2027", "until 2027-06-30", "until June" (its last day). "until 18:00" is not one.
    static readonly Regex UntilPhrase = new(
        @"\b(?:until|till?|sampai|hingga)\s+(?:(?<iso>\d{4}[-/]\d{1,2}[-/]\d{1,2})\b|" +
        "(?:" + DayMonth + "|" + @"(?:(?:the\s+)?end\s+of\s+|akhir\s+)?" + MonthWord + @")(?:,?\s+(?<y>\d{4})\b(?!:))?)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Takes the repeat words out of the text. "every week", "every month" and "every year" repeat on the day of <paramref name="baseDate"/>.</summary>
    public static (string Text, TaskRepeatRule? Rule) Extract(string input, DateTime baseDate)
    {
        string text = (input ?? "").Trim();
        var m = Phrase.Match(text);
        if (!m.Success) return (text, null);

        TaskRepeatRule? rule = null;
        DayOfWeek[] Listed() => m.Groups["day"].Captures.Select(c => ToDay(c.Value)).ToArray();
        // "every other" and "every second" mean 2.
        int interval = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : 2;
        if (m.Groups["weekdays"].Success) rule = TaskRepeatRule.Weekdays;
        else if (m.Groups["days"].Success || m.Groups["weeks"].Success)
        {
            if (interval >= 1)
                rule = m.Groups["days"].Success ? TaskRepeatRule.EveryDays(interval)
                    : TaskRepeatRule.EveryWeeks(interval, m.Groups["day"].Success ? Listed() : new[] { baseDate.DayOfWeek });
        }
        else if (m.Groups["year"].Success)
        {
            var (month, day) = m.Groups["mon"].Success
                ? (ToMonth(m.Groups["mon"].Value), int.Parse(m.Groups["date"].Value, CultureInfo.InvariantCulture)) : (baseDate.Month, baseDate.Day);
            if (TaskRepeatRule.IsYearDay(month, day)) rule = TaskRepeatRule.Yearly(month, day);
        }
        else if (m.Groups["week"].Success) rule = TaskRepeatRule.Weekly(baseDate.DayOfWeek);
        else if (m.Groups["day"].Success) rule = TaskRepeatRule.Weekly(Listed());
        else if (m.Groups["month"].Success)
        {
            int day = m.Groups["date"].Success ? int.Parse(m.Groups["date"].Value, CultureInfo.InvariantCulture) : baseDate.Day;
            if (day is >= 1 and <= 31) rule = TaskRepeatRule.Monthly(day);
        }
        else rule = TaskRepeatRule.Daily;

        string rest = Without(text, m);
        if (rule is not null && UntilPhrase.Match(rest) is { Success: true } end && ToDate(end, baseDate) is { } until)
        {
            rule = rule.EndingOn(until);
            rest = Without(rest, end);
        }
        // Only the words "Every Monday": that is the title, there is nothing to repeat.
        return rule is null || rest.Length == 0 ? (text, null) : (rest, rule);
    }

    internal static string Without(string text, Match m) => Regex.Replace(text.Remove(m.Index, m.Length), @"\s{2,}", " ").Trim();

    // Without a year: the first such day from the base date on.
    internal static DateTime? ToDate(Match m, DateTime baseDate)
    {
        if (m.Groups["iso"].Success)
            return DateTime.TryParseExact(m.Groups["iso"].Value.Replace('/', '-'), "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso) ? iso : null;
        int month = ToMonth(m.Groups["mon"].Value);
        DateTime? In(int year)
        {
            if (year is < 1 or > 9999) return null;
            int last = DateTime.DaysInMonth(year, month);
            int day = m.Groups["date"].Success ? int.Parse(m.Groups["date"].Value, CultureInfo.InvariantCulture) : last;
            return day >= 1 && day <= last ? new DateTime(year, month, day) : null;
        }
        if (m.Groups["y"].Success) return In(int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture));
        return In(baseDate.Year) is { } soon && soon >= baseDate.Date ? soon : In(baseDate.Year + 1);
    }

    static int ToMonth(string word) => word.ToLowerInvariant()[..3] switch
    {
        "jan" => 1, "feb" => 2, "mar" => 3, "apr" => 4, "may" or "mei" => 5, "jun" => 6, "jul" => 7,
        "aug" or "agu" or "ags" => 8, "sep" => 9, "oct" or "okt" => 10, "nov" => 11, _ => 12
    };

    internal static DayOfWeek ToDay(string word) => word.ToLowerInvariant() switch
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

    // The repeat and the day named in the text. "Every 2 weeks from Friday" repeats on Fridays, so the rule is read again from that day.
    static (string Text, TaskRepeatRule? Rule, DateTime? Day) Read(string input, DateTime baseDate, DateTime today, bool readDay)
    {
        var (rest, rule) = Extract(input, baseDate);
        if (!readDay || TaskDateInput.Extract(rest, today) is not { Day: { } day } dated) return (rest, rule, null);
        if (rule is null) return (dated.Text, null, day);
        (rest, rule) = Extract(input, day);
        return (TaskDateInput.Extract(rest, today).Text, rule, day);
    }

    // A named day is meant as such: 9:00 "today" does not move to tomorrow once it has passed.
    static ParsedTaskInput On(DateTime? day, ParsedTaskInput parsed) =>
        day is not { } at ? parsed
        : parsed.DueTime is { } due && !parsed.AllDay ? parsed with { DueTime = at + due.TimeOfDay }
        : parsed with { DueTime = at, AllDay = true };

    /// <summary>
    /// A new task on the day its text names, or else on the selected date. A repeating one starts on its first matching day from
    /// there, all day when no time is given.
    /// </summary>
    public static ParsedRepeatingTask ParseNew(string input, DateTime now, int? explicitDueMinutes = null, DateTime? selectedDate = null) =>
        ParseNew(input, now, explicitDueMinutes, selectedDate, readDay: true);

    static ParsedRepeatingTask ParseNew(string input, DateTime now, int? explicitDueMinutes, DateTime? selectedDate, bool readDay)
    {
        var baseDate = (selectedDate ?? now).Date;
        var (rest, rule, day) = Read(input, baseDate, now, readDay);
        if (day is { } named) selectedDate = baseDate = named;
        var parsed = On(day, AgendaLogic.ParseTaskInput(rest, now, explicitDueMinutes, selectedDate));
        if (rule is null) return new(parsed.Title, parsed.DueTime, parsed.AllDay, null);
        var (due, allDay) = Start(rule, parsed.DueTime, parsed.AllDay, baseDate);
        return new(parsed.Title, due, allDay, new TaskRepeat(rule.ToString(), due, allDay));
    }

    /// <summary>
    /// An edited task. With the same repeat words only this occurrence moves to the selected day; a changed time also applies to the
    /// later ones. New repeat words start the schedule again, and removed words make it a one-off task. A day added to the text wins
    /// over the selected one; a title that already had such words keeps them.
    /// </summary>
    public static ParsedRepeatingTask ParseEdit(string input, DateTime now, int? explicitDueMinutes, DateTime selectedDate,
        DateTime? originalDue, bool originalAllDay, TaskRepeat? original, string? originalTitle = null)
    {
        bool readDay = TaskDateInput.Extract(originalTitle ?? "", now).Day is null;
        var (rest, rule, day) = Read(input, selectedDate.Date, now, readDay);
        if (rule is null || original?.ParsedRule() is not { } oldRule || !rule.EndingOn(null).Equals(oldRule.EndingOn(null)))
        {
            if (rule is not null) return ParseNew(input, now, explicitDueMinutes, selectedDate, readDay);
            var once = On(day, AgendaLogic.ParseTaskEdit(rest, now, explicitDueMinutes, day ?? selectedDate, originalDue, originalAllDay));
            return new(once.Title, once.DueTime, once.AllDay, null);
        }

        original = original with { Rule = rule.ToString() };   // only its end date can differ
        selectedDate = day ?? selectedDate;
        var parsed = On(day, AgendaLogic.ParseTaskEdit(rest, now, explicitDueMinutes, selectedDate, originalDue, originalAllDay));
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

    /// <summary>What quick add understood, "Dentist · Wed 23 Dec 10:00 · every week", or empty while the text names no day, time, repeat or steps.</summary>
    public static string Preview(string input, DateTime now, DateTime selectedDate)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var task = ParseNew(input, now, null, selectedDate);
        var (title, steps) = TaskSteps.Split(task.Title);
        if (steps != null) title += $" · {steps.Count} steps";
        if (task.DueTime is not { } due) return steps == null ? "" : title;
        string day = due.Date == now.Date ? "Today" : due.Date == now.Date.AddDays(1) ? "Tomorrow"
            : due.ToString("ddd ", CultureInfo.InvariantCulture) + DateDisplay.Short(due) + (due.Year == now.Year ? "" : due.ToString(" yyyy", CultureInfo.InvariantCulture));
        return $"{title} · {day}{(task.AllDay ? "" : $" {due:HH:mm}")}" + (task.Repeat?.ParsedRule() is { } rule ? " · " + rule.Text : "");
    }

    /// <summary>End dates offered in the menu for a series on <paramref name="day"/>.</summary>
    public static IReadOnlyList<(string Label, DateTime Until)> EndChoices(DateTime day) => new[]
    {
        ("After a month", day.Date.AddMonths(1)), ("After 3 months", day.Date.AddMonths(3)),
        ("After 6 months", day.Date.AddMonths(6)), ("After a year", day.Date.AddYears(1))
    };

    /// <summary>The menu's choices for a task on <paramref name="day"/>, plus its current rule when that is another one.</summary>
    public static IReadOnlyList<TaskRepeatRule> Choices(DateTime day, TaskRepeatRule? current)
    {
        var choices = new List<TaskRepeatRule>
        {
            TaskRepeatRule.Daily, TaskRepeatRule.Weekdays, TaskRepeatRule.Weekly(day.DayOfWeek), TaskRepeatRule.EveryWeeks(2, day.DayOfWeek),
            TaskRepeatRule.Monthly(day.Day), TaskRepeatRule.Yearly(day.Month, day.Day)
        };
        if (current is not null && !choices.Contains(current)) choices.Add(current);
        return choices;
    }
}
