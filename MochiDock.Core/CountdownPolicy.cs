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
    /// <summary>No longer read (countdowns show only in their tab); kept with the rest of an old saved entry.</summary>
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
/// <param name="CalendarName">For a calendar event: the linked calendar it came from; otherwise null.</param>
/// <param name="CalendarColor">For a calendar event: that calendar's colour key; otherwise null.</param>
public sealed record UpcomingCountdown(string Id, string Title, DateTime Date, int DaysLeft, bool IsAutomatic, string? Country = null,
    string? CalendarName = null, string? CalendarColor = null);

/// <summary>
/// Countdown dates and wording: the next occurrence (a yearly one rolls to next year once passed; 29 February falls on the
/// 28th in other years), days left and the order shown. Pure so the rules can be tested.
/// </summary>
public static class CountdownPolicy
{
    /// <summary>A countdown this many days away or fewer counts as soon: the card gives its days left the accent colour.</summary>
    public const int SoonDays = 7;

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

    /// <summary>
    /// Countdowns to the linked calendars' all-day events that start from today up to <paramref name="days"/> days ahead, nearest
    /// first. Timed events and events already under way are left out; the same title on the same date counts once.
    /// </summary>
    public static IReadOnlyList<UpcomingCountdown> FromCalendar(IEnumerable<AgendaEvent>? events, DateTime today, int days = 60)
    {
        today = today.Date;
        var last = today.AddDays(days);
        return Ordered((events ?? Enumerable.Empty<AgendaEvent>())
            .Where(e => e.AllDay && e.Start.Date >= today && e.Start.Date <= last && !string.IsNullOrWhiteSpace(e.Title))
            .Select(e => new UpcomingCountdown($"cal-{e.Uid}-{e.Start:yyyyMMdd}", e.Title.Trim(), e.Start.Date, (e.Start.Date - today).Days,
                IsAutomatic: true, Country: null, CalendarName: e.CalendarName, CalendarColor: e.CalendarColor))
            .DistinctBy(u => (u.Date, u.Title.ToUpperInvariant())));
    }

    /// <summary>
    /// The automatic entries (holidays, birthday) and the calendar entries as one list, nearest first. A calendar entry with the same
    /// date and title as an automatic one is dropped (a linked holiday calendar), so the row with the flag stays.
    /// </summary>
    public static IReadOnlyList<UpcomingCountdown> Merge(IEnumerable<UpcomingCountdown> automatic, IEnumerable<UpcomingCountdown> calendar)
    {
        var own = automatic.ToList();
        var taken = own.Select(u => (u.Date.Date, ComparableTitle(u))).ToHashSet();
        return Ordered(own.Concat(calendar.Where(u => !taken.Contains((u.Date.Date, ComparableTitle(u))))));
    }

    static string ComparableTitle(UpcomingCountdown u) => u.Title.Trim().ToUpperInvariant();

    static IReadOnlyList<UpcomingCountdown> Ordered(IEnumerable<UpcomingCountdown> list) =>
        list.OrderBy(u => u.Date).ThenBy(u => u.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>"Today", "Tomorrow", "In 12 days" for the card.</summary>
    public static string DaysLeftText(int daysLeft) =>
        daysLeft <= 0 ? "Today" : daysLeft == 1 ? "Tomorrow" : $"In {daysLeft} days";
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
