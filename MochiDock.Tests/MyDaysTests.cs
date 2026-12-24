using MochiDock.Core;

namespace MochiDock.Tests;

/// <summary>The user's own days. Tests that hand over a list use dates in 2090s, which no other test looks at.</summary>
public sealed class MyDaysTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 24, 3, 0, 0, TimeSpan.Zero);
    static readonly DateTime Today = new(2026, 12, 24);
    static DateTime D(string text) => MyDays.ParseDate(text)!.Value;
    static MyDay Day(string from, string? to = null, string kind = MyDay.Off, string name = "Break", bool yearly = false, long changed = 1, string? id = null) =>
        new() { Id = id ?? from + kind, Name = name, Kind = kind, From = from, To = to ?? from, Yearly = yearly, Changed = changed };

    [Theory]
    [InlineData("12/29-1/3", "2026-12-29", "2027-01-03")]
    [InlineData("12/29 - 1/3", "2026-12-29", "2027-01-03")]
    [InlineData("12月29日〜1月3日", "2026-12-29", "2027-01-03")]
    [InlineData("１２／２９～１／３", "2026-12-29", "2027-01-03")]
    [InlineData("8/12-16", "2027-08-12", "2027-08-16")]
    [InlineData("12/20 to 12/26", "2026-12-20", "2026-12-26")]   // under way
    [InlineData("12/23", "2027-12-23", "2027-12-23")]
    [InlineData("12/24", "2026-12-24", "2026-12-24")]
    [InlineData("2027-01-16", "2027-01-16", "2027-01-16")]
    [InlineData("2027年1月16日", "2027-01-16", "2027-01-16")]
    [InlineData("2026/12/29 ~ 2027/01/03", "2026-12-29", "2027-01-03")]
    [InlineData("2026/12/29-1/3", "2026-12-29", "2027-01-03")]
    [InlineData("2/29", "2028-02-29", "2028-02-29")]
    [InlineData("2020/5/1", "2020-05-01", "2020-05-01")]
    public void DatesAreRead(string text, string from, string to) =>
        Assert.Equal([(D(from), D(to))], MyDayInput.Parse(text, Today)!);

    [Fact]
    public void SeveralDatesAreReadAtOnce() =>
        Assert.Equal(["2027-01-16", "2027-02-20", "2027-03-13"], MyDayInput.Parse("2027/1/16, 2027/2/20、3/13, 3/13", Today)!.Select(d => MyDays.Format(d.From)));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("soon")]
    [InlineData("13/1")]
    [InlineData("2027/2/29")]
    [InlineData("8/16-12")]
    [InlineData("1/1, x")]
    [InlineData("2027/1/1-2027/12/31")]
    [InlineData("99999/1/1")]
    public void OtherTextIsRefused(string? text) => Assert.Null(MyDayInput.Parse(text, Today));

    [Fact]
    public void AYearlyBreakGoesOverNewYear()
    {
        MyDay[] days = [Day("2026-12-29", "2027-01-03", yearly: true)];
        foreach (string off in new[] { "2026-12-29", "2027-01-03", "2029-12-31", "2030-01-01" }) Assert.True(MyDays.On(days, D(off))?.IsOff, off);
        foreach (string not in new[] { "2025-12-30", "2026-01-02", "2026-12-28", "2027-01-04" }) Assert.Null(MyDays.On(days, D(not)));
    }

    [Fact]
    public void ASingleDayBeatsTheBreakAroundIt()
    {
        MyDay[] days = [Day("2027-08-12", "2027-08-16", changed: 9), Day("2027-08-13", kind: MyDay.Work, changed: 2), Day("2027-08-12", "2027-08-16", MyDay.Work, changed: 1)];
        Assert.Equal(MyDayStatus.Off, MyDays.On(days, D("2027-08-12"))!.Value.Status);
        Assert.Equal(MyDayStatus.Work, MyDays.On(days, D("2027-08-13"))!.Value.Status);
    }

    [Fact]
    public void ARecommendedLeaveDayIsWorkUntilLeaveIsTaken()
    {
        var date = D("2027-01-16");
        var days = MyDays.Mark([], date, MyDay.Leave, Now);
        Assert.Equal(("有給推奨日 · leave recommended", false), (MyDays.On(days, date)!.Value.Text, MyDays.On(days, date)!.Value.IsOff));
        days = MyDays.SetTaken(days, days[0].Id, date, true, Now);
        Assert.Equal(("有給推奨日 · on leave", true), (MyDays.On(days, date)!.Value.Text, MyDays.On(days, date)!.Value.IsOff));
        Assert.False(MyDays.On(MyDays.SetTaken(days, days[0].Id, date, false, Now), date)!.Value.IsOff);
    }

    [Fact]
    public void MarkingADayAgainChangesIt()
    {
        var days = MyDays.Mark(MyDays.Mark([], D("2027-01-16"), MyDay.Leave, Now), D("2027-01-16"), MyDay.Work, Now);
        Assert.Equal((MyDay.Work, "Work day"), (Assert.Single(days).Kind, days[0].Name));
        var named = MyDays.Set(days, days[0] with { Name = "棚卸し" }, Now);
        Assert.Equal("棚卸し", Assert.Single(MyDays.Mark(named, D("2027-01-16"), MyDay.Off, Now)).Name);
        Assert.Equal(2, MyDays.Mark([Day("2027-08-12", "2027-08-16")], D("2027-08-13"), MyDay.Work, Now).Count);
    }

    [Fact]
    public void FastingAndWeekdayTasksFollowOwnDays()
    {
        try
        {
            // 2091-01-01 is a Monday; the 6th a Saturday.
            var days = new[] { Day("2091-01-02", "2091-01-03"), Day("2091-01-06", kind: MyDay.Leave), Day("2091-01-07", kind: MyDay.Work) };
            MyDays.Use(days, tasksFollow: false);
            Assert.True(FastingPolicy.IsDayOff(D("2091-01-02"), false, false));
            Assert.False(FastingPolicy.IsDayOff(D("2091-01-06"), false, false));
            Assert.False(FastingPolicy.IsDayOff(D("2091-01-07"), false, false));
            Assert.True(FastingPolicy.IsDayOff(D("2091-01-13"), false, false));
            DateTime Next(string from) => TaskRepeatRule.Weekdays.Next(D(from), true, D(from))!.Value;
            Assert.Equal(D("2091-01-02"), Next("2091-01-01"));
            Assert.Equal(D("2091-01-08"), Next("2091-01-05"));
            MyDays.Use(days, tasksFollow: true);
            Assert.Equal(D("2091-01-04"), Next("2091-01-01"));
            Assert.Equal(D("2091-01-06"), Next("2091-01-05"));
            Assert.Equal(D("2091-01-04"), TaskRepeatRule.Weekdays.FirstOnOrAfter(D("2091-01-02")));
            // Every day off: the search ends instead of running forever.
            MyDays.Use(Enumerable.Range(0, 8).Select(i => { var from = D("2091-01-01").AddDays(91 * i); return Day(MyDays.Format(from), MyDays.Format(from.AddDays(90))); }), tasksFollow: true);
            Assert.True(Next("2091-01-01") > D("2091-12-31"));
        }
        finally { MyDays.Use([], false); }
    }

    [Fact]
    public void CountdownsShowABreakOnceAndTheNextOneHoweverFar()
    {
        MyDay[] days = [Day("2027-08-12", "2027-08-16", name: "お盆休み"), Day("2027-05-01", name: "Far"), Day("2026-12-20", "2026-12-26", name: "Now"),
            Day("2026-12-26", kind: MyDay.Leave), Day("2020-12-29", "2021-01-03", name: "年末年始", yearly: true), Day("2027-01-20", name: "Soon")];
        Assert.Equal([("年末年始", 5), ("Soon", 27)], MyDays.Countdowns(days, Today).Select(c => (c.Title, c.DaysLeft)));
        Assert.Equal(["Far"], MyDays.Countdowns(days[..3], Today).Select(c => c.Title));
    }

    [Fact]
    public void TwoPcsEndUpWithTheSameListInAnyOrder()
    {
        var start = new List<MyDay> { Day("2027-01-01", id: "a"), Day("2027-01-02", id: "b"), Day("2027-01-03", id: "c") };
        var one = MyDays.Delete(MyDays.Mark(start, D("2027-02-01"), MyDay.Work, Now), "a", Now);
        var two = MyDays.Set(start, start[1] with { Name = "Renamed" }, Now.AddSeconds(5));
        var merged = MyDays.Merge(one, two, Now);
        Assert.Equal(merged, MyDays.Merge(two, one, Now));
        Assert.Equal(merged, MyDays.Merge(merged, one, Now));
        Assert.True(merged.Single(d => d.Id == "a").Deleted);
        Assert.Equal("Renamed", merged.Single(d => d.Id == "b").Name);
        Assert.Equal(4, merged.Count);
        // The same moment on both: still one answer.
        var x = start[2] with { Name = "X", Changed = 7 }; var y = start[2] with { Name = "Y", Changed = 7 };
        Assert.Equal(MyDays.Merge([x], [y], Now), MyDays.Merge([y], [x], Now));
    }

    [Fact]
    public void AChangeWinsEvenWhenThisPcsClockIsBehind()
    {
        var day = Day("2027-01-01", changed: Now.AddDays(3).ToUnixTimeMilliseconds());
        Assert.True(MyDays.Merge([day], MyDays.Delete([day], day.Id, Now), Now).Single().Deleted);
    }

    [Fact]
    public void ACodeBringsTheDaysOver()
    {
        var days = MyDays.Delete(MyDays.Set(MyDays.Set([], Day("2026-12-29", "2027-01-03", name: "年末年始", yearly: true), Now), Day("2027-01-16", id: "gone"), Now), "gone", Now);
        string code = MyDays.ToCode(days);
        Assert.Matches("^MOCHIDAYS1\\.[A-Za-z0-9_-]+$", code);
        var read = MyDays.FromCode("  " + code.Insert(30, "\r\n ") + "\n", Now)!;
        Assert.Equal("年末年始", Assert.Single(read).Name);

        var (list, added, updated) = MyDays.Add([], read, Now);
        Assert.Equal((1, 0), (added, updated));
        Assert.Equal((0, 0), (MyDays.Add(list, read, Now).Added, MyDays.Add(list, read, Now).Updated));
        // Pasted again after deleting it here: it was asked for, so it comes back.
        Assert.False(Assert.Single(MyDays.Add(MyDays.Delete(list, list[0].Id, Now), read, Now).Days).Deleted);
        // Typed by hand on both PCs: one day, not two.
        Assert.Equal(0, MyDays.Add([list[0] with { Id = "typed" }], read, Now).Added);
        foreach (string? bad in new[] { null, "", "hello", "MOCHIDAYS1.", "MOCHIDAYS1.!!!", code[..^6] }) Assert.True(MyDays.FromCode(bad, Now) is null or { Count: 0 }, bad);
    }

    [Fact]
    public void DamagedEntriesAreDropped()
    {
        MyDay?[] days = [null, Day("x"), Day("2027-01-05", "2027-01-01"), Day("2027-01-01", kind: "other"), Day("2027-01-01", "2028-01-01"), new() { From = null!, To = null! },
            Day("2027-01-01") with { Name = " A\r\n  name " + new string('x', 60), Taken = null! }, Day("2020-01-01", id: "old") with { Deleted = true }];
        var day = Assert.Single(MyDays.Clean(days, Now));
        Assert.StartsWith("A name x", day.Name);
        Assert.Equal((40, ""), (day.Name.Length, day.Taken));
    }

    [Fact]
    public void ARestoredCopyWinsOverALinkedPc()
    {
        var copy = new List<MyDay> { Day("2027-01-01", id: "a"), Day("2027-01-02", id: "b") };
        var current = MyDays.Set(MyDays.Delete(copy, "a", Now), Day("2027-01-09", id: "new"), Now);
        var restored = MyDays.Restore(current, copy, Now);
        Assert.Equal(["a", "b"], MyDays.Merge(restored, current, Now).Where(d => !d.Deleted).Select(d => d.Id));
    }

    [Fact]
    public void AFileOfAnotherFormatIsNotRead()
    {
        string file = MyDays.ToFile("pc1", [Day("2027-01-01", name: "お盆")]);
        Assert.Contains("お盆", file);
        Assert.Equal(("pc1", 1), (MyDays.FromFile(file, Now)!.Value.Pc, MyDays.FromFile(file, Now)!.Value.Days.Count));
        foreach (string bad in new[] { "", "null", "{}", "[]", file[..50], file.Replace("days/1", "days/2") }) Assert.Null(MyDays.FromFile(bad, Now));
    }
}
