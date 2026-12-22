using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>
/// Reads the day out of quick-add text, in English and Indonesian: "tomorrow", "on Friday", "next Monday", "5 January", "in 3 days",
/// "on the 25th", "besok", "Jumat depan". Counted from today, whatever day the calendar shows.
/// </summary>
public static class TaskDateInput
{
    const string IndonesianDay = @"senin|selasa|rabu|kamis|jum'?at|sabtu";
    const string Count = @"(?<n>\d{1,3})\s+(?:(?<days>days?|hari)|(?<weeks>weeks?|minggu)|(?<months>months?|bulan))";
    // A bare weekday counts only at the end or before a time ("Dentist Friday 10:00"), so "Friday report" stays a title. Words in
    // quotes stay, and so does the end of "until Friday".
    static readonly Regex Phrase = new(
        @"(?<!\b(?:until|till?|sampai|hingga)\s+)(?<![""“'‘])\b(?:(?:on|by|for|from|starting|untuk|pada|mulai)\s+)?(?:" +
        @"(?<iso>\d{4}[-/]\d{1,2}[-/]\d{1,2})\b" +
        "|" + TaskRepeatInput.DayMonth + @"(?:,?\s+(?<y>\d{4})\b(?!:))?" +
        @"|(?<after>day\s+after\s+tomorrow|lusa)\b" +
        @"|(?<tomorrow>tomorrow|tmrw|tmr|besok)\b(?!['’])" +
        @"|(?<today>today|hari\s+ini)\b(?!['’])" +
        @"|(?:in|dalam)\s+" + Count + @"\b" +
        "|" + Count + @"\s+lagi\b" +
        @"|(?<nextweek>next\s+week|(?<!hari\s+)minggu\s+depan)\b" +
        @"|(?<nextmonth>next\s+month|bulan\s+depan)\b" +
        @"|next\s+(?<next>" + TaskRepeatInput.DayWord + @")\b(?!['’])" +
        @"|(?:hari\s+(?<next>minggu)|(?:hari\s+)?(?<next>" + IndonesianDay + @"))\s+depan\b" +
        @"|(?:on|by|this|hari)\s+(?<weekday>" + TaskRepeatInput.DayWord + @")\b(?!['’])" +
        @"|(?<weekday>monday|tuesday|wednesday|thursday|friday|saturday|sunday|" + IndonesianDay + @")\b(?=\s*(?:$|at\b|jam\b|pukul\b|\d{1,2}:\d{2}|\d{1,2}\s*(?:am|pm)\b))" +
        @"|(?:on\s+the\s+(?<date>\d{1,2})(?:st|nd|rd|th)|(?:tanggal|tgl)\s+(?<date>\d{1,2}))\b(?!:)" +
        ")",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The text without its day, and the day; null when it names none or nothing else is left as the title.</summary>
    public static (string Text, DateTime? Day) Extract(string input, DateTime today)
    {
        string text = (input ?? "").Trim();
        var m = Phrase.Match(text);
        if (!m.Success || Resolve(m, today.Date) is not { } day) return (text, null);
        string rest = TaskRepeatInput.Without(text, m);
        return rest.Length == 0 ? (text, null) : (rest, day);
    }

    static DateTime? Resolve(Match m, DateTime today)
    {
        bool Has(string group) => m.Groups[group].Success;
        if (Has("iso") || Has("mon")) return TaskRepeatInput.ToDate(m, today);
        if (Has("today")) return today;
        if (Has("tomorrow")) return today.AddDays(1);
        if (Has("after")) return today.AddDays(2);
        if (Has("nextweek")) return today.AddDays(7);
        if (Has("nextmonth")) return today.AddMonths(1);
        if (Has("n"))
        {
            int n = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            return Has("days") ? today.AddDays(n) : Has("weeks") ? today.AddDays(7 * n) : today.AddMonths(n);
        }
        int weekday = ((int)today.DayOfWeek + 6) % 7;   // Monday is 0
        if (Has("next"))   // of the week after this one, which begins on Monday
            return today.AddDays(7 - weekday + ((int)TaskRepeatInput.ToDay(m.Groups["next"].Value) + 6) % 7);
        if (Has("weekday"))
        {
            int ahead = ((int)TaskRepeatInput.ToDay(m.Groups["weekday"].Value) - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(ahead == 0 ? 7 : ahead);
        }
        // "on the 25th": the next month that has that day.
        int date = int.Parse(m.Groups["date"].Value, CultureInfo.InvariantCulture);
        if (date is < 1 or > 31) return null;
        var month = new DateTime(today.Year, today.Month, 1);
        while (date > DateTime.DaysInMonth(month.Year, month.Month) || month.AddDays(date - 1) < today) month = month.AddMonths(1);
        return month.AddDays(date - 1);
    }
}
