using MochiDock.Core;

public class FinishedTasksTests
{
    static readonly DateTime Today = new(2026, 12, 22);

    [Theory]
    [InlineData(-7, null, 7, true)]
    [InlineData(-6, null, 7, false)]
    [InlineData(-40, null, 0, false)]     // off
    [InlineData(-40, 5, 30, false)]       // ticked off early, its day is still ahead
    [InlineData(-40, -29, 30, false)]
    [InlineData(-40, -30, 30, true)]
    [InlineData(null, null, 90, true)]    // finished before the time was saved: created 100 days ago
    [InlineData(null, -10, 90, false)]
    public void OnlyTasksPastTheChosenTimeAreOld(int? finished, int? due, int days, bool old)
    {
        DateTime? Day(int? offset) => offset is { } d ? Today.AddDays(d).AddHours(23) : null;
        Assert.Equal(old, FinishedTasks.IsOld(Day(finished), Day(due), Today.AddDays(-100), days, Today.AddHours(1)));
    }

    [Theory]
    [InlineData(30, 30)]
    [InlineData(1, 0)]
    [InlineData(-7, 0)]
    public void AnUnknownPeriodKeepsEverything(int saved, int used) => Assert.Equal(used, FinishedTasks.NormalizeDays(saved));
}
