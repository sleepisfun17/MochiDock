using MochiDock.Core;

namespace MochiDock.Tests;

public class FastingPolicyTests
{
    [Fact]
    public void ScoreQadhaDay_PrefersShorterFastAndMonThuAyyamulBidhDayOff()
    {
        var mon = new DateTime(2026, 12, 14); // Monday
        var tue = new DateTime(2026, 12, 15); // Tuesday
        var fri = new DateTime(2026, 12, 18); // Friday

        int monScore = FastingPolicy.ScoreQadhaDay(mon, TimeSpan.FromHours(10.5), isDayOff: false, isAyyamulBidh: false);
        int tueScore = FastingPolicy.ScoreQadhaDay(tue, TimeSpan.FromHours(10.5), isDayOff: false, isAyyamulBidh: false);
        int friScore = FastingPolicy.ScoreQadhaDay(fri, TimeSpan.FromHours(10.5), isDayOff: false, isAyyamulBidh: false);

        Assert.True(monScore > tueScore);
        Assert.True(tueScore > friScore);
        Assert.NotEqual(int.MinValue, friScore); // Friday still eligible with small penalty
    }

    [Fact]
    public void IsDayOff_IncludesWeekendsAndJapaneseHolidays()
    {
        Assert.True(FastingPolicy.IsDayOff(new DateTime(2026, 12, 19), includeJpHolidays: false, includeIdHolidays: false)); // Saturday
        Assert.True(FastingPolicy.IsDayOff(new DateTime(2026, 1, 1), includeJpHolidays: true, includeIdHolidays: false));   // New Year's Day (JP)
    }

    [Fact]
    public void ComputeQadhaSummary_CountsOpeningPlusMissedMinusDone()
    {
        var data = new FastingData
        {
            OpeningQadhaBalance = 10,
            RamadanDays = new() { ["2026-03-01"] = FastingPolicy.StatusMissed, ["2026-03-02"] = FastingPolicy.StatusFasted },
            QadhaDays = new() { ["2026-12-10"] = FastingPolicy.StatusDone }
        };

        var summary = FastingPolicy.ComputeQadhaSummary(data, new DateTime(2026, 12, 14));
        Assert.Equal(10, summary.Remaining); // 10 + 1 - 1
        Assert.True(summary.DaysToRamadan > 0);
        Assert.True(summary.PerWeekNeeded >= 1);
    }

    [Fact]
    public void SuggestBestDays_ReturnsNonForbiddenFutureDays()
    {
        var data = new FastingData { OpeningQadhaBalance = 5 };
        var suggestions = FastingPolicy.SuggestBestDays(
            data,
            new DateTime(2026, 12, 14),
            _ => TimeSpan.FromHours(10.75),
            includeJpHolidays: true,
            includeIdHolidays: false,
            maxCount: 5);

        Assert.Equal(5, suggestions.Count);
        Assert.All(suggestions, s => Assert.False(FastingPolicy.IsForbiddenFastingDay(s.Date)));
    }

    [Fact]
    public void BuildEvenPlan_RespectsMaxConsecutiveTwoDays()
    {
        var data = new FastingData { OpeningQadhaBalance = 14 };
        var plan = FastingPolicy.BuildEvenPlan(
            data,
            new DateTime(2026, 12, 14),
            _ => TimeSpan.FromHours(10.75),
            includeJpHolidays: true,
            includeIdHolidays: false,
            neededCount: 14,
            maxConsecutive: 2);

        Assert.Equal(14, plan.Count);
        int run = 1;
        for (int i = 1; i < plan.Count; i++)
        {
            if ((plan[i].Date - plan[i - 1].Date).Days == 1) run++;
            else run = 1;
            Assert.True(run <= 2, $"Found {run} consecutive fasting days ending {plan[i].Date:yyyy-MM-dd}");
        }
    }

