namespace MochiDock.Core;

/// <summary>When the optional cleanup removes a finished task.</summary>
public static class FinishedTasks
{
    /// <summary>The choices in days; 0 keeps finished tasks.</summary>
    public static readonly IReadOnlyList<int> DayChoices = new[] { 0, 7, 30, 90 };

    public static int NormalizeDays(int days) => DayChoices.Contains(days) ? days : 0;

    /// <summary>
    /// True once <paramref name="days"/> days have passed since the task was finished and since its due day, so one ticked off early
    /// stays until its day. Tasks saved before the finish time was kept count from the day they were created.
    /// </summary>
    public static bool IsOld(DateTime? completedAt, DateTime? due, DateTime createdAt, int days, DateTime today)
    {
        if (days <= 0) return false;
        var last = (completedAt ?? createdAt).Date;
        if (due is { } at && at.Date > last) last = at.Date;
        return last <= today.Date.AddDays(-days);
    }
}
