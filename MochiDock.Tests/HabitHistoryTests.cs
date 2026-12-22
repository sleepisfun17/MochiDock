using MochiDock.Core;

namespace MochiDock.Tests;

public class HabitHistoryTests
{
    private static readonly DateTime Today = new(2026, 12, 23);

    [Fact]
    public void AMonthStartsUnderItsWeekday()
    {
        // 1 December 2026 is a Tuesday.
        var monday = HabitHistory.Month([Today, Today.AddDays(-8), Today.AddMonths(-1)], Today, Today, mondayFirst: true);
        Assert.Equal((32, 1), (monday.Count, monday.Count(d => d.Day == null)));
        Assert.Equal(2, HabitHistory.Month([], Today, Today, mondayFirst: false).Count(d => d.Day == null));
        Assert.Equal([15, 23], monday.Where(d => d.Done).Select(d => d.Day!.Value.Day));
        Assert.Equal(23, Assert.Single(monday, d => d.IsToday).Day!.Value.Day);
        Assert.Equal(Enumerable.Range(16, 8), monday.Where(d => d.CanChange).Select(d => d.Day!.Value.Day));
    }

    [Fact]
    public void OnlyMonthsThatAreKeptCanBeShown()
    {
        Assert.Equal(new DateTime(2026, 8, 1), HabitHistory.FirstMonth(Today));
        Assert.Equal(new DateTime(2026, 8, 1), HabitHistory.Clamp(new DateTime(2025, 1, 5), Today));
        Assert.Equal(new DateTime(2026, 12, 1), HabitHistory.Clamp(new DateTime(2027, 1, 1), Today));
        Assert.Equal(new DateTime(2026, 10, 1), HabitHistory.Clamp(new DateTime(2026, 10, 9), Today));
    }

    [Fact]
    public void TheSummaryNamesStreakBestAndMonth()
    {
        var days = new[] { 0, 1, 2, 40, 41, 42, 43 }.Select(d => Today.AddDays(-d)).ToList();
        Assert.Equal("3-day streak · best 4 · 3 days this month", HabitHistory.Summary(days, Today, Today));
        Assert.Equal("3-day streak · best 4 · 4 days that month", HabitHistory.Summary(days, new DateTime(2026, 11, 1), Today));
        Assert.Equal("No streak yet · best 0 · 0 days this month", HabitHistory.Summary([], Today, Today));
    }

    [Fact]
    public void AForgottenTickCountsForTheHabitButNotForTheMascot()
    {
        var ledger = new ActivityLedger();
        ledger.SetHabitDone(Today.AddDays(-1), "water", true, cares: false);
        Assert.True(ledger.IsHabitDone(Today.AddDays(-1), "water"));
        Assert.Empty(ledger.CaredDays());
        ledger.AddPet(Today);
        ledger.SetHabitDone(Today, "water", true, cares: false);
        Assert.Single(ledger.CaredDays());
    }
}
