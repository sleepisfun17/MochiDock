using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>What a stretch of days added up to.</summary>
public sealed record WeekTotals(
    int FocusMinutes,
    int FocusSessions,
    int TasksDone,
    int Meetings,
    double GameSeconds,
    IReadOnlyDictionary<string, int> Messages,
    int Pets,
    IReadOnlyDictionary<string, int> MoodMinutes)
{
    public int MessagesTotal => Messages.Values.Sum();
    public bool IsEmpty => FocusMinutes == 0 && TasksDone == 0 && Meetings == 0 && GameSeconds < 60 && MessagesTotal == 0 && Pets == 0;
}

/// <summary>One day of the week as the card's bar row shows it.</summary>
public sealed record WeekDay(DateTime Day, int FocusMinutes, int TasksDone, int MessagesTotal, double GameSeconds, bool IsFuture);

/// <summary>A week in review: this week so far against the whole week before, the face worn most and the best day.</summary>
public sealed record WeekReviewResult(
    DateTime Start,
    WeekTotals This,
    WeekTotals Previous,
    MascotMood? TopMood,
    DateTime? BestDay,
    IReadOnlyList<WeekDay> Days);

/// <summary>
/// Builds the Week in review card from what MochiDock already records: the activity ledger (focus, tasks, messages, pets, faces),
/// the game playtime ledger and the calendar (meetings that have started). Pure so it can be tested.
/// </summary>
public static class WeekReview
{
    /// <summary>The neutral faces that would win "most worn" every week, so they are left out of it.</summary>
    private static readonly HashSet<string> NeutralMoods = new(StringComparer.Ordinal)
    {
        nameof(MascotMood.Idle), nameof(MascotMood.Waiting), nameof(MascotMood.Sleeping),
    };

    public static WeekReviewResult Build(ActivityLedger ledger, GamePlaytimeLedger playtime, IEnumerable<AgendaEvent> events,
        DateTime weekStart, DateTime now)
    {
        weekStart = weekStart.Date;
        var weekEnd = weekStart.AddDays(6);
        var shownEnd = weekEnd < now.Date ? weekEnd : now.Date;
        var eventList = events.ToList();

        var thisWeek = Totals(ledger, playtime, eventList, weekStart, shownEnd, now);
        var previous = Totals(ledger, playtime, eventList, weekStart.AddDays(-7), weekStart.AddDays(-1), now);

        var days = new List<WeekDay>();
        for (var day = weekStart; day <= weekEnd; day = day.AddDays(1))
        {
            var a = ledger.Find(day);
            days.Add(new WeekDay(day, a?.FocusMinutes ?? 0, a?.TasksDone ?? 0, a?.MessagesTotal ?? 0,
                playtime.TotalBetween(day, day), day > now.Date));
        }

        var topMood = thisWeek.MoodMinutes
            .Where(m => m.Value > 0 && !NeutralMoods.Contains(m.Key) && Enum.TryParse<MascotMood>(m.Key, out _))
            .OrderByDescending(m => m.Value).ThenBy(m => m.Key, StringComparer.Ordinal)
            .Select(m => (MascotMood?)Enum.Parse<MascotMood>(m.Key)).FirstOrDefault();

        var best = days.Where(d => !d.IsFuture && (d.FocusMinutes > 0 || d.TasksDone > 0))
            .OrderByDescending(d => d.FocusMinutes).ThenByDescending(d => d.TasksDone).ThenBy(d => d.Day)
            .Select(d => (DateTime?)d.Day).FirstOrDefault();

        return new WeekReviewResult(weekStart, thisWeek, previous, topMood, best, days);
    }

    static WeekTotals Totals(ActivityLedger ledger, GamePlaytimeLedger playtime, List<AgendaEvent> events, DateTime from, DateTime to, DateTime now)
    {
        int focus = 0, sessions = 0, tasks = 0, pets = 0;
        var messages = ActivitySource.All.ToDictionary(s => s, _ => 0, StringComparer.OrdinalIgnoreCase);
        var moods = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, a) in ledger.Between(from, to))
        {
            focus += a.FocusMinutes;
            sessions += a.FocusSessions;
            tasks += a.TasksDone;
            pets += a.Pets;
            foreach (var (source, n) in a.Messages ?? new()) messages[source] = messages.GetValueOrDefault(source) + n;
            foreach (var (mood, n) in a.MoodMinutes ?? new()) moods[mood] = moods.GetValueOrDefault(mood) + n;
        }
        int meetings = to < from ? 0 : events.Count(e => e.Start.Date >= from && e.Start.Date <= to && e.Start <= now && AgendaLogic.IsMeeting(e));
        double games = to < from ? 0 : playtime.TotalBetween(from, to);
        return new WeekTotals(focus, sessions, tasks, meetings, games, messages, pets, moods);
    }

    /// <summary>
    /// The day's label under its bar: the culture's abbreviated day name, at most two characters ("Mo", "Se", "月", "周一"). The
    /// length is checked first: cutting to two characters unchecked crashed the card where the names are one character long
    /// (Japanese). The "shortest" names are not used: in many cultures they are single letters, so two days would share one.
    /// </summary>
    public static string DayLabel(DateTime day, System.Globalization.CultureInfo? culture = null)
    {
        string name = (culture ?? System.Globalization.CultureInfo.CurrentCulture).DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek).Trim().TrimEnd('.');
        return name.Length > 2 ? name[..2] : name;
    }

    /// <summary>"+5h 35m", "−20m" or "same" for a time tile's comparison with the week before (minutes in, hours written out).</summary>
    public static string DeltaMinutesText(double thisWeekMinutes, double previousMinutes)
    {
        int d = (int)Math.Round(thisWeekMinutes - previousMinutes);
        if (d == 0) return "same as last week";
        int a = Math.Abs(d);
        string amount = a >= 60 ? $"{a / 60}h {a % 60:00}m" : $"{a}m";
        return (d > 0 ? "+" : "−") + amount + " vs last week";
    }

    /// <summary>"+12", "−3" or "same" for a tile's comparison with the week before.</summary>
    public static string DeltaText(double thisWeek, double previous, string unit = "")
    {
        double d = Math.Round(thisWeek - previous);
        if (d == 0) return "same as last week";
        return (d > 0 ? "+" : "−") + Math.Abs(d).ToString("0") + unit + " vs last week";
    }
}
