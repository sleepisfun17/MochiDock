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
    [InlineData("Water every other day", "Water", "daily/2")]
    [InlineData("Clean every 3 days 8:00", "Clean 8:00", "daily/3")]
    [InlineData("Clean every 1 day", "Clean", "daily")]
    [InlineData("Siram setiap 2 hari", "Siram", "daily/2")]
    [InlineData("Trash every 2 weeks", "Trash", "weekly/2:tue")]
    [InlineData("Trash every 2 weeks on Monday and Thursday 7:00", "Trash 7:00", "weekly/2:mon,thu")]
    [InlineData("Trash every other Friday", "Trash", "weekly/2:fri")]
    [InlineData("Rapat tiap 2 minggu hari senin jam 9", "Rapat jam 9", "weekly/2:mon")]
    [InlineData("Birthday Ana every 12 March", "Birthday Ana", "yearly:03-12")]
    [InlineData("Birthday Ana every year on March 12th", "Birthday Ana", "yearly:03-12")]
    [InlineData("Tax every year on the 15th of march 9:00", "Tax 9:00", "yearly:03-15")]
    [InlineData("Ulang tahun Ana setiap tahun tanggal 12 agustus", "Ulang tahun Ana", "yearly:08-12")]
    [InlineData("Insurance every year", "Insurance", "yearly:12-22")]
    [InlineData("Insurance every year 9am", "Insurance 9am", "yearly:12-22")]
    [InlineData("Gym every Monday until 30 June", "Gym", "weekly:mon;until=2027-06-30")]
    [InlineData("Gym every Monday 19:00 until 30 December", "Gym 19:00", "weekly:mon;until=2026-12-30")]
    [InlineData("Gym every Monday until June 30, 2028 19:00", "Gym 19:00", "weekly:mon;until=2028-06-30")]
    [InlineData("Medicine every day until 2027-01-05", "Medicine", "daily;until=2027-01-05")]
    [InlineData("Medicine every 2 days until end of January", "Medicine", "daily/2;until=2027-01-31")]
    [InlineData("Medicine every day until February 9:00", "Medicine 9:00", "daily;until=2027-02-28")]
    [InlineData("Les setiap senin sampai 5 mei", "Les", "weekly:mon;until=2027-05-05")]
    [InlineData("Study every day until 18:00", "Study until 18:00", "daily")]
    [InlineData("Study every day until 31 February", "Study until 31 February", "daily")]
    public void TheRepeatWordsAreTakenOut(string input, string rest, string rule)
    {
        var (text, parsed) = TaskRepeatInput.Extract(input, Now.Date);
        Assert.Equal(rest, text);
        Assert.Equal(rule, parsed?.ToString());
    }

    [Theory]
    [InlineData("Daily report")]
    [InlineData("Stretch every 30 min")]
    [InlineData("Clean every 0 days")]
    [InlineData("Check every other page")]
    [InlineData("Party every 31 February")]
    [InlineData("Work until 30 June")]
    [InlineData("Every Monday until 30 June")]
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
    [InlineData("daily/2")]
    [InlineData("weekly/2:mon")]
    [InlineData("weekly/3:mon,thu")]
    [InlineData("yearly:03-12")]
    [InlineData("yearly:02-29")]
    [InlineData("yearly:05-01")]
    [InlineData("daily;until=2026-01-05")]
    [InlineData("weekdays;until=2027-05-31")]
    [InlineData("weekly/2:tue,sun;until=2028-02-29")]
    [InlineData("monthly:3;until=2027-12-01")]
    [InlineData("yearly:12-31;until=2030-12-31")]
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
    [InlineData("yearly:02-30")]
    [InlineData("yearly:13-01")]
    [InlineData("daily/0")]
    [InlineData("daily/x")]
    [InlineData("monthly/2:5")]
    [InlineData("daily;until=")]
    [InlineData("daily;until=2027-02-30")]
    [InlineData("daily;count=3")]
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
    [InlineData("daily/3", "2026-12-21T09:00", false, "2026-12-24T09:00")]
    [InlineData("daily/3", "2026-12-14T09:00", false, "2026-12-23T09:00")]       // two missed, still every third day
    [InlineData("weekly/2:mon", "2026-12-21T19:00", false, "2027-01-04T19:00")]
    [InlineData("weekly/2:mon", "2026-11-30T19:00", false, "2026-12-28T19:00")]
    [InlineData("weekly/2:mon,thu", "2026-12-21T19:00", false, "2026-12-24T19:00")]
    [InlineData("weekly/2:mon,thu", "2026-12-24T19:00", false, "2027-01-04T19:00")]
    [InlineData("weekly/2:sun", "2026-12-20T00:00", true, "2027-01-03T00:00")]
    [InlineData("yearly:03-12", "2026-03-12T00:00", true, "2027-03-12T00:00")]
    [InlineData("yearly:02-29", "2026-02-28T00:00", true, "2027-02-28T00:00")]
    [InlineData("yearly:02-29", "2027-02-28T00:00", true, "2028-02-29T00:00")]
    [InlineData("daily;until=2026-12-23", "2026-12-22T09:00", false, "2026-12-23T09:00")]
    public void TheNextOneFollowsTheSchedule(string rule, string scheduled, bool allDay, string next) =>
        Assert.Equal(DateTime.Parse(next), new TaskRepeat(rule, DateTime.Parse(scheduled), allDay).Next(Now)!.Scheduled);

    [Fact]
    public void ARepeatStopsAtItsEndDate()
    {
        Assert.Null(new TaskRepeat("daily;until=2026-12-22", D(12, 22, 9), false).Next(Now));
        Assert.Null(new TaskRepeat("weekly:mon;until=2026-12-27", D(12, 21), true).Next(Now));
    }

    [Fact]
    public void LaterOnesAreMarkedInTheMonth()
    {
        string Days(string rule, DateTime scheduled, bool allDay = true) => string.Join(" ",
            new TaskRepeat(rule, scheduled, allDay).Upcoming(D(12, 1), D(1, 5, year: 2027), Now).Select(d => d.ToString("MMdd")));

        Assert.Equal("1228 0104", Days("weekly:mon", D(12, 21)));
        Assert.Equal("1228", Days("weekly:mon;until=2027-01-03", D(12, 21)));
        Assert.Equal("1228", Days("weekly/2:mon", D(12, 14)));
        Assert.Equal("1225 1228 1231 0103", Days("daily/3", D(12, 22)));
        Assert.Equal("", Days("daily", D(12, 22)));
        Assert.Equal("", Days("weekdays", D(12, 22)));
        Assert.Equal("", Days("yearly:12-25", D(12, 25)));       // the open one has its own mark
        Assert.Equal("", Days("unknown", D(12, 22)));
        Assert.Equal(D(12, 28, 19), new TaskRepeat("weekly:mon", D(12, 21, 19), false).Upcoming(D(12, 28), D(12, 29), Now).Single());
    }

    [Fact]
    public void ChangingOnlyTheEndDateKeepsTheSchedule()
    {
        var gym = new TaskRepeat("weekly/2:mon", D(12, 14, 19), false);
        ParsedRepeatingTask Edit(string text) => TaskRepeatInput.ParseEdit(text, Now, null, D(12, 22), D(12, 22, 19), false, gym);
        Assert.Equal(gym with { Rule = "weekly/2:mon;until=2027-06-30" }, Edit("Gym 19:00 every 2 weeks on Monday until 30 June").Repeat);
        Assert.Equal(gym, Edit("Gym 19:00 every 2 weeks on Monday").Repeat);
        Assert.Equal(new TaskRepeat("weekly:mon", D(12, 28, 19), false), Edit("Gym 19:00 every Monday").Repeat);
    }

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
        Assert.Equal(new[] { "daily", "weekdays", "weekly:tue", "weekly/2:tue", "monthly:22", "yearly:12-22" }, TaskRepeatInput.Choices(Now, null).Select(r => r.ToString()));
        Assert.Equal(7, TaskRepeatInput.Choices(Now, TaskRepeatRule.Weekly(DayOfWeek.Monday, DayOfWeek.Thursday)).Count);
        Assert.Equal(6, TaskRepeatInput.Choices(Now, TaskRepeatRule.Daily).Count);
        var card = ScheduleCards.ForTask(new ScheduleCardTask("Gym", D(12, 28, 19), false, false, "every Monday"), Now);
        Assert.Contains(card.Lines, l => l is { Label: "Repeats", Value: "Every Monday" });
    }
}
