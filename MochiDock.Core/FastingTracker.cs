using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace MochiDock.Core;

public sealed class FastingData
{
    /// <summary>Saved under its first name so existing logs keep their count.</summary>
    [JsonPropertyName("OpeningUtangBalance")]
    public int OpeningQadhaBalance { get; set; }
    public int RamadanStartOffsetDays { get; set; }
    public int MaxConsecutiveFastingDays { get; set; } = 2;
    /// <summary>The fast day last announced ("yyyy-MM-dd"), so a restart does not repeat the reminder.</summary>
    public string LastReminderDate { get; set; } = "";
    public Dictionary<string, string> RamadanDays { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> QadhaDays { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Days the user planned by hand ("yyyy-MM-dd"). Rebuilding the plan keeps them.</summary>
    public HashSet<string> PinnedDays { get; set; } = new(StringComparer.Ordinal);
}

public sealed record QadhaSuggestion(
    DateTime Date,
    TimeSpan FastDuration,
    int Score,
    string Tags,
    string Status);

public sealed record QadhaSummary(
    int Remaining,
    int DaysToRamadan,
    int PerWeekNeeded);

/// <summary>What the right-click menu can do with a day's qadha fast.</summary>
public enum FastingAction { Plan, Unplan, MarkDone, NotDone, AutoPlan, RamadanFasted, RamadanMissed, RamadanClear }

public static class FastingPolicy
{
    /// <summary>
    /// The menu for a day. Empty on days that cannot take a qadha fast (Ramadan, Eid, Tashriq, the doubtful day). A future day
    /// cannot be marked done, and a past day cannot be planned.
    /// </summary>
    public static IReadOnlyList<FastingAction> ActionsFor(DateTime date, string? status, DateTime today, int ramadanOffsetDays = 0)
    {
        if (IsForbiddenFastingDay(date, ramadanOffsetDays))
            return Array.Empty<FastingAction>();

        if (IsRamadan(date, ramadanOffsetDays))
        {
            var rActions = new List<FastingAction>();
            if (!string.Equals(status, StatusFasted, StringComparison.OrdinalIgnoreCase)) rActions.Add(FastingAction.RamadanFasted);
            if (!string.Equals(status, StatusMissed, StringComparison.OrdinalIgnoreCase)) rActions.Add(FastingAction.RamadanMissed);
            if (!string.IsNullOrEmpty(status)) rActions.Add(FastingAction.RamadanClear);
            return rActions;
        }

        var actions = new List<FastingAction>();
        if (string.Equals(status, StatusDone, StringComparison.OrdinalIgnoreCase)) actions.Add(FastingAction.NotDone);
        else
        {
            bool planned = string.Equals(status, StatusPlanned, StringComparison.OrdinalIgnoreCase);
            if (!planned && date.Date >= today.Date) actions.Add(FastingAction.Plan);
            if (date.Date <= today.Date) actions.Add(FastingAction.MarkDone);
            if (planned) actions.Add(FastingAction.Unplan);
        }
        actions.Add(FastingAction.AutoPlan);
        return actions;
    }

    public const string StatusFasted = "Fasted";
    public const string StatusMissed = "Missed";
    public const string StatusPlanned = "Planned";
    public const string StatusDone = "Done";

    private static string Key(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Plans a day by the user's own choice, so <see cref="RebuildPlan"/> leaves it alone.</summary>
    public static void PlanByHand(FastingData data, DateTime date)
    {
        data.QadhaDays[Key(date)] = StatusPlanned;
        data.PinnedDays.Add(Key(date));
    }

    /// <summary>Sets or clears a day. Clearing it also forgets that the user planned it.</summary>
    public static void SetDay(FastingData data, DateTime date, string? status)
    {
        if (string.IsNullOrEmpty(status))
        {
            data.QadhaDays.Remove(Key(date));
            data.PinnedDays.Remove(Key(date));
        }
        else data.QadhaDays[Key(date)] = status;
    }

    public static bool IsPlannedByHand(FastingData data, DateTime date) =>
        data.PinnedDays.Contains(Key(date)) && data.QadhaDays.TryGetValue(Key(date), out var status) && status == StatusPlanned;

    /// <summary>Whether rebuilding would replace a plan for a later day.</summary>
    public static bool HasReplaceablePlans(FastingData data, DateTime today) =>
        data.QadhaDays.Any(kv => kv.Value == StatusPlanned && !data.PinnedDays.Contains(kv.Key) && string.CompareOrdinal(kv.Key, Key(today)) > 0);

    /// <summary>
    /// Redoes the automatic plans for later days. Days planned by hand, today and earlier stay; those from today up to the next
    /// Ramadan count toward what is owed and toward the in-a-row limit.
    /// </summary>
    public static void RebuildPlan(
        FastingData data,
        DateTime today,
        Func<DateTime, TimeSpan> getFastDuration,
        bool includeJpHolidays,
        bool includeIdHolidays,
        bool countJointLeave = false)
    {
        string todayKey = Key(today);
        foreach (var k in data.QadhaDays
                     .Where(kv => kv.Value == StatusPlanned && !data.PinnedDays.Contains(kv.Key) && string.CompareOrdinal(kv.Key, todayKey) > 0)
                     .Select(kv => kv.Key).ToList())
            data.QadhaDays.Remove(k);

        string ramadanKey = Key(FindNextRamadanStart(today, data.RamadanStartOffsetDays));
        int kept = data.QadhaDays.Count(kv => kv.Value == StatusPlanned &&
            string.CompareOrdinal(kv.Key, todayKey) >= 0 && string.CompareOrdinal(kv.Key, ramadanKey) < 0);

        var plan = BuildEvenPlan(data, today, getFastDuration, includeJpHolidays, includeIdHolidays,
            ComputeQadhaSummary(data, today).Remaining - kept, data.MaxConsecutiveFastingDays, countJointLeave: countJointLeave);
        foreach (var item in plan) data.QadhaDays[Key(item.Date)] = StatusPlanned;
    }

    /// <summary>The menu wording, which says what the choice means for that day.</summary>
    public static string ActionLabel(FastingAction action, DateTime date, string? status, DateTime today)
    {
        bool planned = string.Equals(status, StatusPlanned, StringComparison.OrdinalIgnoreCase);
        return action switch
        {
            FastingAction.Plan => date.Date == today.Date ? "Plan to fast today" : "Plan a fast",
            FastingAction.MarkDone => planned ? "I fasted" : date.Date == today.Date ? "I fasted (wasn't planned)" : "I fasted this day",
            FastingAction.Unplan => "Remove from plan",
            FastingAction.NotDone => "Undo: I didn't fast",
            FastingAction.RamadanFasted => "I fasted",
            FastingAction.RamadanMissed => "I missed this day",
            FastingAction.RamadanClear => "Clear",
            _ => "Rebuild automatic plan",
        };
    }

    /// <summary>The calendar mark for a day: a hollow ring when planned/missed, a filled one when done/fasted, else null.</summary>
    public static (bool Filled, string BrushKey)? CalendarMark(string? status) =>
        string.Equals(status, StatusDone, StringComparison.OrdinalIgnoreCase) || string.Equals(status, StatusFasted, StringComparison.OrdinalIgnoreCase)
            ? (true, "IslandPositiveBrush")
        : string.Equals(status, StatusPlanned, StringComparison.OrdinalIgnoreCase) ? (false, "IslandAccentBrush")
        : string.Equals(status, StatusMissed, StringComparison.OrdinalIgnoreCase) ? (false, "IslandMutedInkBrush")
        : null;

    /// <summary>Sets or clears a Ramadan day status ("Fasted", "Missed", or null).</summary>
    public static void SetRamadanDay(FastingData data, DateTime date, string? status)
    {
        if (string.IsNullOrEmpty(status)) data.RamadanDays.Remove(Key(date));
        else data.RamadanDays[Key(date)] = status;
    }

    /// <summary>
    /// Returns the most recent or active Ramadan's Hijri year, its Gregorian dates, and whether it is folded
    /// (true when more than 30 days have passed since Ramadan ended).
    /// </summary>
    public static (int HijriYear, IReadOnlyList<DateTime> Days, bool IsFolded) GetRamadanWindow(DateTime today, int ramadanOffsetDays = 0)
    {
        var (hy, hm, _) = GetHijriDate(today, ramadanOffsetDays);
        int targetYear = hm >= 9 ? hy : hy - 1;
        var days = new List<DateTime>();
        // Scan backwards/around to find all days of targetYear's Ramadan (month 9).
        var probe = today.Date;
        if (hm > 9) probe = probe.AddDays(-((hm - 9) * 29));
        else if (hm < 9) probe = probe.AddDays(-((hm + 3) * 29));
        var start = probe.AddDays(-45);
        var end = probe.AddDays(45);
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            var h = GetHijriDate(d, ramadanOffsetDays);
            if (h.Year == targetYear && h.Month == 9) days.Add(d);
        }
        bool isFolded = days.Count > 0 && today.Date > days[^1].AddDays(30);
        return (targetYear, days, isFolded);
    }

    /// <summary>The theme brush behind a Ramadan day in the calendar.</summary>
    public const string RamadanTintBrushKey = "IslandAccentSubtleBrush";

    /// <summary>"Eid al-Fitr" or "Eid al-Adha" on those days, else null.</summary>
    public static string? EidName(DateTime date, int ramadanOffsetDays = 0)
    {
        var (_, month, day) = GetHijriDate(date, ramadanOffsetDays);
        return month == 10 && day == 1 ? "Eid al-Fitr" : month == 12 && day == 10 ? "Eid al-Adha" : null;
    }

    /// <summary>
    /// The fast day to announce now, or null. Due from Isha (20:00 when unknown) until midnight, when tomorrow is planned and
    /// has not been announced yet.
    /// </summary>
    public static string? ReminderDue(FastingData data, DateTime now, TimeSpan? isha)
    {
        if (now.TimeOfDay < (isha ?? TimeSpan.FromHours(20))) return null;
        string tomorrow = now.Date.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (data.LastReminderDate == tomorrow) return null;
        return data.QadhaDays.TryGetValue(tomorrow, out var status) && status == StatusPlanned ? tomorrow : null;
    }

    public static string GetDayActionLabel(DateTime date, string? status, DateTime today)
    {
        if (date.Date > today.Date)
            return string.Equals(status, StatusPlanned, StringComparison.OrdinalIgnoreCase) ? "Planned ✓" : "Plan";
        return string.Equals(status, StatusDone, StringComparison.OrdinalIgnoreCase) ? "Done ✓" : "Mark done";
    }

    private static readonly UmAlQuraCalendar Hijri = new();

    public static (int Year, int Month, int Day) GetHijriDate(DateTime date, int ramadanOffsetDays = 0)
    {
        var adjusted = date.Date.AddDays(-Math.Clamp(ramadanOffsetDays, -2, 2));
        return (Hijri.GetYear(adjusted), Hijri.GetMonth(adjusted), Hijri.GetDayOfMonth(adjusted));
    }

    public static bool IsRamadan(DateTime date, int ramadanOffsetDays = 0) =>
        GetHijriDate(date, ramadanOffsetDays).Month == 9;

    public static bool IsForbiddenFastingDay(DateTime date, int ramadanOffsetDays = 0)
    {
        var (_, month, day) = GetHijriDate(date, ramadanOffsetDays);
        if (month == 10 && day == 1) return true;                  // Eid al-Fitr
        if (month == 12 && day is >= 10 and <= 13) return true;      // Eid al-Adha + Tashriq
        if (month == 8 && day == 30) return true;                  // Doubtful day (30 Sha'ban)
        return false;
    }

    public static bool IsAyyamulBidh(DateTime date, int ramadanOffsetDays = 0)
    {
        if (IsForbiddenFastingDay(date, ramadanOffsetDays)) return false;
        var (_, _, day) = GetHijriDate(date, ramadanOffsetDays);
        return day is 13 or 14 or 15;
    }

    public static bool IsDayOff(DateTime date, bool includeJpHolidays, bool includeIdHolidays, bool countJointLeave = false)
    {
        // The user's own days come before the weekend and the holiday lists.
        if (MyDays.On(date) is { } mine) return mine.IsOff;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return true;
        return HolidayEngine.IsHoliday(date, includeJpHolidays, includeIdHolidays, countJointLeave);
    }

    public static DateTime FindNextRamadanStart(DateTime fromDate, int ramadanOffsetDays = 0)
    {
        var d = fromDate.Date;
        for (int i = 0; i < 400; i++)
        {
            var (_, m, day) = GetHijriDate(d, ramadanOffsetDays);
            if (m == 9 && day == 1) return d;
            d = d.AddDays(1);
        }
        return fromDate.Date.AddDays(354);
    }

    public static int ScoreQadhaDay(DateTime date, TimeSpan fastDuration, bool isDayOff, bool isAyyamulBidh, int ramadanOffsetDays = 0)
    {
        if (IsForbiddenFastingDay(date, ramadanOffsetDays) || IsRamadan(date, ramadanOffsetDays))
            return int.MinValue;

        int score = 1000 - Math.Clamp((int)fastDuration.TotalMinutes, 0, 900);
        if (date.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Thursday) score += 40;
        if (isAyyamulBidh) score += 35;
        if (isDayOff) score += 30;
        if (date.DayOfWeek == DayOfWeek.Friday) score -= 15; // small penalty; still included when needed
        return score;
    }

    public static string BuildDayTags(DateTime date, bool isDayOff, bool isAyyamulBidh)
    {
        var tags = new List<string>();
        if (date.DayOfWeek == DayOfWeek.Monday) tags.Add("Monday");
        else if (date.DayOfWeek == DayOfWeek.Thursday) tags.Add("Thursday");
        if (isAyyamulBidh) tags.Add("Ayyamul Bidh");
        if (isDayOff) tags.Add("Day off");
        return tags.Count > 0 ? string.Join(" · ", tags) : "Weekday";
    }

    public static QadhaSummary ComputeQadhaSummary(FastingData data, DateTime today, int bufferDays = 7)
    {
        int missedRamadan = data.RamadanDays.Values.Count(v => string.Equals(v, StatusMissed, StringComparison.OrdinalIgnoreCase));
        int doneQadha = data.QadhaDays.Values.Count(v => string.Equals(v, StatusDone, StringComparison.OrdinalIgnoreCase));
        int remaining = Math.Max(0, data.OpeningQadhaBalance + missedRamadan - doneQadha);

        var nextRamadan = FindNextRamadanStart(today, data.RamadanStartOffsetDays);
        int daysToRamadan = Math.Max(0, (nextRamadan - today.Date).Days);
        int effectiveDays = Math.Max(1, daysToRamadan - bufferDays);
        int perWeek = remaining == 0 ? 0 : (int)Math.Ceiling(remaining * 7.0 / effectiveDays);
        return new QadhaSummary(remaining, daysToRamadan, perWeek);
    }

    public static IReadOnlyList<QadhaSuggestion> SuggestBestDays(
        FastingData data,
        DateTime today,
        Func<DateTime, TimeSpan> getFastDuration,
        bool includeJpHolidays,
        bool includeIdHolidays,
        int maxCount = 6,
        int bufferDays = 7,
        bool countJointLeave = false)
    {
        var nextRamadan = FindNextRamadanStart(today, data.RamadanStartOffsetDays);
        var deadline = nextRamadan.AddDays(-bufferDays);
        if (deadline <= today.Date) deadline = nextRamadan;

        var candidates = new List<QadhaSuggestion>();
        for (var d = today.Date.AddDays(1); d < deadline; d = d.AddDays(1))
        {
            TimeSpan dur = getFastDuration(d);
            bool dayOff = IsDayOff(d, includeJpHolidays, includeIdHolidays, countJointLeave);
            bool ayyam = IsAyyamulBidh(d, data.RamadanStartOffsetDays);
            int score = ScoreQadhaDay(d, dur, dayOff, ayyam, data.RamadanStartOffsetDays);
            if (score == int.MinValue) continue;

            string key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            data.QadhaDays.TryGetValue(key, out var status);
            if (string.Equals(status, StatusDone, StringComparison.OrdinalIgnoreCase)) continue;

            candidates.Add(new QadhaSuggestion(d, dur, score, BuildDayTags(d, dayOff, ayyam), status ?? ""));
        }

        return candidates
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Date)
            .Take(maxCount)
            .OrderBy(c => c.Date)
            .ToList();
    }

    /// <summary>
    /// Spreads <paramref name="neededCount"/> planned fasts evenly across <c>[today+1 .. deadline)</c>
    /// while enforcing <paramref name="maxConsecutive"/> (default 2) consecutive fasting days.
    /// </summary>
    public static IReadOnlyList<QadhaSuggestion> BuildEvenPlan(
        FastingData data,
        DateTime today,
        Func<DateTime, TimeSpan> getFastDuration,
        bool includeJpHolidays,
        bool includeIdHolidays,
        int neededCount,
        int maxConsecutive = 2,
        int bufferDays = 7,
        bool countJointLeave = false)
    {
        if (neededCount <= 0) return Array.Empty<QadhaSuggestion>();
        maxConsecutive = Math.Clamp(maxConsecutive, 1, 3);

        var nextRamadan = FindNextRamadanStart(today, data.RamadanStartOffsetDays);
        var deadline = nextRamadan.AddDays(-bufferDays);
        if (deadline <= today.Date) deadline = nextRamadan;

        var eligible = new List<QadhaSuggestion>();
        for (var d = today.Date.AddDays(1); d < deadline; d = d.AddDays(1))
        {
            TimeSpan dur = getFastDuration(d);
            bool dayOff = IsDayOff(d, includeJpHolidays, includeIdHolidays, countJointLeave);
            bool ayyam = IsAyyamulBidh(d, data.RamadanStartOffsetDays);
            int score = ScoreQadhaDay(d, dur, dayOff, ayyam, data.RamadanStartOffsetDays);
            if (score == int.MinValue) continue;

            string key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            // Days that already hold a fast, done or planned, are not offered again.
            if (data.QadhaDays.TryGetValue(key, out var st) &&
                (string.Equals(st, StatusDone, StringComparison.OrdinalIgnoreCase) || string.Equals(st, StatusPlanned, StringComparison.OrdinalIgnoreCase)))
                continue;

            eligible.Add(new QadhaSuggestion(d, dur, score, BuildDayTags(d, dayOff, ayyam), StatusPlanned));
        }

        if (eligible.Count == 0) return Array.Empty<QadhaSuggestion>();

        int target = Math.Min(neededCount, eligible.Count);
        var chosen = new List<QadhaSuggestion>(target);
        var chosenDates = new HashSet<DateTime>();

        // Seed with done and kept planned days so the in-a-row limit counts them.
        foreach (var kv in data.QadhaDays)
        {
            if ((string.Equals(kv.Value, StatusDone, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(kv.Value, StatusPlanned, StringComparison.OrdinalIgnoreCase)) &&
                DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                chosenDates.Add(dt.Date);
            }
        }

        bool ViolatesConsecutive(DateTime d)
        {
            int run = 1;
            for (var p = d.AddDays(-1); chosenDates.Contains(p); p = p.AddDays(-1)) run++;
            for (var n = d.AddDays(1); chosenDates.Contains(n); n = n.AddDays(1)) run++;
            return run > maxConsecutive;
        }

        double slotSize = (double)eligible.Count / target;
        for (int i = 0; i < target; i++)
        {
            int start = (int)Math.Floor(i * slotSize);
            int end = (int)Math.Floor((i + 1) * slotSize);
            if (end <= start) end = Math.Min(eligible.Count, start + 1);

            var pick = eligible
                .Skip(start)
                .Take(end - start)
                .Where(c => !chosenDates.Contains(c.Date) && !ViolatesConsecutive(c.Date))
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c.Date)
                .FirstOrDefault();

            if (pick != null)
            {
                chosen.Add(pick);
                chosenDates.Add(pick.Date);
            }
        }

        // Fill any remaining slots if a slot had no valid non-consecutive pick
        if (chosen.Count < target)
        {
            foreach (var c in eligible.OrderByDescending(x => x.Score).ThenBy(x => x.Date))
            {
                if (chosen.Count >= target) break;
                if (chosenDates.Contains(c.Date) || ViolatesConsecutive(c.Date)) continue;
                chosen.Add(c);
                chosenDates.Add(c.Date);
            }
        }

        return chosen.OrderBy(c => c.Date).ToList();
    }
}
