namespace MochiDock.Core;

/// <summary>One day of a habit's month. <paramref name="Day"/> is null for the empty places before the 1st.</summary>
public sealed record HabitDay(DateTime? Day, bool Done = false, bool IsToday = false, bool CanChange = false);

/// <summary>A habit's month of ticked days. A forgotten tick can be added, or a wrong one taken away, up to a week back.</summary>
public static class HabitHistory
{
    public const int ChangeDays = 7;

    public static bool CanChange(DateTime day, DateTime today) => day.Date <= today.Date && day.Date >= today.Date.AddDays(-ChangeDays);

    /// <summary>The first month that can hold a tick: the ledger forgets older days.</summary>
    public static DateTime FirstMonth(DateTime today) => MonthOf(today.Date.AddDays(1 - ActivityLedger.KeepDays));
    public static DateTime MonthOf(DateTime day) => new(day.Year, day.Month, 1);
    public static DateTime Clamp(DateTime month, DateTime today)
    {
        DateTime first = FirstMonth(today), last = MonthOf(today);
        return month < first ? first : month > last ? last : MonthOf(month);
    }

    /// <summary>The month's days in weeks of seven, with empty places before the 1st.</summary>
    public static IReadOnlyList<HabitDay> Month(IEnumerable<DateTime> doneDays, DateTime month, DateTime today, bool mondayFirst)
    {
        var done = doneDays.Select(d => d.Date).ToHashSet();
        var first = MonthOf(month);
        int before = ((int)first.DayOfWeek + (mondayFirst ? 6 : 0)) % 7;
        return Enumerable.Repeat(new HabitDay(null), before)
            .Concat(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(i => first.AddDays(i))
                .Select(d => new HabitDay(d, done.Contains(d), d == today.Date, CanChange(d, today)))).ToList();
    }

    /// <summary>"5-day streak · best 12 · 18 days this month".</summary>
    public static string Summary(IReadOnlyCollection<DateTime> doneDays, DateTime month, DateTime today)
    {
        int streak = HabitStreak.Current(doneDays, today), best = HabitStreak.Best(doneDays);
        int days = doneDays.Select(d => d.Date).Distinct().Count(d => MonthOf(d) == MonthOf(month));
        return $"{(streak == 0 ? "No streak yet" : $"{streak}-day streak")} · best {best} · {days} {(days == 1 ? "day" : "days")} {(MonthOf(month) == MonthOf(today) ? "this month" : "that month")}";
    }
}
