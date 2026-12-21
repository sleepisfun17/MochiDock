using MochiDock.Core;

public class ScheduleCardsTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0);

    static AgendaEvent Timed(string title, int startHour, int endHour, string place = "", string? join = null, string calendar = "") =>
        new("u-" + title, title, Now.Date.AddHours(startHour), Now.Date.AddHours(endHour), false, place, join, calendar);

    static AgendaEvent AllDay(string title, DateTime day, int days = 1) =>
        new("a-" + title, title, day.Date, day.Date.AddDays(days), true, "", null);

    [Theory]
    [InlineData(0.2, "1 min")]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 hour")]
    [InlineData(120, "2 hours")]
    [InlineData(90, "1h 30m")]
    [InlineData(24 * 60, "1 day")]
    [InlineData(3 * 24 * 60 + 100, "3 days")]
    public void SpanReadsNaturally(double minutes, string expected) =>
        Assert.Equal(expected, ScheduleCards.Span(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void EventInProgressShowsTimeLeftAndLength()
    {
        var card = ScheduleCards.ForEvent(Timed("Sync", 9, 11, "Room 3"), Now, showCalendar: false);
        Assert.Equal("Sync", card.Title);
        Assert.Equal("In progress · 1 hour left", card.Status);
        Assert.Contains(card.Lines, l => l.Label == "Time" && l.Value == "09:00 – 11:00");
        Assert.Contains(card.Lines, l => l.Label == "Length" && l.Value == "2 hours");
        Assert.Contains(card.Lines, l => l.Label == "Place" && l.Value == "Room 3");
    }

    [Fact]
    public void UpcomingAndFinishedEventsSayWhich()
    {
        Assert.Equal("Starts in 4 hours", ScheduleCards.ForEvent(Timed("Later", 14, 15), Now, false).Status);
        Assert.Equal("Finished", ScheduleCards.ForEvent(Timed("Done", 7, 8), Now, false).Status);
    }

    [Fact]
    public void EmptyFieldsAreLeftOutAndCalendarShowsOnlyWhenAsked()
    {
        var plain = ScheduleCards.ForEvent(Timed("Quiet", 14, 15, calendar: "Work"), Now, showCalendar: false);
        Assert.DoesNotContain(plain.Lines, l => l.Label is "Place" or "Calendar" or "Meeting");
        var labelled = ScheduleCards.ForEvent(Timed("Quiet", 14, 15, calendar: "Work"), Now, showCalendar: true);
        Assert.Contains(labelled.Lines, l => l.Label == "Calendar" && l.Value == "Work");
    }

    [Fact]
    public void EventPastMidnightShowsTheExtraDay()
    {
        var e = new AgendaEvent("n", "Night shift", Now.Date.AddHours(22), Now.Date.AddDays(1).AddHours(6), false, "", null);
        Assert.Contains(ScheduleCards.ForEvent(e, Now, false).Lines, l => l.Label == "Time" && l.Value == "22:00 – 06:00 (+1d)");
    }

    [Fact]
    public void AllDayEventShowsItsDateRangeAndTodayStatus()
    {
        var multi = ScheduleCards.ForEvent(AllDay("Trip", Now.Date.AddDays(-1), days: 3), Now, false);
        Assert.Equal("Today", multi.Status);
        Assert.Contains(multi.Lines, l => l.Label == "Time" && l.Value == "All day");
        var date = multi.Lines.Single(l => l.Label == "Date").Value;
        Assert.Contains("–", date);
        Assert.Equal("", ScheduleCards.ForEvent(AllDay("Later", Now.Date.AddDays(5)), Now, false).Status);
    }

    [Fact]
    public void OverdueTaskIsAnAlertAndDoneTaskIsNot()
    {
        var overdue = ScheduleCards.ForTask(new ScheduleCardTask("Pay", Now.AddMinutes(-25), false, false), Now);
        Assert.Equal("Overdue 25m", overdue.Status);
        Assert.True(overdue.StatusIsAlert);
        var soon = ScheduleCards.ForTask(new ScheduleCardTask("Call", Now.AddMinutes(17), false, false), Now);
        Assert.Equal("Due in 17m", soon.Status);
        Assert.False(soon.StatusIsAlert);
        var done = ScheduleCards.ForTask(new ScheduleCardTask("Call", Now.AddMinutes(-90), false, true), Now);
        Assert.Equal("Done", done.Status);
        Assert.False(done.StatusIsAlert);
    }

    [Fact]
    public void TaskWithoutATimeSaysSoAndAllDayTasksCountDays()
    {
        Assert.Contains(ScheduleCards.ForTask(new ScheduleCardTask("Idea", null, false, false), Now).Lines, l => l.Label == "Due" && l.Value == "No time set");
        Assert.Equal("Due tomorrow", ScheduleCards.ForTask(new ScheduleCardTask("A", Now.Date.AddDays(1), true, false), Now).Status);
        Assert.Equal("Due today", ScheduleCards.ForTask(new ScheduleCardTask("A", Now.Date, true, false), Now).Status);
        var late = ScheduleCards.ForTask(new ScheduleCardTask("A", Now.Date.AddDays(-2), true, false), Now);
        Assert.Equal("Overdue 2 days", late.Status);
        Assert.True(late.StatusIsAlert);
    }

    [Fact]
    public void DayCardOrdersAllDayThenTimedThenOpenTasksAndLimitsLines()
    {
        var events = new[] { Timed("B talk", 14, 15), Timed("A talk", 9, 10), AllDay("Holiday party", Now.Date) };
        var tasks = new[]
        {
            new ScheduleCardTask("Floating", null, false, false),
            new ScheduleCardTask("Timed task", Now.Date.AddHours(12), false, false),
        };
        var card = ScheduleCards.ForDay(Now.Date, events, tasks, Now);
        Assert.Equal(new[] { "Holiday party", "A talk", "Timed task", "B talk", "Floating" }, card.Items.Select(i => i.Title));
        Assert.Equal("All day", card.Items[0].Label);
        Assert.Equal("09:00", card.Items[1].Label);
        Assert.Equal("Task", card.Items[4].Label);
        Assert.EndsWith("· Today", card.Title);

        var limited = ScheduleCards.ForDay(Now.Date, events, tasks, Now, maxItems: 3);
        Assert.Equal(3, limited.Items.Count);
        Assert.Equal(2, limited.More);
    }

    [Fact]
    public void FloatingTasksAppearOnTodayOnlyAndEmptyDaysAreEmpty()
    {
        var tasks = new[] { new ScheduleCardTask("Floating", null, false, false) };
        var tomorrow = ScheduleCards.ForDay(Now.Date.AddDays(1), Array.Empty<AgendaEvent>(), tasks, Now);
        Assert.True(tomorrow.IsEmpty);
        Assert.DoesNotContain("Today", tomorrow.Title);
        Assert.False(ScheduleCards.ForDay(Now.Date, Array.Empty<AgendaEvent>(), tasks, Now).IsEmpty);
    }

    [Fact]
    public void NotesAloneMakeTheDayCardWorthShowingAndBlankNotesAreDropped()
    {
        var card = ScheduleCards.ForDay(Now.Date.AddDays(2), Array.Empty<AgendaEvent>(), Array.Empty<ScheduleCardTask>(), Now, new[] { " Holiday ", "", "  " });
        Assert.False(card.IsEmpty);
        Assert.Equal(new[] { "Holiday" }, card.Notes);
    }

    [Fact]
    public void EventStartedYesterdayIsMarkedAsContinuing()
    {
        var e = new AgendaEvent("c", "Conference", Now.Date.AddDays(-1).AddHours(9), Now.Date.AddHours(17), false, "", null);
        Assert.Equal("Cont.", ScheduleCards.ForDay(Now.Date, new[] { e }, Array.Empty<ScheduleCardTask>(), Now).Items.Single().Label);
    }
}
