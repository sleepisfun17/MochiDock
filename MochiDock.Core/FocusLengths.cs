using System.Globalization;

namespace MochiDock.Core;

/// <summary>The lengths of the focus timer in minutes, and how a time left is written.</summary>
public static class FocusLengths
{
    public const int DefaultFocus = 25, DefaultLongFocus = 50, DefaultBreak = 5, MaxFocus = 120, MaxBreak = 60;

    /// <summary>A saved length, or the default when it is not a usable one.</summary>
    public static int Valid(int minutes, int max, int fallback) => minutes >= 1 && minutes <= max ? minutes : fallback;

    /// <summary>Reads "25", "25m" or "25 min". Null when it is not a whole number of minutes from 1 to <paramref name="max"/>.</summary>
    public static int? Parse(string? text, int max)
    {
        string number = (text ?? "").Trim().ToLowerInvariant();
        foreach (string unit in new[] { "minutes", "min", "m" })
            if (number.EndsWith(unit, StringComparison.Ordinal)) { number = number[..^unit.Length].TrimEnd(); break; }
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) && minutes >= 1 && minutes <= max ? minutes : null;
    }

    /// <summary>"25:00", and "90:00" for an hour and a half.</summary>
    public static string Clock(TimeSpan left) => $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
}
