namespace MochiDock.Core;

/// <summary>
/// How the privacy screen fills a display. Everything is drawn on a virtual stage and enlarged by <see cref="Scale"/>, so it takes the
/// same share of a small and a large display. <see cref="IsWide"/> puts music and the day beside the clock; other shapes keep one column.
/// </summary>
public readonly record struct PrivacyScreenLayout(double Scale, bool IsWide, double StageWidth, double StageHeight)
{
    public const double SideMargin = 44;
    public const double TopMargin = 40;
    public const double MaxStageWidth = 1360;

    /// <summary>How much of the full size each choice in Settings uses. It applies to everything on the stage.</summary>
    public static double Factor(PrivacyScreenSize size) => size switch
    {
        PrivacyScreenSize.Small => 0.62,
        PrivacyScreenSize.Large => 1,
        _ => 0.8,
    };

    /// <summary>The layout for a display of this size in device-independent pixels.</summary>
    public static PrivacyScreenLayout For(double width, double height, PrivacyScreenSize size = PrivacyScreenSize.Large)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 1 || height < 1) return new(1, false, 1, 1);
        bool wide = width >= height * 1.5;
        double scale = Math.Clamp(width >= height ? height / 720 : Math.Min(width / 520, height / 720), 0.5, 6) * Factor(size);
        return new(scale, wide,
            Math.Max(1, Math.Min(width / scale, MaxStageWidth) - 2 * SideMargin),
            Math.Max(1, height / scale - 2 * TopMargin));
    }

    public int MaxCards => IsWide ? 6 : 4;
}

public sealed record PrivacyMeetingRow(string TimeText, string Text, bool IsNext);

public sealed record PrivacyPrayerRow(string Name, string TimeText, string Remaining, bool IsPassed, bool IsNext);

/// <summary>What the "today" area of the privacy screen says about meetings and prayers.</summary>
public static class PrivacyDay
{
    public const int MaxMeetings = 5;

    /// <summary>
    /// The rest of today's meetings. Only the one the countdown already names (<paramref name="showTitle"/>, from ten minutes before it
    /// starts) says what it is; the others are "Busy", so the screen never lists what someone's day is about.
    /// </summary>
    public static (IReadOnlyList<PrivacyMeetingRow> Rows, int More) Meetings(IEnumerable<AgendaEvent> events, DateTime now, bool showTitle)
    {
        var today = events.Where(e => !e.AllDay && e.End > now && e.Start < now.Date.AddDays(1) && AgendaLogic.IsMeeting(e)).ToList();
        var named = showTitle
            ? MeetingCountdownPolicy.Next(today, now, MeetingCountdownPolicy.PrivacyLeadMinutes, MeetingCountdownPolicy.PrivacyGraceMinutes)
            : null;
        var rows = today
            // The same meeting in two calendars is one line; a named one wins over a "Busy" at the same time.
            .GroupBy(e => (e.Start, e.End))
            .OrderBy(g => g.Key.Start).ThenBy(g => g.Key.End)
            .Select(g => named is { } n && g.Contains(n.Event)
                ? new PrivacyMeetingRow(Clock(g.Key.Start), n.Text, true)
                : new PrivacyMeetingRow(Clock(g.Key.Start), g.Key.Start <= now ? "Busy now" : "Busy", false))
            .ToList();
        return (rows.Take(MaxMeetings).ToList(), Math.Max(0, rows.Count - MaxMeetings));
    }

    /// <summary>Today's prayers with the time left beside the next one. After the last one, tomorrow's first is added as the next.</summary>
    public static IReadOnlyList<PrivacyPrayerRow> Prayers(IEnumerable<(string Name, TimeSpan Time, bool IsPassed, bool IsNext)> today,
        (string Name, TimeSpan Time)? next, string remaining)
    {
        var rows = today.Select(p => new PrivacyPrayerRow(p.Name, Clock(p.Time), p.IsNext ? remaining : "", p.IsPassed, p.IsNext)).ToList();
        if (next is { } n && !rows.Any(r => r.IsNext))
            rows.Add(new PrivacyPrayerRow(n.Name, Clock(n.Time), remaining, false, true));
        return rows;
    }

    private static string Clock(DateTime time) => time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    private static string Clock(TimeSpan time) => Clock(DateTime.MinValue.Add(time));
}

/// <summary>
/// Slows down guessing the privacy screen's PIN: five free tries, then a wait that doubles with every further wrong one. Times come from
/// a clock that only runs forward (the time since the PC started), so changing the date does not end a wait.
/// </summary>
public sealed class PinAttempts
{
    public const int FreeTries = 5;
    public static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    private int _wrong;
    private TimeSpan _until;

    public void Wrong(TimeSpan now)
    {
        if (++_wrong < FreeTries) return;
        double seconds = FirstWait.TotalSeconds * Math.Pow(2, Math.Min(_wrong - FreeTries, 10));
        _until = now + TimeSpan.FromSeconds(Math.Min(seconds, LongestWait.TotalSeconds));
    }

    /// <summary>How long until the next try is allowed; zero when it is allowed now.</summary>
    public TimeSpan Wait(TimeSpan now) => _until > now ? _until - now : TimeSpan.Zero;

    /// <summary>"Too many tries. Try again in 0:28", or empty.</summary>
    public string WaitText(TimeSpan now)
    {
        int seconds = (int)Math.Ceiling(Wait(now).TotalSeconds);
        return seconds <= 0 ? "" : $"Too many tries. Try again in {seconds / 60}:{seconds % 60:00}";
    }
}
