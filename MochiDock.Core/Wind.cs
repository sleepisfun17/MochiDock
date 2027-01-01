using System.Globalization;

namespace MochiDock.Core;

/// <summary>How hard the wind makes cycling. MochiDock's own steps, the same as in the Mochi phone app (its <c>Wind.kt</c>), not an official scale.</summary>
public enum WindLevel { Light, Breezy, Strong, VeryStrong }

/// <summary>Wind in m/s, 10 m above the ground. <paramref name="From"/> is where it comes from, in degrees.</summary>
public sealed record Wind(double Speed, double? Gust, int? From)
{
    /// <summary>By the numbers as they are shown, so the same number always has the same color.</summary>
    public WindLevel Level => (Winds.Round(Speed), Winds.Round(Gust ?? 0)) switch
    {
        ( >= 10, _) or (_, >= 15) => WindLevel.VeryStrong,
        ( >= 7, _) or (_, >= 12) => WindLevel.Strong,
        ( >= 4, _) or (_, >= 8) => WindLevel.Breezy,
        _ => WindLevel.Light
    };

    public string? FromName => From is { } d ? Winds.Directions[((int)Math.Round(d / 45.0, MidpointRounding.AwayFromZero) % 8 + 8) % 8] : null;

    /// <summary>A character arrow that points where the wind blows to, for the taskbar's text; "↘" when the direction is not known.</summary>
    public string Arrow => From is { } d ? "↓↙←↖↑↗→↘".Substring(((int)Math.Round(d / 45.0, MidpointRounding.AwayFromZero) % 8 + 8) % 8, 1) : "↘";

    public string SpeedText => Winds.Number(Speed);
    public string GustText => Gust is { } g ? "/" + Winds.Number(g) : "";

    /// <summary>"Strong: 8 m/s, gusts 13, from the west".</summary>
    public string Text => $"{Winds.Name(Level)}: {SpeedText} m/s" + (Gust is { } g ? $", gusts {Winds.Number(g)}" : "") + (FromName is { } from ? $", from the {from}" : "");
}

/// <summary><paramref name="Text"/> is about the wind to look out for, <paramref name="Easier"/> about when it is lighter.
/// <paramref name="From"/> is the direction at its strongest hour.</summary>
public sealed record WindOutlook(string Text, WindLevel Level, string? Easier, int? From)
{
    /// <summary>Only the time of a stretch: "12:00 to 17:00", "until 09:00".</summary>
    public string When => Text[(Text.IndexOf(" wind ", StringComparison.Ordinal) + 6)..].Split(',')[0];
    public string ToolTip => Easier is null ? Text : $"{Text}\n{Easier}";
}

public static class Winds
{
    internal static readonly string[] Directions = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];

    internal static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    internal static string Number(double value) => Round(value).ToString(CultureInfo.InvariantCulture);

    public static string Name(WindLevel level) => level == WindLevel.VeryStrong ? "Very strong" : level.ToString();

    /// <summary>Wind shares the colors of the UV index and air quality: green, yellow, orange and red.</summary>
    public static IndexLevel Index(WindLevel level) => level switch
    {
        WindLevel.Light => IndexLevel.Good, WindLevel.Breezy => IndexLevel.Moderate, WindLevel.Strong => IndexLevel.Elevated, _ => IndexLevel.High
    };

    /// <summary>The place on windy.com, or null without a position. Two decimals: about a kilometer.</summary>
    public static string? WindyUrl(double latitude, double longitude) => latitude == 0 && longitude == 0 ? null
        : string.Create(CultureInfo.InvariantCulture, $"https://www.windy.com/?{latitude:0.00},{longitude:0.00},10");

    /// <summary>The first stretch of strong wind, else of breezy wind, in these hours. One weaker hour in between does not end it.</summary>
    public static WindOutlook? Outlook(IReadOnlyList<(DateTime At, Wind Wind)> hours, DateTime now)
    {
        if (hours.Count == 0) return null;
        bool On(int i, WindLevel least) => i >= 0 && i < hours.Count && hours[i].Wind.Level >= least;
        int End(int first, WindLevel least)
        {
            int last = first;
            while (On(last + 1, least) || On(last + 2, least)) last++;
            return last;
        }
        string At(DateTime time, bool day = true) => (day && time.Date > now.Date ? "tomorrow " : "") + DateDisplay.HourLabel(time);

        foreach (var least in new[] { WindLevel.Strong, WindLevel.Breezy })
        {
            int first = 0;
            while (first < hours.Count && !On(first, least)) first++;
            if (first == hours.Count) continue;
            int last = End(first, least);
            var run = hours.Skip(first).Take(last - first + 1).Select(h => h.Wind).ToList();
            DateTime start = hours[first].At, end = hours[last].At.AddHours(1);
            string time = (first == 0, last == hours.Count - 1) switch
            {
                (true, true) => $"for the next {hours.Count} hours",
                (true, false) => $"until {At(end)}",
                (false, true) => $"from {At(start)}",
                _ => $"{At(start)} to {At(end, day: start.Date <= now.Date)}"
            };
            var peak = run.MaxBy(w => w.Speed)!;
            string text = $"{Name(least)} wind {time}, up to {peak.SpeedText} m/s" + (run.Max(w => w.Gust) is { } gust ? $", gusts {Number(gust)}" : "");

            string? easier = null;
            if (least == WindLevel.Strong)
            {
                int before = first;
                while (On(before - 1, WindLevel.Breezy)) before--;
                int after = End(first, WindLevel.Breezy);
                var parts = new List<string>(2);
                if (before > 0) parts.Add($"before {At(hours[before].At)}");
                if (after < hours.Count - 1) parts.Add($"after {At(hours[after].At.AddHours(1))}");
                if (parts.Count > 0) easier = "Easier to ride " + string.Join(" and ", parts);
            }
            return new WindOutlook(text, run.Max(w => w.Level), easier, peak.From);
        }
        return new WindOutlook($"Light wind for the next {hours.Count} hours", WindLevel.Light, null, hours[0].Wind.From);
    }
}
