namespace MochiDock.Core;

/// <summary>The meeting the capsule counts down to and the text it shows ("Standup · in 4 min", "Standup · now").</summary>
public readonly record struct MeetingCountdown(AgendaEvent Event, string Text);

/// <summary>
/// The capsule's meeting countdown: from <see cref="LeadMinutes"/> before a meeting starts until it starts (<see cref="GraceMinutes"/> after). The privacy screen asks for a wider window (<see cref="PrivacyLeadMinutes"/> before, <see cref="PrivacyGraceMinutes"/> after).
/// Only timed events that <see cref="AgendaLogic.IsMeeting"/> recognises (a call link, or a meeting-like title or place) count.
/// </summary>
public static class MeetingCountdownPolicy
{
    public const int LeadMinutes = 5;
    public const int GraceMinutes = 0;
    public const int PrivacyLeadMinutes = 10;
    public const int PrivacyGraceMinutes = 5;
    public const int MaxTitleLength = 32;

    /// <summary>
    /// The meeting to show at <paramref name="now"/>, or null. An upcoming meeting wins over one that already started (the next
    /// thing to join); among upcoming ones the earliest, among started ones the latest start.
    /// </summary>
    public static MeetingCountdown? Next(IEnumerable<AgendaEvent> events, DateTime now, int leadMinutes = LeadMinutes, int graceMinutes = GraceMinutes)
    {
        AgendaEvent? upcoming = null, started = null;
        foreach (var ev in events)
        {
            if (ev.AllDay || ev.End <= now || !AgendaLogic.IsMeeting(ev)) continue;
            if (ev.Start > now)
            {
                if (ev.Start <= now.AddMinutes(leadMinutes) && (upcoming == null || ev.Start < upcoming.Start)) upcoming = ev;
            }
            else if (now < ev.Start.AddMinutes(graceMinutes) && (started == null || ev.Start > started.Start))
            {
                started = ev;
            }
        }
        var pick = upcoming ?? started;
        return pick == null ? null : new MeetingCountdown(pick, Text(pick, now));
    }

    /// <summary>"Title · in N min" (minutes rounded up, so it never says "in 0 min") or "Title · now".</summary>
    public static string Text(AgendaEvent ev, DateTime now)
    {
        string title = string.Join(' ', (ev.Title ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (title.Length == 0) title = "Meeting";
        if (title.Length > MaxTitleLength) title = title[..(MaxTitleLength - 1)].TrimEnd() + "…";
        if (ev.Start <= now) return $"{title} · now";
        int minutes = (int)Math.Ceiling((ev.Start - now).TotalMinutes);
        return $"{title} · in {minutes} min";
    }
}
