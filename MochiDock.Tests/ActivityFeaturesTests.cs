using System.Text.Json;
using MochiDock.Core;

public class ActivityLedgerTests
{
    static readonly DateTime Day1 = new(2026, 12, 7, 10, 0, 0);

    [Fact]
    public void RecordsEachKindOfActivityOnItsDay()
    {
        var l = new ActivityLedger();
        l.AddFocus(Day1, 25);
        l.AddFocus(Day1, 0);   // ignored
        l.AddTaskDone(Day1);
        l.AddMessage(Day1, ActivitySource.WhatsApp);
        l.AddMessage(Day1, ActivitySource.WhatsApp);
        l.AddMoodMinute(Day1, MascotMood.Happy);
        var d = l.Find(Day1)!;
        Assert.Equal(25, d.FocusMinutes);
        Assert.Equal(1, d.FocusSessions);
        Assert.Equal(1, d.TasksDone);
        Assert.Equal(2, d.MessageCount("whatsapp"));
        Assert.Equal(MascotMood.Happy, d.TopMood);
        Assert.False(d.Cared);
    }

    [Fact]
    public void PetsAndHabitsMakeACareDayAndUntickingKeepsIt()
    {
        var l = new ActivityLedger();
        l.AddPet(Day1);
        Assert.True(l.Find(Day1)!.Cared);
        var next = Day1.AddDays(1);
        l.SetHabitDone(next, "water", true);
        Assert.True(l.IsHabitDone(next, "water"));
        l.SetHabitDone(next, "water", false);
        Assert.False(l.IsHabitDone(next, "water"));
        Assert.True(l.Find(next)!.Cared);
        Assert.Equal(new[] { Day1.Date, next.Date }, l.CaredDays().OrderBy(d => d));
    }

    [Fact]
    public void PruneKeepsTheLast120DaysAndBetweenFillsGaps()
    {
        var l = new ActivityLedger();
        l.AddPet(Day1.AddDays(-200));
        l.AddPet(Day1);
        l.Days["not a date"] = new DayActivity();
        l.Prune(Day1);
        Assert.Single(l.Days);
        var span = l.Between(Day1.AddDays(-2), Day1).ToList();
        Assert.Equal(3, span.Count);
        Assert.Equal(0, span[0].Activity.Pets);
        Assert.Equal(1, span[2].Activity.Pets);
    }

    [Fact]
    public void UnlocksAreKeptOnceAndSurviveAJsonRoundTrip()
    {
        var l = new ActivityLedger();
        Assert.True(l.Unlock(AccessoryCatalog.Bow));
        Assert.False(l.Unlock(AccessoryCatalog.Bow));
        l.AddFocus(Day1, 50);
        var back = JsonSerializer.Deserialize<ActivityLedger>(JsonSerializer.Serialize(l))!;
        Assert.Equal(new[] { "bow" }, back.UnlockedAccessories);
        Assert.Equal(50, back.Find(Day1)!.FocusMinutes);
    }

    [Fact]
    public void AnOldFileWithMissingListsStillWorks()
    {
        var back = JsonSerializer.Deserialize<ActivityLedger>("""{"Days":{"2026-12-07":{"FocusMinutes":5}}}""")!;
        back.AddMessage(Day1, ActivitySource.Email);
        back.SetHabitDone(Day1, "x", true);
        Assert.Equal(1, back.Find(Day1)!.MessageCount(ActivitySource.Email));
        Assert.Null(back.WeekNoticeShownOn);
    }

    [Fact]
    public void RemoveTaskDoneSubtractsFromItsOwnDay()
    {
        var l = new ActivityLedger();
        var yesterday = Day1.AddDays(-1);
        l.AddTaskDone(yesterday);
        l.AddTaskDone(yesterday);
        l.AddTaskDone(Day1);

        l.RemoveTaskDone(yesterday);

        Assert.Equal(1, l.Find(yesterday)!.TasksDone);
        Assert.Equal(1, l.Find(Day1)!.TasksDone);
    }

    [Fact]
    public void WeekNoticeShownOnSurvivesJsonRoundTrip()
    {
        var l = new ActivityLedger { WeekNoticeShownFor = "2026-12-07", WeekNoticeShownOn = "2026-12-08" };
        var back = JsonSerializer.Deserialize<ActivityLedger>(JsonSerializer.Serialize(l))!;
        Assert.Equal("2026-12-07", back.WeekNoticeShownFor);
        Assert.Equal("2026-12-08", back.WeekNoticeShownOn);
    }
}

