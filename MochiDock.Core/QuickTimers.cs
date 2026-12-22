using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>A kitchen-style timer from the Focus card. It counts to a time of day, so sleep or a restart does not stop it.</summary>
public sealed class QuickTimer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public DateTimeOffset EndsAt { get; set; }
    /// <summary>Its end was already announced.</summary>
    public bool Told { get; set; }
}

/// <summary>Reads "tea 4 min", and says how much time is left and that a timer ended.</summary>
public static partial class QuickTimers
{
    public const int MaxTimers = 6, MaxNameLength = 40;
    private const int PerRow = 3;
    private static readonly TimeSpan Longest = TimeSpan.FromHours(24);

    /// <summary>A timer that ended longer ago than this is not announced any more; the card still lists it.</summary>
    public static readonly TimeSpan AnnounceWithin = TimeSpan.FromHours(1);
    /// <summary>How long an ended timer stays listed.</summary>
    public static readonly TimeSpan KeepEnded = TimeSpan.FromHours(2);

    private const string Length = @"(?:(?<h>\d+(?:[.,]\d+)?)\s*(?:hours?|hrs?|h)\b\s*)?(?:(?<m>\d+)\s*(?:minutes?|mins?|m)\b\s*)?(?:(?<s>\d+)\s*(?:seconds?|secs?|s)\b)?";

    [GeneratedRegex(@"^(?:(?<name>.*?)\s+)??" + Length + @"$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LengthLast();
    [GeneratedRegex("^" + Length + @"\s+(?<name>\D.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LengthFirst();
    [GeneratedRegex(@"^(?:(?<name>.*?)\s+)?(?<m>\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex MinutesOnly();
    [GeneratedRegex(@"\s+(?:for|in)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JoiningWord();

    /// <summary>
    /// A name and a length from "tea 4 min", "4m tea", "laundry 1h 30m", "pasta for 9" (minutes) or "90 sec".
    /// Null when there is no length, or it is zero or longer than a day.
    /// </summary>
    public static (string Name, TimeSpan Length)? Parse(string? text)
    {
        string input = (text ?? "").Trim();
        foreach (var pattern in new[] { LengthLast(), LengthFirst(), MinutesOnly() })
        {
            var match = pattern.Match(input);
            if (!match.Success || !(match.Groups["h"].Success || match.Groups["m"].Success || match.Groups["s"].Success)) continue;
            double seconds = Number(match.Groups["h"]) * 3600 + Number(match.Groups["m"]) * 60 + Number(match.Groups["s"]);
            if (seconds < 1 || seconds > Longest.TotalSeconds) return null;
            var length = TimeSpan.FromSeconds(Math.Round(seconds));
            string name = JoiningWord().Replace(match.Groups["name"].Value.Trim(), "").Trim();
            if (name.Length == 0 || name.Equals("for", StringComparison.OrdinalIgnoreCase)) name = Describe(length) + " timer";
            else if (name.Length > MaxNameLength) name = name[..MaxNameLength].TrimEnd();
            return (char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..], length);
        }
        return null;
    }

    private static double Number(Group group) =>
        group.Success && double.TryParse(group.Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : 0;

    private static string Describe(TimeSpan length)
    {
        var parts = new List<string>();
        if (length.TotalHours >= 1) parts.Add($"{(int)length.TotalHours} h");
        if (length.Minutes > 0) parts.Add($"{length.Minutes} min");
        if (length.Seconds > 0) parts.Add($"{length.Seconds} s");
        return string.Join(" ", parts);
    }

    /// <summary>"4:00", "1:05:09", or "Done 14:05" (<paramref name="zone"/> is the user's time zone).</summary>
    public static string TimeText(QuickTimer timer, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (timer.EndsAt <= now) return "Done " + ClockTime(timer, zone);
        var left = TimeSpan.FromSeconds(Math.Ceiling((timer.EndsAt - now).TotalSeconds));
        return left.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{left.Minutes}:{left.Seconds:00}");
    }

    /// <summary>"Tea is done", or "Tea finished at 14:05" when the notice had to wait.</summary>
    public static string EndText(IReadOnlyList<QuickTimer> ended, DateTimeOffset now, TimeZoneInfo zone) =>
        ended.Count == 1 && now - ended[0].EndsAt >= TimeSpan.FromMinutes(1) ? $"{ended[0].Name} finished at {ClockTime(ended[0], zone)}"
        : $"{string.Join(", ", ended.Select(t => t.Name))} {(ended.Count == 1 ? "is" : "are")} done";

    private static string ClockTime(QuickTimer timer, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(timer.EndsAt, zone).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The Focus card's height: its own rows, and one row for every three timers.</summary>
    public static double CardHeight(int timers) => 212 + (timers + PerRow - 1) / PerRow * 38;
}