    [Fact]
    public void RebuildPlan_KeepsHandPlannedDaysAndPlansOnlyTheRest()
    {
        var today = new DateTime(2026, 12, 14);
        var data = new FastingData { OpeningQadhaBalance = 5 };
        FastingPolicy.PlanByHand(data, today.AddDays(1));
        FastingPolicy.PlanByHand(data, today.AddDays(2));

        Rebuild(data, today);
        Rebuild(data, today);

        Assert.True(FastingPolicy.IsPlannedByHand(data, today.AddDays(1)));
        Assert.True(FastingPolicy.IsPlannedByHand(data, today.AddDays(2)));
        Assert.Equal(5, data.QadhaDays.Count);
        Assert.False(data.QadhaDays.ContainsKey("2026-12-17")); // would be a third day in a row
    }

    [Fact]
    public void RebuildPlan_AddsNothingWhenHandPlannedDaysCoverWhatIsOwed()
    {
        var today = new DateTime(2026, 12, 14);
        var data = new FastingData { OpeningQadhaBalance = 1 };
        FastingPolicy.PlanByHand(data, today.AddDays(1));
        Assert.False(FastingPolicy.HasReplaceablePlans(data, today));

        Rebuild(data, today);

        Assert.Equal("2026-12-15", Assert.Single(data.QadhaDays).Key);
    }

    [Fact]
    public void SetDay_ClearingADayForgetsItWasPlannedByHand()
    {
        var day = new DateTime(2026, 12, 15);
        var data = new FastingData();
        FastingPolicy.PlanByHand(data, day);
        FastingPolicy.SetDay(data, day, FastingPolicy.StatusDone);
        FastingPolicy.SetDay(data, day, FastingPolicy.StatusPlanned);
        Assert.True(FastingPolicy.IsPlannedByHand(data, day));

        FastingPolicy.SetDay(data, day, null);
        Assert.Empty(data.PinnedDays);
    }

    [Fact]
    public void FastingData_WithoutPinnedDaysStillLoads()
    {
        var data = System.Text.Json.JsonSerializer.Deserialize<FastingData>("""{"OpeningUtangBalance":3}""")!;
        Assert.Equal(3, data.OpeningQadhaBalance);
        Assert.Empty(data.PinnedDays);
    }

    private static void Rebuild(FastingData data, DateTime today) =>
        FastingPolicy.RebuildPlan(data, today, _ => TimeSpan.FromHours(11), includeJpHolidays: false, includeIdHolidays: false);

    [Fact]
    public void GetDayActionLabel_MatchesFutureAndTodayOrPast()
    {
        var today = new DateTime(2026, 12, 14);
        Assert.Equal("Plan", FastingPolicy.GetDayActionLabel(today.AddDays(1), null, today));
        Assert.Equal("Planned ✓", FastingPolicy.GetDayActionLabel(today.AddDays(1), FastingPolicy.StatusPlanned, today));
        Assert.Equal("Mark done", FastingPolicy.GetDayActionLabel(today, null, today));
        Assert.Equal("Mark done", FastingPolicy.GetDayActionLabel(today, FastingPolicy.StatusPlanned, today));
        Assert.Equal("Done ✓", FastingPolicy.GetDayActionLabel(today, FastingPolicy.StatusDone, today));
        Assert.Equal("Done ✓", FastingPolicy.GetDayActionLabel(today.AddDays(-1), FastingPolicy.StatusDone, today));
    }

