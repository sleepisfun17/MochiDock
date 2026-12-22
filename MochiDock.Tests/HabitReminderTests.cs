using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Tests;

public class HabitReminderTests
{
    private static readonly DateTime Evening = new(2026, 12, 22, 20, 0, 0);

    [Fact]
    public void ItComesOnceADayFromTheChosenTimeUntilMidnight()
    {
        Assert.False(HabitReminder.IsTime("20:00", Evening.AddMinutes(-1), null));
        Assert.True(HabitReminder.IsTime("20:00", Evening, null));
        Assert.True(HabitReminder.IsTime("20:00", Evening.AddHours(3.9), "2026-12-21"));
        Assert.False(HabitReminder.IsTime("20:00", Evening.AddHours(1), "2026-12-22"));
        Assert.False(HabitReminder.IsTime("20:00", Evening.AddHours(4), "2026-12-21"));   // the next day has its own evening
        Assert.False(HabitReminder.IsTime("later", Evening, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Not ticked yet: Read", "Read")]
    [InlineData("Not ticked yet: Read, Walk", "Read", "Walk")]
    [InlineData("Not ticked yet: Read and 2 more", "Read", "Walk", "Stretch")]
    [InlineData("Not ticked yet: Write one page of the b…", "Write one page of the book every day")]
    public void TheNoticeNamesWhatIsOpen(string? expected, params string[] open) => Assert.Equal(expected, HabitReminder.Text(open));

    [Fact]
    public void ItIsOffByDefaultAndADamagedTimeFallsBack()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"HabitReminderTime\":\"evening\"}")!;
        settings.Normalize();
        Assert.False(settings.EnableHabitReminder);
        Assert.Equal(HabitReminder.DefaultTime, settings.HabitReminderTime);
    }

    [Fact]
    public void TheDayItWasShownIsSavedWithTheActivity()
    {
        string json = System.Text.Json.JsonSerializer.Serialize(new ActivityLedger { HabitNoticeShownOn = "2026-12-22" });
        Assert.Equal("2026-12-22", System.Text.Json.JsonSerializer.Deserialize<ActivityLedger>(json)!.HabitNoticeShownOn);
    }
}
