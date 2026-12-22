namespace MochiDock.Core;

public enum RamadanMoment { Imsak, Iftar }

/// <summary>The next moment of a Ramadan day: imsak (the fast begins) or iftar (Maghrib, the fast ends).</summary>
public readonly record struct RamadanCountdown(RamadanMoment Kind, DateTimeOffset At, TimeSpan Remaining)
{
    public string Name => Kind == RamadanMoment.Iftar ? "Iftar" : "Imsak";
    string Left => TaskbarReadouts.FormatPrayerRemaining(Remaining);

    /// <summary>"Iftar in 2h 14m · 17:32", with the time in the prayer place's zone.</summary>
    public string Line(TimeZoneInfo zone) => $"{Name} {Left} · {TimeZoneInfo.ConvertTime(At, zone):HH:mm}";

    /// <summary>"Iftar 28m" for the badge beside the clock in the last half hour, otherwise null: the next prayer keeps the badge.</summary>
    public string? Badge => Remaining <= RamadanClock.BadgeWindow ? $"{Name} {TaskbarReadouts.FormatPrayerCountdown(Remaining)}" : null;

}

public static class RamadanClock
{
    public static readonly TimeSpan BadgeWindow = TimeSpan.FromMinutes(30);
    /// <summary>The choices for the reminder before imsak; 0 is off.</summary>
    public static readonly IReadOnlyList<int> ReminderChoices = new[] { 0, 15, 30, 45, 60, 90 };

    public static int NormalizeReminder(int minutes) => ReminderChoices.Contains(minutes) ? minutes : 0;

    /// <summary>
    /// What to count down to, or null when neither today nor tomorrow is fasted. The evening before the first day already counts
    /// down to its imsak; the evening of the last one shows nothing.
    /// </summary>
    public static RamadanCountdown? Next(DateTimeOffset now, bool fastingToday, bool fastingTomorrow,
        DateTimeOffset imsak, DateTimeOffset maghrib, DateTimeOffset? tomorrowImsak)
    {
        if (fastingToday && now < imsak) return new(RamadanMoment.Imsak, imsak, imsak - now);
        if (now < maghrib) return fastingToday ? new(RamadanMoment.Iftar, maghrib, maghrib - now) : null;
        return fastingTomorrow && tomorrowImsak is { } next && next > now ? new(RamadanMoment.Imsak, next, next - now) : null;
    }

    /// <summary>
    /// True once per imsak, when it is at most the chosen minutes away. <paramref name="last"/> is the imsak already announced; it is
    /// compared by day, because refreshed prayer times can move by a minute.
    /// </summary>
    public static bool ReminderDue(RamadanCountdown? countdown, int leadMinutes, DateTimeOffset? last) =>
        countdown is { Kind: RamadanMoment.Imsak } c && leadMinutes > 0 && c.Remaining > TimeSpan.Zero
        && c.Remaining <= TimeSpan.FromMinutes(leadMinutes)
        && (last is not { } said || (c.At - said).Duration() > TimeSpan.FromHours(12));
}
