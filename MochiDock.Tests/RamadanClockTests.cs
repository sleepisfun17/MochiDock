using MochiDock.Core;

public class RamadanClockTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(9), "t", "t");
    static DateTimeOffset T(int day, int hour, int minute = 0) => new(2027, 2, day, hour, minute, 0, TimeSpan.FromHours(9));

    static RamadanCountdown? At(DateTimeOffset now, bool today = true, bool tomorrow = true) =>
        RamadanClock.Next(now, today, tomorrow, T(10, 5, 2), T(10, 17, 20), T(11, 5, 1));

    [Fact]
    public void CountsToImsakThenIftarThenTomorrowsImsak()
    {
        Assert.Equal("Imsak in 32m · 05:02", At(T(10, 4, 30))!.Value.Line(Zone));
        Assert.Equal("Iftar in 12h 18m · 17:20", At(T(10, 5, 2))!.Value.Line(Zone));
        Assert.Equal("Iftar in 1m · 17:20", At(T(10, 17, 19))!.Value.Line(Zone));
        Assert.Equal("Imsak in 11h 41m · 05:01", At(T(10, 17, 20))!.Value.Line(Zone));
    }

    [Fact]
    public void TheEveningsAroundRamadanAreRight()
    {
        // The day before the first fast: nothing by day, its imsak from Maghrib on.
        Assert.Null(At(T(10, 4), today: false));
        Assert.Null(At(T(10, 12), today: false));
        Assert.Equal(RamadanMoment.Imsak, At(T(10, 20), today: false)!.Value.Kind);
        // The last day: iftar, then nothing.
        Assert.Equal(RamadanMoment.Iftar, At(T(10, 12), tomorrow: false)!.Value.Kind);
        Assert.Null(At(T(10, 20), tomorrow: false));
        Assert.Null(At(T(10, 12), false, false));
        Assert.Null(RamadanClock.Next(T(10, 20), true, true, T(10, 5), T(10, 17), null));
    }

    [Fact]
    public void TheBadgeTakesOnlyTheLastHalfHour()
    {
        Assert.Null(At(T(10, 16, 49))!.Value.Badge);
        Assert.Equal("Iftar 30m", At(T(10, 16, 50))!.Value.Badge);
        Assert.Equal("Imsak 2m", At(T(10, 5, 0))!.Value.Badge);
    }

    [Fact]
    public void TheReminderComesOncePerImsak()
    {
        Assert.False(RamadanClock.ReminderDue(At(T(10, 4, 31)), 30, null));
        Assert.True(RamadanClock.ReminderDue(At(T(10, 4, 32)), 30, null));
        Assert.True(RamadanClock.ReminderDue(At(T(10, 4, 50)), 30, null));          // the PC woke up late
        Assert.False(RamadanClock.ReminderDue(At(T(10, 4, 33)), 30, T(10, 5, 1)));  // already said, the time moved a minute
        Assert.True(RamadanClock.ReminderDue(At(T(10, 4, 33)), 30, T(9, 5, 3)));
        Assert.False(RamadanClock.ReminderDue(At(T(10, 4, 33)), 0, null));
        Assert.False(RamadanClock.ReminderDue(At(T(10, 17, 10)), 30, null));        // iftar has no reminder of its own
        Assert.False(RamadanClock.ReminderDue(null, 30, null));
    }

    [Theory]
    [InlineData(30, 30)]
    [InlineData(-5, 0)]
    [InlineData(37, 0)]
    public void OddSavedMinutesTurnTheReminderOff(int saved, int used) => Assert.Equal(used, RamadanClock.NormalizeReminder(saved));
}
