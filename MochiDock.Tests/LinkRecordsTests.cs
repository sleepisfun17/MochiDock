using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

/// <summary>The rules for linked tasks and habit ticks, on plain texts. A task part is only there when it is not empty.</summary>
public sealed class LinkRecordsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 25, 12, 0, 0, DateTimeOffset.Now.Offset);
    private static string What(string id) => LinkRecords.TaskKey(id, LinkRecords.What);
    private static string Note(string id) => LinkRecords.TaskKey(id, "note");
    private static string Done(string id) => LinkRecords.TaskKey(id, "done");

    private sealed class Pc(string name)
    {
        public Dictionary<string, string> Here = new();
        public LinkState State = new();
        public LinkFile File = new(name, [], new Dictionary<string, (string?, long)>());

        public Pc Set(params (string Key, string? Value)[] values)
        {
            foreach (var (key, value) in values) if (value == null) Here.Remove(key); else Here[key] = value;
            return this;
        }

        public Pc Sync(DateTimeOffset at, params Pc[] others)
        {
            var read = others.Select(o => LinkFile.Parse(o.File.ToText())!).ToList();
            foreach (var group in new[] { LinkRecords.Tasks, LinkRecords.Ticks }.Except(State.Groups).ToList()) State.Join(group, Here, read, true, at);
            var files = LinkRecords.Prepare(State, read, at);
            State.Observe(Here, at);
            var changes = State.Merge(files, (_, _) => true, at);
            LinkRecords.DropDeletedParts(State);
            Take(changes);
            File = State.ToFile(name);
            return this;
        }

        public void Take(Dictionary<string, string?> changes)
        {
            foreach (var (key, value) in changes) Set((key, value));
            // A task that is gone takes its parts along.
            foreach (var key in Here.Keys.Where(k => LinkRecords.Task(k) is { } t && !Here.ContainsKey(What(t.Id))).ToList()) Here.Remove(key);
            State.Applied(changes.Keys, Here);
        }
    }

    private static (Pc A, Pc B) Linked()
    {
        var a = new Pc("a").Set((What("1"), "\"Milk\""), (Note("1"), "\"2 l\""));
        var b = new Pc("b").Set((What("2"), "\"Bread\""));
        a.Sync(Start); b.Sync(Start.AddMinutes(1), a); a.Sync(Start.AddMinutes(2), b);
        return (a, b);
    }

    private static void Same(Pc a, Pc b) => Assert.Equal(a.Here.OrderBy(x => x.Key), b.Here.OrderBy(x => x.Key));

    [Fact]
    public void KeysAreReadBack()
    {
        Assert.Equal(("a/b", "note"), LinkRecords.Task(LinkRecords.TaskKey("a/b", "note")));
        Assert.Equal((new DateTime(2026, 12, 25), "h1"), LinkRecords.Tick(LinkRecords.TickKey("2026-12-25", "h1")));
        foreach (var bad in new[] { "Tasks/", "Tasks/x", "HabitTicks/2026-12-25/", "HabitTicks/2026-13-25/h", "Habits/1", "" })
        { Assert.Null(LinkRecords.Task(bad)); Assert.Null(LinkRecords.Tick(bad)); }
        Assert.Equal((LinkRecords.Tasks, LinkRecords.Ticks), (LinkGroups.Of(What("1")), LinkGroups.Of("HabitTicks/2026-12-25/h")));
        Assert.Null(LinkGroups.Of("Tasks"));
    }

    [Fact]
    public void JoiningKeepsTheTasksOfBoth()
    {
        var (a, b) = Linked();
        Same(a, b);
        Assert.Equal(3, a.Here.Count);
    }

    [Fact]
    public void DifferentPartsChangedOnTwoPcsAreBothKeptAndTheNewestOfOnePartWins()
    {
        var (a, b) = Linked();
        a.Set((Note("1"), "\"3 l\""), (What("2"), "\"Rolls\"")).Sync(Start.AddHours(1));
        b.Set((Done("1"), "{}"), (What("2"), "\"Rye bread\"")).Sync(Start.AddHours(2));
        a.Sync(Start.AddHours(3), b); b.Sync(Start.AddHours(3), a);
        Same(a, b);
        Assert.Equal(("\"3 l\"", "{}", "\"Rye bread\""), (a.Here[Note("1")], a.Here[Done("1")], a.Here[What("2")]));
        // Emptying a part and unticking are changes too.
        a.Set((Note("1"), null), (Done("1"), null)).Sync(Start.AddHours(4), b);
        b.Sync(Start.AddHours(5), a);
        Assert.Equal([What("1"), What("2")], b.Here.Keys.Order());
    }

    [Fact]
    public void ADeletedTaskIsGoneEverywhereAndLeavesOneMark()
    {
        var (a, b) = Linked();
        a.Set((What("1"), null), (Note("1"), null)).Sync(Start.AddHours(1), b);
        Assert.Equal([What("1"), What("2")], a.State.Values.Keys.Order());
        // The other one was off; it had changed the note after that. Deleted stays deleted.
        b.Set((Note("1"), "\"4 l\"")).Sync(Start.AddHours(2), a);
        Assert.Equal([What("2")], b.Here.Keys);
        int version = a.State.Version;
        a.Sync(Start.AddHours(3), b); a.Sync(Start.AddHours(4), b);
        Assert.Equal(version, a.State.Version);
    }

    [Fact]
    public void AnUnusedPcWithADeletedTaskCausesNoWork()
    {
        var (a, b) = Linked();
        a.Set((What("1"), null), (Note("1"), null)).Sync(Start.AddHours(1), b);
        int version = a.State.Version;
        for (int i = 2; i < 5; i++) a.Sync(Start.AddHours(i), b);   // b never looks again
        Assert.Equal(version, a.State.Version);
    }

    [Fact]
    public void UndoBringsATaskBackEverywhere()
    {
        var (a, b) = Linked();
        a.Set((What("1"), null), (Note("1"), null)).Sync(Start.AddHours(1), b);
        b.Sync(Start.AddHours(1), a);
        a.Set((What("1"), "\"Milk\""), (Note("1"), "\"2 l\"")).Sync(Start.AddHours(2), b);
        b.Sync(Start.AddHours(2), a);
        Same(a, b);
        Assert.Equal("\"2 l\"", b.Here[Note("1")]);
    }

    [Fact]
    public void ALostListIsNotAnEmptyOne()
    {
        var (a, b) = Linked();
        a.Here.Clear();
        a.Take(a.State.Lost(a.Here, g => g == LinkRecords.Tasks));
        a.Sync(Start.AddHours(1), b); b.Sync(Start.AddHours(1), a);
        Same(a, b);
        Assert.Equal(3, b.Here.Count);
        // An older copy that still has a deleted task does not bring it back.
        a.Set((What("2"), null)).Sync(Start.AddHours(2), b);
        a.Set((What("2"), "\"Bread\""));
        a.Take(a.State.Lost(a.Here, _ => true));
        Assert.DoesNotContain(What("2"), a.Here.Keys);
    }

    [Fact]
    public void LinkingAgainNeverDeletes()
    {
        var (a, b) = Linked();
        b.State.Leave(LinkRecords.Tasks);
        a.Set((What("2"), null)).Sync(Start.AddHours(1), b);
        b.Sync(Start.AddHours(2), a);
        a.Sync(Start.AddHours(3), b);
        Same(a, b);
        Assert.Contains(What("2"), a.Here.Keys);
    }

    [Fact]
    public void ADeletionIsForgottenAfterAYear()
    {
        var (a, _) = Linked();
        a.Set((What("1"), null), (Note("1"), null)).Sync(Start.AddHours(1));
        a.Sync(Start.AddDays(300));
        Assert.Contains(What("1"), a.State.Values.Keys);
        a.Sync(Start.AddDays(400));
        Assert.DoesNotContain(What("1"), a.State.Values.Keys);
    }

    [Fact]
    public void TicksOfBothAreKeptAndAnUntickReachesTheOther()
    {
        string first = LinkRecords.TickKey("2026-12-24", "h"), second = LinkRecords.TickKey("2026-12-25", "h");
        var a = new Pc("a").Set((first, "true"));
        var b = new Pc("b").Set((second, "true"));
        a.Sync(Start); b.Sync(Start.AddMinutes(1), a); a.Sync(Start.AddMinutes(2), b);
        Same(a, b);
        Assert.Equal(2, a.Here.Count);
        b.Set((first, null)).Sync(Start.AddHours(1), a); a.Sync(Start.AddHours(1), b);
        Assert.Equal([second], a.Here.Keys);
    }

    [Fact]
    public void ADayTheLedgerDropsIsNotUnticked()
    {
        var today = Start.LocalDateTime.Date;
        var ledger = new ActivityLedger();
        foreach (int ago in new[] { 0, LinkRecords.TickDays - 1, LinkRecords.TickDays, ActivityLedger.KeepDays - 1 }) ledger.SetHabitDone(today.AddDays(-ago), "h", true);
        var flat = LinkRecords.FlattenTicks(ledger, today);
        Assert.Equal(2, flat.Count);

        var a = new Pc("a").Set([.. flat.Select(f => (f.Key, (string?)f.Value))]);
        var b = new Pc("b");
        a.Sync(Start); b.Sync(Start, a);
        Assert.Equal(2, b.Here.Count);
        // Two days later the oldest is no longer linked: no mark, and the other PC keeps what it has.
        a.Set((LinkRecords.TickKey(ActivityLedger.Key(today.AddDays(1 - LinkRecords.TickDays)), "h"), null)).Sync(Start.AddDays(2), b);
        Assert.Single(a.State.Values);
        b.Sync(Start.AddDays(2), a);
        Assert.Equal(2, b.Here.Count);
    }

    [Fact]
    public void HabitsWithOneNameBecomeOneOnEveryPc()
    {
        List<HabitDefinition> both = [new() { Id = "b", Name = "Water" }, new() { Id = "a", Name = " water " }, new() { Id = "c", Name = "Read" }];
        var (habits, moved) = LinkRecords.JoinHabits(both, both);
        Assert.Equal(["a", "c"], habits.Select(h => h.Id));
        Assert.Equal(new Dictionary<string, string> { ["b"] = "a" }, moved);
        // The PC that had "b" only sees that it was replaced.
        (habits, moved) = LinkRecords.JoinHabits([new() { Id = "b", Name = "Water" }], habits);
        Assert.Equal(("a", 2), (moved["b"], habits.Count));
        Assert.Empty(LinkRecords.JoinHabits([new() { Id = "x", Name = "Gone" }], habits).Moved);

        var ledger = new ActivityLedger();
        var day = new DateTime(2026, 12, 25);
        ledger.SetHabitDone(day, "a", true); ledger.SetHabitDone(day, "b", true); ledger.SetHabitDone(day.AddDays(-1), "b", true);
        ledger.MoveHabit("b", "a");
        Assert.Equal((2, 0), (ledger.HabitDays("a").Count(), ledger.HabitDays("b").Count()));
        Assert.Equal(["a"], ledger.Find(day)!.HabitsDone);
    }

    [Fact]
    public void FastingRecordsAndThePrayerLogComeBackTheSame()
    {
        var data = new FastingData { OpeningQadhaBalance = 7, RamadanStartOffsetDays = -1, MaxConsecutiveFastingDays = 3 };
        var day = new DateTime(2026, 12, 25);
        FastingPolicy.SetRamadanDay(data, day.AddDays(-300), FastingPolicy.StatusMissed);
        FastingPolicy.SetDay(data, day, FastingPolicy.StatusDone);
        FastingPolicy.PlanByHand(data, day.AddDays(2));
        data.LastReminderDate = "2026-12-25";
        var flat = WorshipLink.Flatten(data);
        Assert.Equal(6, flat.Count);
        var copy = new FastingData();
        foreach (var (key, value) in flat) { Assert.Equal(LinkRecords.Fasting, LinkGroups.Of(key)); Assert.True(WorshipLink.Usable(key, value)); WorshipLink.Set(copy, key, value); }
        Assert.Equal(flat, WorshipLink.Flatten(copy));
        Assert.True(FastingPolicy.IsPlannedByHand(copy, day.AddDays(2)));
        Assert.Equal("", copy.LastReminderDate);
        foreach (var key in flat.Keys) WorshipLink.Set(copy, key, null);
        Assert.Empty(WorshipLink.Flatten(copy));

        var log = new PrayerLogData();
        PrayerLog.Set(log, day, 0, PrayerMark.Prayed); PrayerLog.Set(log, day, 4, PrayerMark.MadeUp);
        var marks = WorshipLink.Flatten(log);
        var other = new PrayerLogData();
        foreach (var (key, value) in marks) { Assert.Equal(LinkRecords.Prayers, LinkGroups.Of(key)); Assert.True(WorshipLink.Usable(key, value)); WorshipLink.Set(other, key, value); }
        Assert.Equal(log.Days, other.Days);

        foreach (var (key, value) in new[] { ("Fasting/qadha/2026-12-25", "\"Eaten\""), ("Fasting/qadha/someday", "\"Done\""), ("Fasting/owed", "\"many\""), ("Fasting/ramadan/2026-12-25", "3"),
            ("PrayerLog/2026-12-25/5", "\"Prayed\""), ("PrayerLog/2026-12-25/1", "\"9\""), ("PrayerLog/2026-12-25", "\"Prayed\"") })
            Assert.False(WorshipLink.Usable(key, value), key + value);
    }

    [Fact]
    public void LinkingKeepsOneAutomaticPlanAndEveryFastThatWasDone()
    {
        var today = Start.LocalDateTime.Date;
        FastingData a = new(), b = new();
        a.QadhaDays[ActivityLedger.Key(today.AddDays(5))] = FastingPolicy.StatusPlanned;
        a.QadhaDays[ActivityLedger.Key(today)] = FastingPolicy.StatusPlanned;
        b.QadhaDays[ActivityLedger.Key(today.AddDays(6))] = FastingPolicy.StatusPlanned;
        FastingPolicy.PlanByHand(b, today.AddDays(9));
        b.QadhaDays[ActivityLedger.Key(today)] = FastingPolicy.StatusDone;

        LinkFile File(LinkState state) => LinkFile.Parse(state.ToFile("x").ToText())!;
        LinkState one = new(), two = new();
        one.Join(LinkRecords.Fasting, WorshipLink.Flatten(a), [], true, Start);
        WorshipLink.DropOwnPlan(b, [], today);
        Assert.Equal(3, b.QadhaDays.Count);   // nobody else has a plan: it stays
        WorshipLink.DropOwnPlan(b, [File(one)], today);
        Assert.Equal(2, b.QadhaDays.Count);
        two.Join(LinkRecords.Fasting, WorshipLink.Flatten(b), [File(one)], true, Start.AddMinutes(1));
        foreach (var (key, value) in two.Merge([File(one)], WorshipLink.Usable, Start.AddMinutes(1))) WorshipLink.Set(b, key, value);
        foreach (var (key, value) in one.Merge([File(two)], WorshipLink.Usable, Start.AddMinutes(2))) WorshipLink.Set(a, key, value);
        Assert.Equal(WorshipLink.Flatten(a).OrderBy(x => x.Key), WorshipLink.Flatten(b).OrderBy(x => x.Key));
        Assert.Equal((3, FastingPolicy.StatusDone), (a.QadhaDays.Count, a.QadhaDays[ActivityLedger.Key(today)]));
    }

    [Fact]
    public void TicksNeedListsAndTheNextTaskHasOneId()
    {
        Assert.Equal(["tasks"], LinkGroups.Clean(["ticks", "tasks"]));
        Assert.Equal(["lists", "ticks"], LinkGroups.Clean(["ticks", "lists"]));
        Assert.Equal(["ticks"], new LinkState { Groups = ["ticks"] }.Clean().Groups);
        Assert.Equal(LinkRecords.NextTaskId("x"), LinkRecords.NextTaskId("x"));
        Assert.NotEqual(LinkRecords.NextTaskId("x"), LinkRecords.NextTaskId(LinkRecords.NextTaskId("x")));
        Assert.Equal(32, LinkRecords.NextTaskId("x").Length);
    }
}
