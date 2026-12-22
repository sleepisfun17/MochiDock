namespace MochiDock.Core;

/// <summary>One label/value line of a schedule hover card.</summary>
public sealed record ScheduleCardLine(string Label, string Value);

/// <summary>Content of the hover card for one calendar event or task. <see cref="Status"/> is empty when there is nothing to say.</summary>
public sealed record ScheduleCard(string Title, string Status, bool StatusIsAlert, IReadOnlyList<ScheduleCardLine> Lines, string Hint, string Note = "");

/// <summary>A task as the schedule cards need it.</summary>
public sealed record ScheduleCardTask(string Title, DateTime? Due, bool AllDay, bool Completed, string Repeat = "", string Note = "", int FocusMinutes = 0, DateTime? DoneAt = null, int Steps = 0, int StepsDone = 0);

/// <summary>One agenda line of the day card: "10:00", "All day" or "Task" and the title.</summary>
public sealed record ScheduleDayItem(string Label, string Title, bool IsTask);

/// <summary>Content of the hover card for a calendar day: its notes (holiday, fasting), up to a few agenda lines and a "+N more" count.</summary>
public sealed record ScheduleDayCard(string Title, IReadOnlyList<string> Notes, IReadOnlyList<ScheduleDayItem> Items, int More)
{
    public bool IsEmpty => Notes.Count == 0 && Items.Count == 0 && More == 0;
}

/// <summary>Builds the text of the Today card's hover cards. Pure logic, so the layout code only draws it.</summary>
public static class ScheduleCards
{
    public const int DayCardMaxItems = 6;

    /// <summary>"45 min", "1 hour", "1h 30m", "2 days". Never shorter than a minute.</summary>
    public static string Span(TimeSpan span)
    {
        int minutes = Math.Max(1, (int)Math.Round(span.TotalMinutes));
        if (minutes < 60) return $"{minutes} min";
        if (minutes < 24 * 60)
        {
            int hours = minutes / 60, rest = minutes % 60;
            if (rest == 0) return hours == 1 ? "1 hour" : $"{hours} hours";
            return $"{hours}h {rest:00}m";
        }
        int days = minutes / (24 * 60);
        return days == 1 ? "1 day" : $"{days} days";
    }

    public static ScheduleCard ForEvent(AgendaEvent e, DateTime now, bool showCalendar, string hint = "")
    {
        string status = "";
        bool alert = false;
        var lines = new List<ScheduleCardLine>();

        if (e.AllDay)
        {
            var last = e.End > e.Start ? e.End.AddDays(-1).Date : e.Start.Date;
            bool multi = last > e.Start.Date;
            lines.Add(new("Date", multi ? $"{DateDisplay.Short(e.Start)} – {DateDisplay.Short(last)}" : DateDisplay.Short(e.Start)));
            lines.Add(new("Time", "All day"));
            if (now.Date >= e.Start.Date && now.Date <= last) status = "Today";
        }
        else
        {
            bool hasEnd = e.End > e.Start;
            string time = hasEnd ? $"{e.Start:HH:mm} – {e.End:HH:mm}" : $"{e.Start:HH:mm}";
            if (hasEnd && e.End.Date > e.Start.Date) time += $" (+{(e.End.Date - e.Start.Date).Days}d)";
            lines.Add(new("Time", time));
            if (hasEnd) lines.Add(new("Length", Span(e.End - e.Start)));

            if (hasEnd && e.Start <= now && e.End > now) status = $"In progress · {Span(e.End - now)} left";
            else if (e.Start > now) status = $"Starts in {Span(e.Start - now)}";
            else if (now >= (hasEnd ? e.End : e.Start)) status = "Finished";
        }

        if (!string.IsNullOrWhiteSpace(e.Place)) lines.Add(new("Place", e.Place.Trim()));
        if (showCalendar && !string.IsNullOrWhiteSpace(e.CalendarName)) lines.Add(new("Calendar", e.CalendarName.Trim()));
        if (!string.IsNullOrEmpty(e.JoinUrl)) lines.Add(new("Meeting", "Has a join link"));

        return new ScheduleCard(e.Title, status, alert, lines, hint);
    }