public class CareStreakTests
{
    static readonly DateTime Today = new(2026, 12, 20);
    static IEnumerable<DateTime> Days(params int[] daysAgo) => daysAgo.Select(n => Today.AddDays(-n));

    [Fact] public void NothingCaredIsZero() => Assert.Equal(new CareStreakResult(0, 0), CareStreak.Compute(Array.Empty<DateTime>(), Today));

    [Fact] public void ConsecutiveDaysCount() => Assert.Equal(3, CareStreak.Compute(Days(0, 1, 2), Today).Current);

    [Fact] public void TodayStillOpenIsOnlyAPause() => Assert.Equal(2, CareStreak.Compute(Days(1, 2), Today).Current);

    [Fact] public void TodayStillOpenAfterAMissedDayKeepsTheStreak() =>
        Assert.Equal(2, CareStreak.Compute(Days(2, 3), Today).Current);   // yesterday missed (a pause), today still open

    [Fact] public void OneMissedDayPausesTheStreak() => Assert.Equal(4, CareStreak.Compute(Days(0, 1, 3, 4), Today).Current);

    [Fact]
    public void TwoMissedDaysInARowEndIt()
    {
        var r = CareStreak.Compute(Days(0, 3, 4, 5, 6), Today);
        Assert.Equal(1, r.Current);
        Assert.Equal(4, r.Best);
    }
}

public class AccessoryCatalogTests
{
    [Fact]
    public void StreaksEarnAccessoriesInOrder()
    {
        Assert.Empty(AccessoryCatalog.EarnedBy(2));
        Assert.Equal(new[] { "bow" }, AccessoryCatalog.EarnedBy(3).Select(a => a.Id));
        Assert.Equal(4, AccessoryCatalog.EarnedBy(30).Count());
    }

    [Fact]
    public void OnlyAnUnlockedChoiceIsWorn()
    {
        Assert.Equal("bow", AccessoryCatalog.Worn("BOW", new[] { "bow" }));
        Assert.Null(AccessoryCatalog.Worn("crown", new[] { "bow" }));
        Assert.Null(AccessoryCatalog.Worn(null, new[] { "bow" }));
        Assert.Null(AccessoryCatalog.Worn("hat", new[] { "hat" }));
    }
}

public class CountdownPolicyTests
{
    static readonly DateTime Today = new(2026, 12, 20);

    [Fact]
    public void AOneOffDateDisappearsOncePassed()
    {
        Assert.Equal(new DateTime(2026, 12, 25), CountdownPolicy.Next(new Countdown { Date = "2026-12-25" }, Today));
        Assert.Equal(Today, CountdownPolicy.Next(new Countdown { Date = "2026-12-20" }, Today));
        Assert.Null(CountdownPolicy.Next(new Countdown { Date = "2026-12-19" }, Today));
        Assert.Null(CountdownPolicy.Next(new Countdown { Date = "soon" }, Today));
    }

    [Fact]
    public void AYearlyDateRollsToNextYear()
    {
        Assert.Equal(new DateTime(2027, 3, 1), CountdownPolicy.Next(new Countdown { Date = "1990-03-01", RepeatsYearly = true }, Today));
        Assert.Equal(new DateTime(2026, 12, 31), CountdownPolicy.Next(new Countdown { Date = "2000-12-31", RepeatsYearly = true }, Today));
        Assert.Equal(new DateTime(2027, 2, 28), CountdownPolicy.Next(new Countdown { Date = "2024-02-29", RepeatsYearly = true }, Today));
    }

    static AgendaEvent AllDay(string title, int daysAhead, int length = 1, string uid = "u", string calendar = "Personal", string color = "Blue") =>
        new(uid, title, Today.AddDays(daysAhead), Today.AddDays(daysAhead + length), true, "", null, calendar, color);

    static UpcomingCountdown Entry(string title, int daysAhead, string id = "x") =>
        new(id, title, Today.AddDays(daysAhead), daysAhead, true);

    [Fact]
    public void OnlyAllDayEventsCountDown()
    {
        var timed = new AgendaEvent("t", "Standup", Today.AddDays(1).AddHours(9), Today.AddDays(1).AddHours(10), false, "", null);
        var list = CountdownPolicy.FromCalendar(new[] { timed, AllDay("Trip", 1) }, Today.AddHours(15));
        Assert.Equal("Trip", Assert.Single(list).Title);
        Assert.Equal(1, list[0].DaysLeft);
        Assert.True(list[0].IsAutomatic);
        Assert.Equal("cal-u-20261221", list[0].Id);
        Assert.Empty(CountdownPolicy.FromCalendar(null, Today));
    }

