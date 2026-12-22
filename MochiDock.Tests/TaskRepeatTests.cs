using System.Text.Json;
using MochiDock.Core;

public class TaskRepeatTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0);   // a Tuesday

    [Theory]
    [InlineData("Medicine every day", "Medicine", "daily")]
    [InlineData("Standup every weekday 9:30", "Standup 9:30", "weekdays")]
    [InlineData("Standup weekdays", "Standup", "weekdays")]
    [InlineData("Gym every Monday 19:00", "Gym 19:00", "weekly:mon")]
    [InlineData("Gym every mon, wed and fri", "Gym", "weekly:mon,wed,fri")]
    [InlineData("Trash every thurs & tues", "Trash", "weekly:tue,thu")]
    [InlineData("Review every week", "Review", "weekly:tue")]
    [InlineData("Pay rent every month on the 25th", "Pay rent", "monthly:25")]
    [InlineData("Pay rent every 25th at 9am", "Pay rent at 9am", "monthly:25")]
    [InlineData("Pay rent every 1st of the month", "Pay rent", "monthly:1")]
    [InlineData("Backup every month", "Backup", "monthly:22")]
    [InlineData("Backup every month 10:00", "Backup 10:00", "monthly:22")]
    [InlineData("Backup every month 9am", "Backup 9am", "monthly:22")]
    [InlineData("Minum obat setiap hari jam 8", "Minum obat jam 8", "daily")]
    [InlineData("Rapat setiap hari kerja", "Rapat", "weekdays")]
    [InlineData("Olahraga tiap hari Senin", "Olahraga", "weekly:mon")]
    [InlineData("Olahraga setiap senin dan kamis", "Olahraga", "weekly:mon,thu")]
    [InlineData("Telepon rumah setiap minggu", "Telepon rumah", "weekly:tue")]
    [InlineData("Telepon rumah setiap hari minggu", "Telepon rumah", "weekly:sun")]
    [InlineData("Bayar kos setiap bulan tanggal 5", "Bayar kos", "monthly:5")]
    [InlineData("every day water the plants", "water the plants", "daily")]
    public void TheRepeatWordsAreTakenOut(string input, string rest, string rule)
    {
        var (text, parsed) = TaskRepeatInput.Extract(input, Now.Date);
        Assert.Equal(rest, text);
        Assert.Equal(rule, parsed?.ToString());
    }

    [Theory]
    [InlineData("Daily report")]
    [InlineData("Stretch every 30 min")]
    [InlineData("Water every other day")]
    [InlineData("Clean every 2 days")]
    [InlineData("Everyday carry list")]
    [InlineData("Read every monograph")]
    [InlineData("Email everyone on Monday")]
    [InlineData("Every Monday")]
    [InlineData("Pay every month on the 45th")]
    [InlineData("")]
    public void OtherTextDoesNotRepeat(string input) => Assert.Equal((input, null), TaskRepeatInput.Extract(input, Now.Date));

    [Theory]
    [InlineData("daily")]
    [InlineData("weekdays")]
    [InlineData("weekly:mon")]
    [InlineData("weekly:tue,sat,sun")]
    [InlineData("monthly:1")]
    [InlineData("monthly:22")]
    [InlineData("monthly:13")]
    [InlineData("monthly:31")]
    public void EveryRuleSurvivesSavingAndTheEditBox(string saved)
    {
        var rule = TaskRepeatRule.Parse(saved)!;
        Assert.Equal(saved, rule.ToString());
        Assert.Equal(("Task", rule), TaskRepeatInput.Extract("Task " + rule.Text, Now.Date));
        var repeat = new TaskRepeat(saved, Now, false);
        Assert.Equal(repeat, JsonSerializer.Deserialize<TaskRepeat>(JsonSerializer.Serialize(repeat)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("yearly:12")]
    [InlineData("weekly")]
    [InlineData("weekly:")]
    [InlineData("weekly:mon,foo")]
    [InlineData("monthly:0")]
    [InlineData("monthly:32")]
    [InlineData("monthly:-1")]
    public void UnknownSavedRulesDoNotRepeat(string? saved) => Assert.Null(TaskRepeatRule.Parse(saved));

    static DateTime D(int month, int day, int hour = 0, int minute = 0, int year = 2026) => new(year, month, day, hour, minute, 0);

    [Fact]
    public void ANewTaskStartsOnItsFirstMatchingDay()
    {
        ParsedRepeatingTask New(string text, DateTime? day = null) => TaskRepeatInput.ParseNew(text, Now, null, day ?? Now.Date);

        Assert.Equal(("Gym", D(12, 28, 19), false), Shape(New("Gym every Monday 19:00")));
        Assert.Equal(("Gym", D(12, 22, 19), false), Shape(New("Gym every Tuesday 19:00")));
        Assert.Equal(("Gym", D(12, 29, 9), false), Shape(New("Gym every Tuesday 9:00")));      // today's 9:00 has passed
        Assert.Equal(("Gym", D(12, 29, 9), false), Shape(New("Gym every week 9:00")));
        Assert.Equal(("Medicine", D(12, 22), true), Shape(New("Medicine every day")));
        Assert.Equal(("Medicine", D(12, 23, 8), false), Shape(New("Medicine every day 08:00")));
        Assert.Equal(("Pay rent", D(12, 25), true), Shape(New("Pay rent every 25th")));
        Assert.Equal(("Report", D(12, 28), true), Shape(New("Report every weekday", D(12, 26))));   // a Saturday is selected

        var one = New("Call Budi");
        Assert.Null(one.Repeat);
        Assert.Null(one.DueTime);
    }

    static (string, DateTime?, bool) Shape(ParsedRepeatingTask t)
    {
        Assert.Equal((t.DueTime, t.AllDay), (t.Repeat!.Scheduled, t.Repeat.AllDay));
        return (t.Title, t.DueTime, t.AllDay);
    }

    [Theory]
    [InlineData("daily", "2026-12-22T09:00", false, "2026-12-23T09:00")]
    [InlineData("daily", "2026-12-18T09:00", false, "2026-12-23T09:00")]     // four missed days come back once
    [InlineData("daily", "2026-12-18T18:00", false, "2026-12-22T18:00")]     // today's is still ahead
    [InlineData("daily", "2026-12-18T00:00", true, "2026-12-23T00:00")]
    [InlineData("daily", "2026-12-25T09:00", false, "2026-12-26T09:00")]     // ticked early
    [InlineData("weekdays", "2026-12-25T00:00", true, "2026-12-28T00:00")]
    [InlineData("weekly:mon", "2026-12-21T19:00", false, "2026-12-28T19:00")]
    [InlineData("weekly:mon,thu", "2026-12-21T19:00", false, "2026-12-24T19:00")]
    [InlineData("monthly:25", "2026-11-25T00:00", true, "2026-12-25T00:00")]
    [InlineData("monthly:31", "2027-01-31T00:00", true, "2027-02-28T00:00")]
    [InlineData("monthly:31", "2027-02-28T00:00", true, "2027-03-31T00:00")]
    public void TheNextOneFollowsTheSchedule(string rule, string scheduled, bool allDay, string next) =>
        Assert.Equal(DateTime.Parse(next), new TaskRepeat(rule, DateTime.Parse(scheduled), allDay).Next(Now)!.Scheduled);

    [Fact]
    public void EditingKeepsOrChangesTheSchedule()
    {
        var gym = new TaskRepeat("weekly:tue", D(12, 22, 19), false);
        ParsedRepeatingTask Edit(string text, DateTime day, DateTime? due = null) =>
            TaskRepeatInput.ParseEdit(text, Now, null, day, due ?? D(12, 22, 19), false, gym);

        // A new title changes nothing else.
        Assert.Equal(new ParsedRepeatingTask("Swim", D(12, 22, 19), false, gym), Edit("Swim 19:00 every Tuesday", D(12, 22)));
        // Saving a snoozed one, seconds and all, keeps the usual time for the later ones.
        Assert.Equal(gym, Edit("Gym 19:30 every Tuesday", D(12, 22), D(12, 22, 19, 30).AddSeconds(42)).Repeat);
        // Moving it to another day moves this one only.
        var moved = Edit("Gym 19:00 every Tuesday", D(12, 23));
        Assert.Equal((D(12, 23, 19), gym), (moved.DueTime!.Value, moved.Repeat));
        // A new time stays for the later ones.
        Assert.Equal(D(12, 22, 20), Edit("Gym 20:00 every Tuesday", D(12, 22)).Repeat!.Scheduled);
        Assert.Equal(new TaskRepeat("weekly:tue", D(12, 22), true), Edit("Gym every Tuesday", D(12, 22)).Repeat);
        // New words start again, no words stop it.
        Assert.Equal(new TaskRepeat("weekly:fri", D(12, 25, 19), false), Edit("Gym 19:00 every Friday", D(12, 22)).Repeat);
        Assert.Equal(new ParsedRepeatingTask("Gym", D(12, 22, 19), false, null), Edit("Gym 19:00", D(12, 22)));
    }

    [Fact]
    public void TheEditBoxAndMenuShowTheRule()
    {
        Assert.Equal("Pay rent 09:00 every month on the 25th",
            TaskRepeatInput.FormatForEdit("Pay rent", D(12, 25, 9), false, new TaskRepeat("monthly:25", D(12, 25, 9), false)));
        Assert.Equal("Pay rent", TaskRepeatInput.FormatForEdit("Pay rent", null, false, null));
        Assert.Equal(new[] { "daily", "weekdays", "weekly:tue", "monthly:22" }, TaskRepeatInput.Choices(Now, null).Select(r => r.ToString()));
        Assert.Equal(5, TaskRepeatInput.Choices(Now, TaskRepeatRule.Weekly(DayOfWeek.Monday, DayOfWeek.Thursday)).Count);
        Assert.Equal(4, TaskRepeatInput.Choices(Now, TaskRepeatRule.Daily).Count);
        var card = ScheduleCards.ForTask(new ScheduleCardTask("Gym", D(12, 28, 19), false, false, "every Monday"), Now);
        Assert.Contains(card.Lines, l => l is { Label: "Repeats", Value: "Every Monday" });
    }
}