    public static ScheduleCard ForTask(ScheduleCardTask task, DateTime now, string hint = "")
    {
        var lines = new List<ScheduleCardLine>();
        string status = "";
        bool alert = false;

        if (task.Due is { } due)
        {
            string day = due.Date == now.Date ? "Today" : DateDisplay.Short(due);
            lines.Add(new("Due", task.AllDay ? $"{day} · All day" : $"{day} {due:HH:mm}"));

            if (task.Completed) status = "Done";
            else if (task.AllDay)
            {
                int days = (due.Date - now.Date).Days;
                if (days < 0) { status = days == -1 ? "Overdue 1 day" : $"Overdue {-days} days"; alert = true; }
                else status = days == 0 ? "Due today" : days == 1 ? "Due tomorrow" : $"Due in {days} days";
            }
            else
            {
                string t = AgendaLogic.TaskStatus(due, false, now);
                alert = t.StartsWith("Overdue", StringComparison.Ordinal) || t == "Due now";
                status = t.StartsWith("in ", StringComparison.Ordinal) ? "Due " + t : t;
            }
        }
        else
        {
            lines.Add(new("Due", "No time set"));
            if (task.Completed) status = "Done";
        }
        if (task.Repeat.Length > 0) lines.Add(new("Repeats", char.ToUpperInvariant(task.Repeat[0]) + task.Repeat[1..]));

        if (task.Steps > 0) lines.Add(new("Steps", $"{task.StepsDone} of {task.Steps} done"));
        if (task.FocusMinutes > 0) lines.Add(new("Focus time", Span(TimeSpan.FromMinutes(task.FocusMinutes))));

        return new ScheduleCard(task.Title, status, alert, lines, hint, task.Note);
    }

    /// <summary>
    /// The card for one calendar day: events and tasks in the same order as the Today agenda (all-day first, then by time, open tasks without
    /// a time last). Tasks without a time or overdue ones belong to today only, so they do not repeat on every other day.
    /// </summary>
    public static ScheduleDayCard ForDay(
        DateTime day,
        IEnumerable<AgendaEvent> events,
        IEnumerable<ScheduleCardTask> tasks,
        DateTime now,
        IEnumerable<string>? notes = null,
        int maxItems = DayCardMaxItems)
    {
        var all = new List<(int Group, DateTime Sort, ScheduleDayItem Item)>();
        foreach (var e in AgendaLogic.ForDay(events, day))
        {
            string label = e.AllDay ? "All day" : e.Start.Date < day.Date ? "Cont." : $"{e.Start:HH:mm}";
            all.Add((e.AllDay ? 0 : 1, e.AllDay ? e.Start.Date : e.Start, new ScheduleDayItem(label, e.Title, false)));
        }
        foreach (var t in tasks)
        {
            var group = AgendaLogic.TaskGroup(t.Due, t.Completed, day, now, t.DoneAt);
            if (group == AgendaTaskGroup.None) continue;
            string label = group != AgendaTaskGroup.OnDay || t.Due is null ? "Task" : t.AllDay ? "All day" : $"{t.Due:HH:mm}";
            int order = group == AgendaTaskGroup.Finished ? 3 : group == AgendaTaskGroup.Floating ? 2 : (t.AllDay ? 0 : 1);
            all.Add((order, t.Due ?? DateTime.MaxValue, new ScheduleDayItem(label, t.Title, true)));
        }

        var sorted = all.OrderBy(x => x.Group).ThenBy(x => x.Sort).Select(x => x.Item).ToList();
        int limit = Math.Max(1, maxItems);
        var shown = sorted.Take(limit).ToList();
        string title = day.Date == now.Date ? DateDisplay.Full(day) + " · Today" : DateDisplay.Full(day);
        var noteList = (notes ?? Array.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
        return new ScheduleDayCard(title, noteList, shown, sorted.Count - shown.Count);
    }
}
