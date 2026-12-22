using MochiDock.Core;

namespace MochiDock.Tests;

public class QuickTimersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("tea 4 min", "Tea", 240)]
    [InlineData("tea 4min", "Tea", 240)]
    [InlineData("4m green tea", "Green tea", 240)]
    [InlineData("laundry 1h 30m", "Laundry", 5400)]
    [InlineData("laundry 1.5 hours", "Laundry", 5400)]
    [InlineData("pasta for 9", "Pasta", 540)]
    [InlineData("eggs in 90 sec", "Eggs", 90)]
    [InlineData("room 2 10 min", "Room 2", 600)]
    [InlineData("25", "25 min timer", 1500)]
    [InlineData("1 h 5 min", "1 h 5 min timer", 3900)]
    [InlineData("24h", "24 h timer", 86400)]
    public void ReadsANameAndALength(string text, string name, int seconds)
    {
        var parsed = QuickTimers.Parse(text);
        Assert.Equal((name, TimeSpan.FromSeconds(seconds)), parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("tea")]
    [InlineData("tea 0 min")]
    [InlineData("tea 25h")]
    [InlineData("tea 99999999999999999999 min")]
    [InlineData("room b12")]
    public void RefusesTextWithoutAUsableLength(string? text) => Assert.Null(QuickTimers.Parse(text));

    [Fact]
    public void ShowsTheTimeLeftAndTheEnd()
    {
        string Left(double seconds) => QuickTimers.TimeText(new QuickTimer { EndsAt = Now.AddSeconds(seconds) }, Now, TimeZoneInfo.Utc);
        Assert.Equal("4:00", Left(239.4));
        Assert.Equal("0:01", Left(0.2));
        Assert.Equal("1:05:09", Left(3909));
        Assert.Equal("Done 13:55", Left(-300));

        var tea = new QuickTimer { Name = "Tea", EndsAt = Now.AddSeconds(-2) };
        var eggs = new QuickTimer { Name = "Eggs", EndsAt = Now.AddMinutes(-10) };
        Assert.Equal("Tea is done", QuickTimers.EndText([tea], Now, TimeZoneInfo.Utc));
        Assert.Equal("Eggs finished at 13:50", QuickTimers.EndText([eggs], Now, TimeZoneInfo.Utc));
        Assert.Equal("Tea, Eggs are done", QuickTimers.EndText([tea, eggs], Now, TimeZoneInfo.Utc));
        Assert.Equal((212, 250, 250, 288), (QuickTimers.CardHeight(0), QuickTimers.CardHeight(1), QuickTimers.CardHeight(3), QuickTimers.CardHeight(6)));
    }
}
