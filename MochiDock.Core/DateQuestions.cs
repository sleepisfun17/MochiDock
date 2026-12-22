using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>Questions about days and other cities for the command box: "days until 8 Feb", "days since 1 March", "45 days from now", "time in Tokyo".</summary>
public static partial class DateQuestions
{
    [GeneratedRegex(@"^(?:how\s+many\s+)?(?:(?<unit>days?|weeks?)\s+)?(?<way>until|till|since|to(?=\s+\d))\s+(?<day>\S.*?)\??$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DaysUntil();
    [GeneratedRegex(@"^(?<n>\d{1,4})\s+(?<unit>days?|weeks?|hari|minggu)\s+(?<way>from\s+(?:now|today)|ago|lagi|yang\s+lalu)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FromNow();
    [GeneratedRegex(@"^(?:(?:what(?:'s|\s+is)\s+the\s+)?time\s+in|jam\s+(?:berapa\s+)?di)\s+(?<city>\S.*?)\??$|^(?<city>\S.*?)\s+time$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeIn();

    /// <summary>The answer and what to copy from it, or null when the text is not such a question.</summary>
    public static (string Text, string Copy)? Answer(string? text, DateTime now)
    {
        string input = (text ?? "").Trim();
        var today = now.Date;
        if (DaysUntil().Match(input) is { Success: true } asked)
        {
            bool since = asked.Groups["way"].Value.Equals("since", StringComparison.OrdinalIgnoreCase);
            // The task reader wants a title, and gives it back alone when the rest is one whole date.
            var (rest, found) = TaskDateInput.Extract("x " + asked.Groups["day"].Value, today);
            if (rest != "x" || found is not { } day) return null;
            if (since && day > today) day = day.AddYears(-1);
            int days = Math.Abs((day - today).Days);
            string count = $"{days} {(days == 1 ? "day" : "days")}";
            if (days >= 14) count += $" ({days / 7} weeks{(days % 7 == 0 ? "" : $" {days % 7} d")})";
            if (day == today) return ("That is today", "0");
            return (day < today ? $"{count} since {Full(day)}" : $"{count} until {Full(day)}", days.ToString(CultureInfo.InvariantCulture));
        }
        if (FromNow().Match(input) is { Success: true } ahead)
        {
            int days = int.Parse(ahead.Groups["n"].Value, CultureInfo.InvariantCulture) * (char.ToLowerInvariant(ahead.Groups["unit"].Value[0]) is 'w' or 'm' ? 7 : 1);
            string way = ahead.Groups["way"].Value;
            bool back = way.EndsWith("ago", StringComparison.OrdinalIgnoreCase) || way.EndsWith("lalu", StringComparison.OrdinalIgnoreCase);
            string day = Full(today.AddDays(back ? -days : days));
            return ($"{input} is {day}", day);
        }
        if (TimeIn().Match(input) is { Success: true } where)
        {
            string typed = where.Groups["city"].Value;
            string city = SecondClock.Normalize(typed);
            if (city.Length == 0 && typed.Length >= 3) city = SecondClock.Cities.FirstOrDefault(c => c.StartsWith(typed, StringComparison.OrdinalIgnoreCase)) ?? "";
            string time = SecondClock.Text(city, new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Local)));
            return time.Length == 0 ? null : (time, time[^5..]);
        }
        return null;
    }

    private static string Full(DateTime day) => day.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
}
