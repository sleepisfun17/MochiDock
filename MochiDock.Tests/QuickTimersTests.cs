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
        Assert.Equal((212, 250, 288, 326), (QuickTimers.CardHeight(0), QuickTimers.CardHeight(1), QuickTimers.CardHeight(3), QuickTimers.CardHeight(6)));
    }

    [Fact]
    public void AMinuteMoreAndRestart()
    {
        var running = new QuickTimer { EndsAt = Now.AddSeconds(30), Seconds = 240 };
        QuickTimers.AddMinute(running, Now);
        Assert.Equal(Now.AddSeconds(90), running.EndsAt);
        QuickTimers.Restart(running, Now);
        Assert.Equal(Now.AddSeconds(240), running.EndsAt);

        var ended = new QuickTimer { EndsAt = Now.AddMinutes(-20), Told = true };
        QuickTimers.Restart(ended, Now);   // its length is not known (an older file)
        Assert.True(ended.Told);
        QuickTimers.AddMinute(ended, Now);
        Assert.Equal(Now.AddMinutes(1), ended.EndsAt);
        Assert.False(ended.Told);          // it ends again, and is told again
    }

    [Fact]
    public void TheMostUsedTimersGetAButton()
    {
        List<TimerUse> uses = [];
        void Use(string name, int minutes, int times, int at)
        {
            for (int i = 0; i < times; i++) uses = QuickTimers.CountUse(uses, name, TimeSpan.FromMinutes(minutes), Now.AddMinutes(at));
        }
        Use("Tea", 4, 3, 0); Use("tea", 4, 1, 1); Use("Eggs", 7, 1, 2); Use("25 min timer", 25, 2, 3); Use("Pasta", 9, 1, 4);
        Assert.Equal(["Tea 4 min", "25 min", "Pasta 9 min"], QuickTimers.Presets(uses).Select(QuickTimers.PresetText));

        for (int i = 0; i < 40; i++) Use("Timer " + i, 5, 1, 10 + i);
        Assert.Equal(QuickTimers.MaxRemembered, uses.Count);
        Assert.Contains(uses, u => u.Name == "Timer 39");
        Assert.Equal(4, QuickTimers.Presets(uses)[0].Count);
        Assert.Empty(QuickTimers.Presets([new TimerUse(), new TimerUse { Name = "x", Seconds = -1 }, null!]));
    }
}