    [Fact]
    public void ActionsFor_OffersOnlyWhatFitsTheDay()
    {
        var today = new DateTime(2026, 12, 14);
        Assert.Equal([FastingAction.Plan, FastingAction.AutoPlan], FastingPolicy.ActionsFor(today.AddDays(3), null, today));
        Assert.Equal([FastingAction.Unplan, FastingAction.AutoPlan],
            FastingPolicy.ActionsFor(today.AddDays(3), FastingPolicy.StatusPlanned, today));
        Assert.Equal([FastingAction.MarkDone, FastingAction.AutoPlan], FastingPolicy.ActionsFor(today.AddDays(-2), null, today));
        Assert.Equal([FastingAction.NotDone, FastingAction.AutoPlan],
            FastingPolicy.ActionsFor(today, FastingPolicy.StatusDone, today));
        var ramadan = FastingPolicy.FindNextRamadanStart(today);
        Assert.Equal([FastingAction.RamadanFasted, FastingAction.RamadanMissed], FastingPolicy.ActionsFor(ramadan, null, today));
    }

    [Fact]
    public void CalendarMark_OnlyForPlannedAndDone()
    {
        Assert.False(FastingPolicy.CalendarMark(FastingPolicy.StatusPlanned)?.Filled);
        Assert.True(FastingPolicy.CalendarMark(FastingPolicy.StatusDone)?.Filled);
        Assert.Null(FastingPolicy.CalendarMark(null));
    }

    [Fact]
    public void ReminderDue_AfterIsha_OncePerPlannedDay()
    {
        var data = new FastingData();
        data.QadhaDays["2026-12-17"] = FastingPolicy.StatusPlanned;
        var isha = new TimeSpan(17, 55, 0);
        Assert.Null(FastingPolicy.ReminderDue(data, new DateTime(2026, 12, 16, 17, 0, 0), isha));
        Assert.Equal("2026-12-17", FastingPolicy.ReminderDue(data, new DateTime(2026, 12, 16, 18, 0, 0), isha));
        Assert.Null(FastingPolicy.ReminderDue(data, new DateTime(2026, 12, 15, 21, 0, 0), isha));
        data.LastReminderDate = "2026-12-17";
        Assert.Null(FastingPolicy.ReminderDue(data, new DateTime(2026, 12, 16, 21, 0, 0), isha));
    }

    [Theory]
    [InlineData(0, null, "I fasted (wasn't planned)")]
    [InlineData(-1, null, "I fasted this day")]
    [InlineData(0, FastingPolicy.StatusPlanned, "I fasted")]
    public void ActionLabel_SaysWhatMarkingDoneMeans(int offset, string? status, string expected)
    {
        var today = new DateTime(2026, 12, 14);
        Assert.Equal(expected, FastingPolicy.ActionLabel(FastingAction.MarkDone, today.AddDays(offset), status, today));
    }

    [Fact]
    public void ActionsFor_RamadanDay_OffersFastedMissedAndClear()
    {
        var ramadanDay = new DateTime(2027, 2, 10);
        Assert.True(FastingPolicy.IsRamadan(ramadanDay));
        var unlogged = FastingPolicy.ActionsFor(ramadanDay, null, ramadanDay);
        Assert.Equal(new[] { FastingAction.RamadanFasted, FastingAction.RamadanMissed }, unlogged);

        var fasted = FastingPolicy.ActionsFor(ramadanDay, FastingPolicy.StatusFasted, ramadanDay);
        Assert.Equal(new[] { FastingAction.RamadanMissed, FastingAction.RamadanClear }, fasted);
    }

    [Fact]
    public void SetRamadanDay_MissedRaisesRemainingAndClearLowersIt()
    {
        var data = new FastingData { OpeningQadhaBalance = 2 };
        var ramadanDay = new DateTime(2027, 2, 10);
        Assert.Equal(2, FastingPolicy.ComputeQadhaSummary(data, ramadanDay).Remaining);

        FastingPolicy.SetRamadanDay(data, ramadanDay, FastingPolicy.StatusMissed);
        Assert.Equal(3, FastingPolicy.ComputeQadhaSummary(data, ramadanDay).Remaining);

        FastingPolicy.SetRamadanDay(data, ramadanDay, null);
        Assert.Equal(2, FastingPolicy.ComputeQadhaSummary(data, ramadanDay).Remaining);
    }
}
