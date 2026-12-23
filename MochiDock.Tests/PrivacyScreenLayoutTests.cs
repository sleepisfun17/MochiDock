using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class PrivacyScreenLayoutTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 13, 0, 0);

    [Theory]
    [InlineData(1920, 1080, 1.5, true)]
    [InlineData(2560, 1440, 2, true)]
    [InlineData(3840, 2160, 3, true)]
    [InlineData(3440, 1440, 2, true)]
    [InlineData(1920, 1200, 1.667, true)]
    [InlineData(1280, 720, 1, true)]
    [InlineData(1280, 1024, 1.422, false)]
    [InlineData(1080, 1920, 2.077, false)]
    [InlineData(1024, 1280, 1.778, false)]
    public void GrowsWithTheDisplayAndUsesTheSidesOfWideOnes(double width, double height, double scale, bool wide)
    {
        var layout = PrivacyScreenLayout.For(width, height);
        Assert.Equal(scale, layout.Scale, 3);
        Assert.Equal(wide, layout.IsWide);
        Assert.True(layout.StageWidth * layout.Scale <= width);
        Assert.True(layout.StageHeight * layout.Scale <= height);
        Assert.Equal(wide ? 6 : 4, layout.MaxCards);
    }

    [Fact]
    public void AnUnknownSizeIsHarmless() => Assert.Equal(1, PrivacyScreenLayout.For(0, double.NaN).Scale);

    private static AgendaEvent Meeting(string title, DateTime start, int minutes = 30, bool allDay = false) =>
        new(title, title, start, start.AddMinutes(minutes), allDay, "", "https://meet.google.com/abc-defg-hij");

    [Fact]
    public void OnlyTheMeetingAboutToStartIsNamed()
    {
        AgendaEvent[] events =
        [
            Meeting("Salary review", Now.AddHours(3)),
            Meeting("Standup", Now.AddMinutes(8)),
            Meeting("Standup copy", Now.AddHours(3)),
            Meeting("Running", Now.AddMinutes(-20), 60),
            Meeting("Over", Now.AddHours(-3)),
            Meeting("Tomorrow", Now.AddDays(1)),
            Meeting("Holiday", Now.Date, 1440, allDay: true),
        ];
        var (rows, more) = PrivacyDay.Meetings(events, Now, showTitle: true);
        Assert.Equal([("12:40", "Busy now", false), ("13:08", "Standup · in 8 min", true), ("16:00", "Busy", false)],
            rows.Select(r => (r.TimeText, r.Text, r.IsNext)));
        Assert.Equal(0, more);

        Assert.All(PrivacyDay.Meetings(events, Now, showTitle: false).Rows, r => Assert.StartsWith("Busy", r.Text));
    }

    [Fact]
    public void ALongDayIsCounted()
    {
        var (rows, more) = PrivacyDay.Meetings(Enumerable.Range(1, 8).Select(h => Meeting("M" + h, Now.AddHours(h))), Now, true);
        Assert.Equal((PrivacyDay.MaxMeetings, 3), (rows.Count, more));
    }

    [Fact]
    public void AfterIshaTomorrowsFajrIsNext()
    {
        (string, TimeSpan, bool, bool)[] day = [("Fajr", new(4, 10, 0), true, false), ("Isha", new(19, 20, 0), false, true)];
        var rows = PrivacyDay.Prayers(day, ("Isha", new(19, 20, 0)), "2h 5m");
        Assert.Equal(2, rows.Count);
        Assert.Equal(("04:10", "", true), (rows[0].TimeText, rows[0].Remaining, rows[0].IsPassed));
        Assert.Equal(("19:20", "2h 5m", true), (rows[1].TimeText, rows[1].Remaining, rows[1].IsNext));

        day[1] = ("Isha", new(19, 20, 0), true, false);
        rows = PrivacyDay.Prayers(day, ("Fajr", new(4, 11, 0)), "7h");
        Assert.Equal(("Fajr", "04:11", "7h", true), (rows[2].Name, rows[2].TimeText, rows[2].Remaining, rows[2].IsNext));
    }

    [Fact]
    public void WrongPinsAreSlowedDown()
    {
        var attempts = new PinAttempts();
        var now = TimeSpan.FromHours(5);
        for (int i = 0; i < 4; i++) attempts.Wrong(now);
        Assert.Equal(TimeSpan.Zero, attempts.Wait(now));
        Assert.Equal("", attempts.WaitText(now));

        attempts.Wrong(now);
        Assert.Equal("Too many tries. Try again in 0:30", attempts.WaitText(now));
        now += TimeSpan.FromSeconds(30);
        Assert.Equal(TimeSpan.Zero, attempts.Wait(now));

        attempts.Wrong(now);
        Assert.Equal("Too many tries. Try again in 1:00", attempts.WaitText(now));
        for (int i = 0; i < 40; i++) attempts.Wrong(now);
        Assert.Equal(PinAttempts.LongestWait, attempts.Wait(now));
    }

    [Fact]
    public void CardsThatDoNotFitAreCounted()
    {
        var items = Enumerable.Range(0, 9).Select(i => new PrivacyNotificationInput("Email", "Email", "T" + i, "", Now.AddMinutes(-i), "#4DA3FF"));
        var six = PrivacyScreenPolicy.BuildNotifications(items, PrivacyScreenNotificationDetail.SenderAndTitle, 6);
        Assert.Equal((6, 3), (six.Cards.Count, six.OverflowCount));
        var four = six.AtMost(4);
        Assert.Equal((4, 5, "+5 more"), (four.Cards.Count, four.OverflowCount, four.OverflowText));
        Assert.Same(six, six.AtMost(6));
    }
}
