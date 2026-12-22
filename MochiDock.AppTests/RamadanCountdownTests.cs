using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.AppTests;

public class RamadanCountdownTests
{
    // Ramadan 1448 begins on 8 February 2027 in the Umm al-Qura calendar.
    private static readonly DateTime FirstDay = FastingPolicy.FindNextRamadanStart(new DateTime(2027, 1, 1));

    private static RamadanCountdown? At(DateTime date, int utcHour, int utcMinute = 0, TimeSpan? imsak = null, int offset = 0)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time");
        var schedule = new PrayerSchedule { TimeZoneId = zone.Id, Date = date, TomorrowFajr = PrayerTime.At(date.AddDays(1).AddHours(5), zone) };
        schedule.Imsak.Time = imsak ?? new TimeSpan(4, 50, 0);
        schedule.Fajr.Time = new TimeSpan(5, 0, 0);
        schedule.Maghrib.Time = new TimeSpan(17, 20, 0);
        schedule.NowUtc = new DateTimeOffset(date.AddHours(utcHour - 9).AddMinutes(utcMinute), TimeSpan.Zero);
        return schedule.RamadanCountdown(d => FastingPolicy.IsRamadan(d, offset));
    }

    [Fact]
    public void FollowsThePrayerPlaceAndTheRamadanDates()
    {
        Assert.Equal(new DateTime(2027, 2, 8), FirstDay);
        Assert.Null(At(FirstDay.AddDays(-1), 12));
        var first = At(FirstDay.AddDays(-1), 20)!.Value;
        Assert.Equal((RamadanMoment.Imsak, new TimeSpan(8, 50, 0)), (first.Kind, first.Remaining));
        var iftar = At(FirstDay, 12)!.Value;
        Assert.Equal((RamadanMoment.Iftar, new TimeSpan(5, 20, 0)), (iftar.Kind, iftar.Remaining));
        Assert.Null(At(FirstDay, 12, offset: 1));   // the community starts a day later
    }

    [Fact]
    public void WithoutATimeZoneThereIsNoCountdown() =>
        Assert.Null(new PrayerSchedule { Date = FirstDay }.RamadanCountdown(_ => true));
}
