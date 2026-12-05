using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MochiDock.Core;

/// <summary>A date the user counts down to (a trip, a release, Eid...). Kept in the settings, so it exports with them.</summary>
public sealed class Countdown
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    /// <summary>The date as "yyyy-MM-dd".</summary>
    public string Date { get; set; } = "";
    /// <summary>Comes back every year on the same month and day (a birthday, an anniversary).</summary>
    public bool RepeatsYearly { get; set; }
    /// <summary>May show in the resting capsule when it is close (<see cref="CountdownPolicy.CapsuleDays"/>).</summary>
    public bool ShowInCapsule { get; set; } = true;
}

/// <summary>A daily habit to tick off (water, stretching, reading...). Kept in the settings; the ticks are in the activity ledger.</summary>
public sealed class HabitDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
}

/// <summary>One countdown on its next date.</summary>
/// <param name="Country">For an automatic holiday: "jp" or "id", so the card can draw the flag; otherwise null.</param>
public sealed record UpcomingCountdown(string Id, string Title, DateTime Date, int DaysLeft, bool ShowInCapsule, bool IsAutomatic, string? Country = null);

/// <summary>
/// Countdown dates and wording: the next occurrence (a yearly one rolls to next year once passed; 29 February falls on the
/// 28th in other years), days left, the order shown, and the capsule line. Pure so the rules can be tested.
/// </summary>
public static class CountdownPolicy
{
    /// <summary>A countdown flagged for the capsule shows there from this many days before.</summary>
    public const int CapsuleDays = 7;
    public const int MaxTitleLength = 24;

    public static DateTime? ParseDate(string? text) =>
        DateTime.TryParseExact((text ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    public static string FormatDate(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The next date on or after today, or null for a one-off date that has passed (or an unreadable one).</summary>
    public static DateTime? Next(Countdown countdown, DateTime today)
    {
        if (ParseDate(countdown.Date) is not { } date) return null;
        today = today.Date;
        if (!countdown.RepeatsYearly) return date >= today ? date : null;
        var thisYear = OnYear(date, today.Year);
        return thisYear >= today ? thisYear : OnYear(date, today.Year + 1);
    }

    static DateTime OnYear(DateTime date, int year) =>
        new(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));

    /// <summary>The countdowns still ahead, nearest first.</summary>
    public static IReadOnlyList<UpcomingCountdown> Upcoming(IEnumerable<Countdown> countdowns, DateTime today) =>
        countdowns
            .Select(c => (c, next: Next(c, today)))
            .Where(x => x.next is not null && !string.IsNullOrWhiteSpace(x.c.Title))
            .Select(x => new UpcomingCountdown(x.c.Id, x.c.Title.Trim(), x.next!.Value, (x.next!.Value - today.Date).Days, x.c.ShowInCapsule, false))
            .OrderBy(u => u.Date).ThenBy(u => u.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>"Trip · 12d", "Trip · tomorrow", "Trip · today"; a long title is shortened.</summary>
    public static string CapsuleText(string title, int daysLeft)
    {
        string t = (title ?? "").Trim();
        if (t.Length > MaxTitleLength) t = t[..(MaxTitleLength - 1)].TrimEnd() + "…";
        string when = daysLeft <= 0 ? "today" : daysLeft == 1 ? "tomorrow" : $"{daysLeft}d";
        return $"{t} · {when}";
    }

    /// <summary>"Today", "Tomorrow", "In 12 days" for the card.</summary>
    public static string DaysLeftText(int daysLeft) =>
        daysLeft <= 0 ? "Today" : daysLeft == 1 ? "Tomorrow" : $"In {daysLeft} days";

    /// <summary>The countdown the capsule shows: the nearest one flagged for it, within <see cref="CapsuleDays"/>.</summary>
    public static UpcomingCountdown? ForCapsule(IEnumerable<UpcomingCountdown> upcoming) =>
        upcoming.Where(u => u.ShowInCapsule && u.DaysLeft <= CapsuleDays).OrderBy(u => u.Date).FirstOrDefault();
}

/// <summary>Habit streaks: consecutive days ticked, ending today (or yesterday while today is still open). Pure.</summary>
public static class HabitStreak
{
    public static int Current(IEnumerable<DateTime> doneDays, DateTime today)
    {
        var done = new HashSet<DateTime>(doneDays.Select(d => d.Date));
        var day = today.Date;
        if (!done.Contains(day)) day = day.AddDays(-1);   // today still open: yesterday's run is still alive
        int streak = 0;
        while (done.Contains(day)) { streak++; day = day.AddDays(-1); }
        return streak;
    }

    public static int Best(IEnumerable<DateTime> doneDays)
    {
        var days = doneDays.Select(d => d.Date).Distinct().OrderBy(d => d).ToList();
        int best = 0, run = 0;
        for (int i = 0; i < days.Count; i++)
        {
            run = i > 0 && days[i] == days[i - 1].AddDays(1) ? run + 1 : 1;
            best = Math.Max(best, run);
        }
        return best;
    }
}
