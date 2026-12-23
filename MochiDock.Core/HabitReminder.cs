namespace MochiDock.Core;

/// <summary>One quiet notice in the evening while a habit of the Countdowns tab is not ticked. Off by default.</summary>
public static class HabitReminder
{
    public const string DefaultTime = "20:00";
    private const int MaxName = 24;

    /// <summary>From the chosen time until midnight, once a day; a day whose time has not come or that had its notice waits for the next one.</summary>
    public static bool IsTime(string? time, DateTime now, string? shownOn) =>
        shownOn != ActivityLedger.Key(now) && TimeInput.TryParse(time, out var at) && now.TimeOfDay >= at;

    public const string Title = "Not ticked yet";

    /// <summary>"Read, Walk", "Read and 2 more" from three habits on, or null when nothing is open.</summary>
    public static string? Text(IReadOnlyList<string> open)
    {
        if (open.Count == 0) return null;
        string names = string.Join(", ", open.Take(open.Count == 2 ? 2 : 1).Select(n => n.Length <= MaxName ? n : n[..(MaxName - 1)].TrimEnd() + "…"));
        return names + (open.Count > 2 ? $" and {open.Count - 1} more" : "");
    }
}
