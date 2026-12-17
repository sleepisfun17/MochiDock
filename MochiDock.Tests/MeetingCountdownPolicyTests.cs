using MochiDock.Core;

namespace MochiDock.Tests;

public class MeetingCountdownPolicyTests
{
    static readonly DateTime Now = new(2026, 12, 4, 9, 26, 0);

    static AgendaEvent Meeting(string title, DateTime start, int minutes = 30, string? join = "https://meet.google.com/abc-defg-hij", bool allDay = false) =>
        new(title, title, start, start.AddMinutes(minutes), allDay, "", join);

    [Theory]
    [InlineData(4, "Standup · in 4 min")]
    [InlineData(5, "Standup · in 5 min")]
    [InlineData(0.5, "Standup · in 1 min")]   // rounded up: never "in 0 min"
    public void ShowsTheCountdownInsideTheWindow(double startsInMinutes, string expected)
    {
        var result = MeetingCountdownPolicy.Next([Meeting("Standup", Now.AddMinutes(startsInMinutes))], Now);
        Assert.Equal(expected, result?.Text);
    }

    [Theory]
    [InlineData(5.5)]   // too early
    [InlineData(10)]
    [InlineData(0)]     // it goes the moment the meeting starts
    [InlineData(-1)]
    public void ShowsNothingOutsideTheWindow(double startsInMinutes) =>
        Assert.Null(MeetingCountdownPolicy.Next([Meeting("Standup", Now.AddMinutes(startsInMinutes))], Now));

    [Theory]
    [InlineData(10, "Standup · in 10 min")]
    [InlineData(0, "Standup · now")]
    [InlineData(-4.5, "Standup · now")]
    public void ThePrivacyWindowLooksFurtherAheadAndBehind(double startsInMinutes, string expected)
    {
        var meetings = new[] { Meeting("Standup", Now.AddMinutes(startsInMinutes)) };
        Assert.Equal(expected, MeetingCountdownPolicy.Next(meetings, Now, MeetingCountdownPolicy.PrivacyLeadMinutes, MeetingCountdownPolicy.PrivacyGraceMinutes)?.Text);
        Assert.Null(MeetingCountdownPolicy.Next([Meeting("Standup", Now.AddMinutes(-5))], Now, MeetingCountdownPolicy.PrivacyLeadMinutes, MeetingCountdownPolicy.PrivacyGraceMinutes));
    }

    [Fact]
    public void OnlyMeetingsCount()
    {
        Assert.Null(MeetingCountdownPolicy.Next([Meeting("Lunch", Now.AddMinutes(3), join: null)], Now));
        Assert.Null(MeetingCountdownPolicy.Next([Meeting("Standup", Now.AddMinutes(3), allDay: true)], Now));
        Assert.NotNull(MeetingCountdownPolicy.Next([Meeting("Weekly sync", Now.AddMinutes(3), join: null)], Now));   // a meeting title, no link
    }

    [Fact]
    public void AnEndedMeetingIsNeverShown() =>
        Assert.Null(MeetingCountdownPolicy.Next([Meeting("Standup", Now.AddMinutes(-2), minutes: 1)], Now, MeetingCountdownPolicy.PrivacyLeadMinutes, MeetingCountdownPolicy.PrivacyGraceMinutes));

    [Fact]
    public void TheEarliestUpcomingMeetingWins()
    {
        var soon = Meeting("Design review", Now.AddMinutes(2));
        var later = Meeting("Interview", Now.AddMinutes(4));
        Assert.Equal("Design review", MeetingCountdownPolicy.Next([later, soon], Now)?.Event.Title);
    }

    [Fact]
    public void ForPrivacyTheNextMeetingWinsOverOneThatAlreadyStarted()
    {
        var started = Meeting("Standup", Now.AddMinutes(-2));
        var soon = Meeting("Design review", Now.AddMinutes(6));
        Assert.Equal("Design review", MeetingCountdownPolicy.Next([started, soon], Now, 10, 5)?.Event.Title);
        Assert.Equal("Standup", MeetingCountdownPolicy.Next([started, Meeting("Retro", Now.AddMinutes(-4))], Now, 10, 5)?.Event.Title);
    }

    [Fact]
    public void TitlesAreTidiedAndShortened()
    {
        Assert.Equal("Meeting · in 2 min", MeetingCountdownPolicy.Text(Meeting("  ", Now.AddMinutes(2)), Now));
        Assert.Equal("Team sync · in 2 min", MeetingCountdownPolicy.Text(Meeting(" Team \n  sync ", Now.AddMinutes(2)), Now));
        string text = MeetingCountdownPolicy.Text(Meeting(new string('x', 60), Now.AddMinutes(2)), Now);
        Assert.StartsWith(new string('x', MeetingCountdownPolicy.MaxTitleLength - 1) + "… ·", text);
    }
}