    [Fact]
    public void TheCalendarWindowRunsFromTodayToSixtyDaysAhead()
    {
        var list = CountdownPolicy.FromCalendar(new[]
        {
            AllDay("Yesterday", -1), AllDay("Now", 0), AllDay("Edge", 60), AllDay("Beyond", 61), AllDay("  ", 2),
        }, Today);
        Assert.Equal(new[] { "Now", "Edge" }, list.Select(u => u.Title));
        Assert.Equal(new[] { 0, 60 }, list.Select(u => u.DaysLeft));
    }

    [Fact]
    public void AnEventUnderWayIsNotUpcoming() => Assert.Empty(CountdownPolicy.FromCalendar(new[] { AllDay("Holiday trip", -1, length: 5) }, Today));

    [Fact]
    public void TheSameEventFromTwoCalendarsCountsOnce()
    {
        var list = CountdownPolicy.FromCalendar(new[]
        {
            AllDay("Eid", 3, uid: "a", calendar: "Personal"), AllDay(" eid ", 3, uid: "b", calendar: "Work"),
        }, Today);
        Assert.Equal(("Eid", "Personal"), (Assert.Single(list).Title, list[0].CalendarName));
    }

    [Fact]
    public void MergeDropsACalendarCopyOfAnAutomaticEntry()
    {
        var automatic = new[] { Entry("Christmas Day", 5, id: "auto-holiday-id"), Entry("Birthday", 8, id: "auto-birthday") };
        var calendar = CountdownPolicy.FromCalendar(new[] { AllDay("christmas day", 5), AllDay("Family dinner", 5), AllDay("birthday", 8) }, Today);
        var list = CountdownPolicy.Merge(automatic, calendar);
        Assert.Equal(new[] { "Christmas Day", "Family dinner", "Birthday" }, list.Select(u => u.Title));
        Assert.Equal("auto-holiday-id", list[0].Id);
        Assert.Equal("auto-birthday", list[2].Id);
    }

    [Fact]
    public void CountdownsAreSortedByDateThenTitle()
    {
        var list = CountdownPolicy.Merge(new[] { Entry("Zoo", 2), Entry("Later", 9) },
            CountdownPolicy.FromCalendar(new[] { AllDay("beta", 2), AllDay("Alpha", 2), AllDay("First", 1) }, Today));
        Assert.Equal(new[] { "First", "Alpha", "beta", "Zoo", "Later" }, list.Select(u => u.Title));
    }

    [Fact]
    public void TheCalendarNameAndColourAreCarriedOver()
    {
        var entry = Assert.Single(CountdownPolicy.FromCalendar(new[] { AllDay("Launch", 4, calendar: "Work", color: "Orange") }, Today));
        Assert.Equal(("Work", "Orange"), (entry.CalendarName, entry.CalendarColor));
    }

    [Fact]
    public void OldSettingsWithTheRemovedCapsuleCountdownKeysStillLoad()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>(
            """{"ShowCountdownInCapsule":true,"CountdownsHiddenFromCapsule":["x"],"ShowCountdownsTab":true}""")!;
        Assert.True(settings.ShowCountdownsTab);
    }
}

public class HabitStreakTests
{
    static readonly DateTime Today = new(2026, 12, 20);

    [Fact]
    public void CurrentRunEndsTodayOrYesterday()
    {
        Assert.Equal(3, HabitStreak.Current(new[] { Today, Today.AddDays(-1), Today.AddDays(-2) }, Today));
        Assert.Equal(2, HabitStreak.Current(new[] { Today.AddDays(-1), Today.AddDays(-2) }, Today));
        Assert.Equal(0, HabitStreak.Current(new[] { Today.AddDays(-2) }, Today));
    }

    [Fact]
    public void BestIsTheLongestRun() =>
        Assert.Equal(3, HabitStreak.Best(new[] { Today, Today.AddDays(-5), Today.AddDays(-6), Today.AddDays(-7), Today.AddDays(-9) }));
}

public class HolidayEngineNextTests
{
    [Fact]
    public void FindsTheNearestHolidayForTheChosenCountries()
    {
        var next = HolidayEngine.Next(new DateTime(2026, 12, 20), enableJapan: false, enableIndonesia: true);
        Assert.NotNull(next);
        Assert.Equal(new DateTime(2026, 12, 25), next!.Value.Date);
        Assert.All(next.Value.Holidays, h => Assert.Equal("id", h.Country));
    }

