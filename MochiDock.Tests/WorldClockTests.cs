using System.Text.Json;
using MochiDock.Core;

public class WorldClockTests
{
    static readonly TimeZoneInfo Tokyo = Zone("Asia/Tokyo"), NewYork = Zone("America/New_York");
    static readonly DateTimeOffset Now = new(2026, 12, 29, 7, 15, 0, TimeSpan.FromHours(9));   // a Tuesday

    static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);
    static List<WorldClockCity> Cities(params string[] names) => names.Select(n => new WorldClockCity { City = n }).ToList();

    [Fact]
    public void ShowsEveryCityBesideTheUsersDay()
    {
        var day = WorldClock.Build(Now, Now, Tokyo, Cities("Jakarta", "London", "New York"));
        Assert.Equal([("You", "Tue", "07:15"), ("Jakarta", "Tue, −2 h", "05:15"), ("London", "Mon, −9 h", "22:15"), ("New York", "Mon, −14 h", "17:15")],
            day.Rows.Select(r => (r.Name, r.Detail, r.Time)));
        Assert.Equal((new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.FromHours(9)), TimeSpan.FromHours(24)), (day.Start, day.Length));
        Assert.Equal("Everyone awake 21:00–23:00 your time", day.Shared);
        Assert.Equal("London, Monday 22:15, 9 hours behind", day.Rows[2].Spoken);
        Assert.Null(day.Rows[0].Midnight);
        Assert.Equal(9 / 24d, day.Rows[2].Midnight!.Value, 6);
    }

    [Fact]
    public void TheHoursAreNightDayAndWork()
    {
        var hours = WorldClock.Build(Now, Now, Tokyo, []).Rows[0].Hours;
        Assert.Equal(24, hours.Count);
        Assert.Equal((7, 7), (hours.TakeWhile(h => h == WorldClockHour.Asleep).Count(), hours.Count(h => h == WorldClockHour.Awake)));
        Assert.All(Enumerable.Range(9, 9), h => Assert.Equal(WorldClockHour.Work, hours[h]));
        // Saturday and Sunday are not for work.
        var saturday = new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.FromHours(9));
        Assert.DoesNotContain(WorldClockHour.Work, WorldClock.Build(saturday, saturday, Tokyo, []).Rows[0].Hours);
        // It is still Friday afternoon in New York when Saturday starts in Tokyo.
        Assert.Equal(WorldClockHour.Work, WorldClock.Build(saturday, saturday, Tokyo, Cities("New York")).Rows[1].Hours[0]);
    }

    [Theory]
    [InlineData("Mumbai", "Tue, −3.5 h", "03:45")]
    [InlineData("Seoul", "Tue, same time", "07:15")]
    [InlineData("Auckland", "Tue, +4 h", "11:15")]     // summer time there
    public void SaysHowFarAway(string city, string detail, string time)
    {
        var row = WorldClock.Build(Now, Now, Tokyo, Cities(city)).Rows[1];
        Assert.Equal((detail, time), (row.Detail, row.Time));
    }

    [Theory]
    [InlineData(3, 14, 23)]     // the clocks go forward
    [InlineData(11, 7, 25)]     // and back
    [InlineData(6, 1, 24)]
    public void ADayWithAClockChangeIsShorterOrLonger(int month, int date, int hours)
    {
        var noon = new DateTimeOffset(2027, month, date, 17, 0, 0, TimeSpan.Zero);
        var day = WorldClock.Build(noon, noon, NewYork, Cities("London"));
        Assert.Equal(TimeSpan.FromHours(hours), day.Length);
        Assert.All(day.Rows, r => Assert.Equal(hours, r.Hours.Count));
        Assert.Equal(23, TimeZoneInfo.ConvertTime(day.At(1), NewYork).Hour);
    }

    [Fact]
    public void SaysWhenThereIsNoSharedHourAndWhenThereAreTwo()
    {
        Assert.Equal("No hour when everyone is awake", WorldClock.Build(Now, Now, Tokyo, Cities("New York", "London", "Los Angeles", "Mumbai")).Shared);
        Assert.Equal("Everyone awake 07:00–13:00 and 21:00–23:00 your time", WorldClock.Build(Now, Now, Tokyo, Cities("New York")).Shared);
        Assert.Equal("", WorldClock.Build(Now, Now, Tokyo, []).Shared);
    }

    [Fact]
    public void LooksAheadInQuartersOfAnHourWithinTheDay()
    {
        var day = WorldClock.Build(Now, Now, Tokyo, []);
        string Clock(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Tokyo).ToString("dd HH:mm");
        Assert.Equal(["29 00:00", "29 12:00", "29 21:30", "29 23:45"], new[] { -1, 0.5, 21.45 / 24, 2 }.Select(p => Clock(day.At(p))));
        Assert.Equal(["29 07:30", "29 07:00"], new[] { 1, -1 }.Select(d => Clock(day.Next(Now, d))));
        var off = Now.AddMinutes(4);
        Assert.Equal(["29 07:30", "29 07:15"], new[] { 1, -1 }.Select(d => Clock(day.Next(off, d))));
        Assert.Equal(["29 23:45", "29 00:00"], new[] { (1.0, 1), (0, -1) }.Select(x => Clock(day.Next(day.At(x.Item1), x.Item2))));
        Assert.True(day.Contains(day.At(1)));
        Assert.False(day.Contains(day.Start + day.Length));
    }

    [Fact]
    public void CleansASavedList()
    {
        var read = JsonSerializer.Deserialize<List<WorldClockCity?>>("""[{"City":"jakarta","Label":"  Mom\n "},null,{"City":"Atlantis"},{"City":"Jakarta"},{"City":null,"Label":null},{"City":"London","Label":"London"}]""");
        Assert.Equal([("Jakarta", "Mom"), ("London", "")], WorldClock.Clean(read).Select(c => (c.City, c.Label)));
        Assert.Empty(WorldClock.Clean(null));
        Assert.Equal(WorldClock.MaxCities, WorldClock.Clean(SecondClock.Cities.Select(c => new WorldClockCity { City = c })).Count);
        Assert.Equal(WorldClock.MaxLabel, WorldClock.Rename(Cities("Rome"), "Rome", new string('x', 99))[0].Label.Length);
    }

    [Fact]
    public void AddsMovesRenamesAndRemoves()
    {
        var list = WorldClock.Add(WorldClock.Add(Cities("Jakarta"), "London"), "London");
        Assert.Equal(["Jakarta", "London"], list.Select(c => c.City));
        Assert.Equal(["London", "Jakarta"], WorldClock.Move(list, "London", -1).Select(c => c.City));
        Assert.Equal(["Jakarta", "London"], WorldClock.Move(list, "London", 1).Select(c => c.City));
        Assert.Equal("Mom", WorldClock.Rename(list, "Jakarta", "Mom")[0].Name);
        Assert.Equal("Jakarta", WorldClock.Rename(WorldClock.Rename(list, "Jakarta", "Mom"), "Jakarta", "")[0].Name);
        Assert.Equal(["London"], WorldClock.Remove(list, "Jakarta").Select(c => c.City));
    }

    [Theory]
    [InlineData("jak", "Jakarta")]
    [InlineData("indonesia", "Bali,Jakarta,Jayapura,Makassar")]
    [InlineData("uk", "London")]
    [InlineData("york", "New York")]
    [InlineData("atlantis", "")]
    [InlineData(" ", "")]
    public void FindsACityByItsNameOrCountry(string text, string found) => Assert.Equal(found, string.Join(",", WorldClock.Find(text, [])));

    [Fact]
    public void ACityThatIsChosenIsNotFoundAgain()
    {
        Assert.DoesNotContain("Jakarta", WorldClock.Find("indonesia", Cities("Jakarta")));
        Assert.All(SecondClock.Cities.Where(c => c != "UTC"), c => Assert.NotEqual("", SecondClock.CountryOf(c)));
        Assert.All(SecondClock.Cities, c => Assert.NotNull(SecondClock.ZoneOf(c)));
    }
}
