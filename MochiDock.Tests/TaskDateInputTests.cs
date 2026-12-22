using MochiDock.Core;

public class TaskDateInputTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0);   // a Tuesday

    [Theory]
    [InlineData("Dentist tomorrow 10:00", "Dentist 10:00", "2026-12-23")]
    [InlineData("Tomorrow call Budi", "call Budi", "2026-12-23")]
    [InlineData("Slides for tomorrow", "Slides", "2026-12-23")]
    [InlineData("Party day after tomorrow", "Party", "2026-12-24")]
    [InlineData("Rapat besok jam 9", "Rapat jam 9", "2026-12-23")]
    [InlineData("Belanja lusa", "Belanja", "2026-12-24")]
    [InlineData("Bayar hari ini", "Bayar", "2026-12-22")]
    [InlineData("Dentist Friday 10:00", "Dentist 10:00", "2026-12-25")]
    [InlineData("Dentist 10:00 friday", "Dentist 10:00", "2026-12-25")]
    [InlineData("Report by Friday", "Report", "2026-12-25")]
    [InlineData("Report on fri please", "Report please", "2026-12-25")]
    [InlineData("Gym Tuesday", "Gym", "2026-12-29")]                 // today is Tuesday
    [InlineData("Gym next Friday", "Gym", "2027-01-01")]
    [InlineData("Dentist 28 Dec 10:00", "Dentist 10:00", "2026-12-28")]
    [InlineData("Gym next mon 7am", "Gym 7am", "2026-12-28")]
    [InlineData("Rapat Jumat depan", "Rapat", "2027-01-01")]
    [InlineData("Rapat hari jumat jam 9", "Rapat jam 9", "2026-12-25")]
    [InlineData("Arisan hari minggu", "Arisan", "2026-12-27")]
    [InlineData("Arisan hari minggu depan", "Arisan", "2027-01-03")]
    [InlineData("Arisan minggu depan", "Arisan", "2026-12-29")]
    [InlineData("Review next week", "Review", "2026-12-29")]
    [InlineData("Rent next month", "Rent", "2027-01-22")]
    [InlineData("Trip 5 January", "Trip", "2027-01-05")]
    [InlineData("Trip Dec 24 8:00", "Trip 8:00", "2026-12-24")]
    [InlineData("Trip 5 Jan 2028", "Trip", "2028-01-05")]
    [InlineData("Trip 2027-02-03", "Trip", "2027-02-03")]
    [InlineData("Ujian tanggal 5 februari", "Ujian", "2027-02-05")]
    [InlineData("Follow up in 3 days", "Follow up", "2026-12-25")]
    [InlineData("Follow up in 2 weeks", "Follow up", "2027-01-05")]
    [InlineData("Cek 3 hari lagi", "Cek", "2026-12-25")]
    [InlineData("Pay on the 25th", "Pay", "2026-12-25")]
    [InlineData("Pay on the 5th", "Pay", "2027-01-05")]
    [InlineData("Bayar tgl 31", "Bayar", "2026-12-31")]
    public void TheDayIsTakenOut(string input, string text, string day) =>
        Assert.Equal((text, DateTime.Parse(day)), TaskDateInput.Extract(input, Now));

    [Theory]
    [InlineData("Friday report")]
    [InlineData("Prepare tomorrow's meeting")]
    [InlineData("Watch \"Tomorrow\" film")]
    [InlineData("Buy sun cream")]
    [InlineData("Sat nav update")]
    [InlineData("Work until 30 June")]
    [InlineData("Work until Friday")]
    [InlineData("Read 5 pages")]
    [InlineData("Order 12 mars bars")]
    [InlineData("March 12:00")]
    [InlineData("Trip 31 February")]
    [InlineData("Tomorrow")]
    [InlineData("Stretch in 30 min")]
    [InlineData("")]
    public void OtherWordsStayInTheTitle(string input) => Assert.Equal((input, null), TaskDateInput.Extract(input, Now));

    static (string, DateTime?, bool, string?) New(string text, int selected = 22)
    {
        var t = TaskRepeatInput.ParseNew(text, Now, null, new DateTime(2026, 12, selected));
        return (t.Title, t.DueTime, t.AllDay, t.Repeat?.Rule);
    }

    [Fact]
    public void ANamedDayWinsOverTheSelectedOne()
    {
        Assert.Equal(("Dentist", new DateTime(2026, 12, 23, 10, 0, 0), false, null), New("Dentist tomorrow 10:00", 30));
        Assert.Equal(("Dentist", new DateTime(2026, 12, 23, 8, 0, 0), false, null), New("Dentist tomorrow 8am"));
        Assert.Equal(("Dentist", new DateTime(2026, 12, 25), true, null), New("Dentist Friday"));
        Assert.Equal(("Call", new DateTime(2026, 12, 22), true, null), New("Call today"));
        Assert.Equal(("Call", new DateTime(2026, 12, 22, 9, 0, 0), false, null), New("Call today 9:00"));   // passed, but today was said
        Assert.Equal(("Call", new DateTime(2026, 12, 30), true, null), New("Call", 30));
    }

    [Fact]
    public void ANamedDayStartsARepeat()
    {
        Assert.Equal(("Trash", new DateTime(2026, 12, 25), true, "weekly/2:fri"), New("Trash every 2 weeks from Friday"));
        Assert.Equal(("Gym", new DateTime(2027, 1, 11, 19, 0, 0), false, "weekly:mon"), New("Gym every Monday 19:00 from 5 January"));
        Assert.Equal(("Gym", new DateTime(2027, 1, 11), true, "weekly:mon;until=2027-06-30"), New("Gym every Monday from 5 January until 30 June"));
        Assert.Equal(("Medicine", new DateTime(2026, 12, 23), true, "daily"), New("Medicine every day starting tomorrow"));
    }

    [Fact]
    public void EditingMovesATaskByItsText()
    {
        var due = new DateTime(2026, 12, 22, 15, 0, 0);
        ParsedRepeatingTask Edit(string text, string title, TaskRepeat? repeat = null) =>
            TaskRepeatInput.ParseEdit(text, Now, null, due.Date, due, false, repeat, title);
        Assert.Equal(("Dentist", new DateTime(2026, 12, 25, 15, 0, 0)), Shape(Edit("Dentist 15:00 Friday", "Dentist")));
        Assert.Equal(("Pizza Friday", due), Shape(Edit("Pizza Friday 15:00", "Pizza Friday")));   // was in the title before
        var gym = new TaskRepeat("weekly:tue", due, false);
        var moved = Edit("Gym 15:00 every Tuesday tomorrow", "Gym", gym);
        Assert.Equal((due.AddDays(1), gym), (moved.DueTime!.Value, moved.Repeat));
    }

    static (string, DateTime?) Shape(ParsedRepeatingTask t) => (t.Title, t.DueTime);

    [Fact]
    public void ThePreviewSaysWhatWillBeAdded()
    {
        string Preview(string text, int selected = 22) => TaskRepeatInput.Preview(text, Now, new DateTime(2026, 12, selected));
        Assert.Equal("Dentist · Tomorrow 10:00", Preview("Dentist tomorrow 10:00"));
        Assert.Equal("Medicine · Today · every day", Preview("Medicine every day"));
        Assert.Equal($"Trip · Tue {DateDisplay.Short(new DateTime(2027, 1, 5))} 2027", Preview("Trip 5 January"));
        Assert.Equal("Call · Tomorrow", Preview("Call", 23));
        Assert.Equal("", Preview("Call"));
        Assert.Equal("", Preview(" "));
    }
}