    [Fact]
    public void EachCountryGetsItsOwnNextHoliday()
    {
        var both = HolidayEngine.NextPerCountry(new DateTime(2026, 12, 5), enableJapan: true, enableIndonesia: true);
        Assert.Equal(2, both.Count);
        Assert.Equal(("id", new DateTime(2026, 12, 25)), (both[0].Holiday.Country, both[0].Date));
        Assert.Equal(("jp", new DateTime(2027, 1, 1)), (both[1].Holiday.Country, both[1].Date));
        Assert.Single(HolidayEngine.NextPerCountry(new DateTime(2026, 12, 5), enableJapan: true, enableIndonesia: false));
        Assert.Empty(HolidayEngine.NextPerCountry(new DateTime(2026, 12, 5), false, false));
    }

    [Fact]
    public void NoneWhenNoCountryOrPastTheList()
    {
        Assert.Null(HolidayEngine.Next(new DateTime(2026, 12, 20), false, false));
        Assert.Null(HolidayEngine.Next(new DateTime(2030, 1, 1), true, true));
    }
}

public class WeekReviewTests
{
    static readonly DateTime Monday = new(2026, 12, 14);

    [Fact]
    public void ComparesThisWeekSoFarWithTheWholeWeekBefore()
    {
        var ledger = new ActivityLedger();
        ledger.AddFocus(Monday, 50);
        ledger.AddFocus(Monday.AddDays(1), 25);
        ledger.AddTaskDone(Monday.AddDays(1));
        ledger.AddMessage(Monday, ActivitySource.Discord);
        ledger.AddFocus(Monday.AddDays(-3), 30);   // last week
        ledger.AddFocus(Monday.AddDays(5), 99);    // later this week: after "now", still counted only up to today
        for (int i = 0; i < 30; i++) ledger.AddMoodMinute(Monday, MascotMood.Idle);
        for (int i = 0; i < 10; i++) ledger.AddMoodMinute(Monday, MascotMood.Studying);
        var playtime = new GamePlaytimeLedger();
        playtime.Add("Game", Monday.AddHours(20), Monday.AddHours(22));
        var events = new[]
        {
            new AgendaEvent("1", "Team sync", Monday.AddHours(9), Monday.AddHours(10), false, "", "https://meet.example/x"),
            new AgendaEvent("2", "Standup", Monday.AddDays(3).AddHours(9), Monday.AddDays(3).AddHours(10), false, "", "https://meet.example/y"),
        };
        var now = Monday.AddDays(1).AddHours(18);

        var r = WeekReview.Build(ledger, playtime, events, Monday, now);

        Assert.Equal(75, r.This.FocusMinutes);
        Assert.Equal(30, r.Previous.FocusMinutes);
        Assert.Equal(1, r.This.TasksDone);
        Assert.Equal(1, r.This.Meetings);   // the Thursday standup has not happened yet
        Assert.Equal(7200, r.This.GameSeconds, 1);
        Assert.Equal(1, r.This.Messages[ActivitySource.Discord]);
        Assert.Equal(MascotMood.Studying, r.TopMood);   // idle time is left out
        Assert.Equal(Monday, r.BestDay);
        Assert.Equal(7, r.Days.Count);
        Assert.True(r.Days[5].IsFuture);
    }

    [Theory]
    [InlineData("en-US", "Mo")]
    [InlineData("ja-JP", "月")]
    [InlineData("id-ID", "Se")]
    [InlineData("zh-CN", "周一")]
    public void DayLabelsFitEveryCulture(string culture, string expected) =>
        Assert.Equal(expected, WeekReview.DayLabel(Monday, new System.Globalization.CultureInfo(culture)));

    [Theory]
    [InlineData(10, 4, "+6 vs last week")]
    [InlineData(4, 10, "−6 vs last week")]
    [InlineData(5, 5, "same as last week")]
    public void DeltaWording(double a, double b, string expected) => Assert.Equal(expected, WeekReview.DeltaText(a, b));

    [Theory]
    [InlineData(400, 65, "+5h 35m vs last week")]
    [InlineData(10, 30, "−20m vs last week")]
    [InlineData(30, 30, "same as last week")]
    public void TimeDeltasAreWrittenInHours(double a, double b, string expected) => Assert.Equal(expected, WeekReview.DeltaMinutesText(a, b));
}
