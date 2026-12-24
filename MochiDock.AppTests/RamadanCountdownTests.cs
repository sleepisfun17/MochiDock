using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

public class RamadanCountdownTests
{
    // Ramadan 1448 begins on 8 February 2027 in the Umm al-Qura calendar.
    private static readonly DateTime FirstDay = FastingPolicy.FindNextRamadanStart(new DateTime(2027, 1, 1));

    private static RamadanCountdown? At(DateTime date, int utcHour, int utcMinute = 0, TimeSpan? imsak = null, int offset = 0) =>
        Schedule(date, utcHour, utcMinute, imsak).RamadanCountdown(d => FastingPolicy.IsRamadan(d, offset));

    // The hour is the one in Tokyo.
    private static PrayerSchedule Schedule(DateTime date, int utcHour, int utcMinute = 0, TimeSpan? imsak = null)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time");
        var schedule = new PrayerSchedule { TimeZoneId = zone.Id, Date = date, TomorrowFajr = PrayerTime.At(date.AddDays(1).AddHours(5), zone) };
        schedule.Imsak.Time = imsak ?? new TimeSpan(4, 50, 0);
        schedule.Fajr.Time = new TimeSpan(5, 0, 0);
        schedule.Maghrib.Time = new TimeSpan(17, 20, 0);
        schedule.NowUtc = new DateTimeOffset(date.AddHours(utcHour - 9).AddMinutes(utcMinute), TimeSpan.Zero);
        return schedule;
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
    public void APlannedQadhaDaySaysWhatItWaitsFor()
    {
        var day = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Unspecified);
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string field, object value) => typeof(MainViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, value);
        var fasting = new FastingService(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "fasting.json"));
        var settings = new AppSettings { EnableFastingTracker = true, EnablePrayerTimes = true };
        Set("_fastingService", fasting);
        Set("_settings", settings);
        string? Text(int hour, int minute = 0) { Set("_currentPrayerSchedule", Schedule(day, hour, minute)); return model.GetQadhaFastText(day); }
        Assert.Null(Text(12));
        fasting.Data.QadhaDays[MyDays.Format(day)] = FastingPolicy.StatusPlanned;
        Assert.Equal("Imsak in 1h 20m · 04:50", Text(3, 30));
        Assert.Equal("Iftar in 2h 31m · 17:20", Text(14, 49));
        Assert.Equal("Fast complete · tick when done", Text(17, 20));
        Assert.Null(model.GetQadhaFastText(day.AddDays(1)));
        // The Prayer card says the same; the capsule keeps the next prayer.
        Set("_currentPrayerSchedule", Schedule(day, 17));
        if (!FastingPolicy.IsRamadan(day)) { Assert.Equal("Iftar in 20m · 17:20", model.RamadanText); Assert.DoesNotContain("Iftar", model.PrayerBadgeText); }
        Set("_currentPrayerSchedule", Schedule(day.AddDays(-1), 12));   // yesterday's times are still loaded
        Assert.Null(model.GetQadhaFastText(day));
        fasting.Data.QadhaDays[MyDays.Format(day)] = FastingPolicy.StatusDone;
        Assert.Null(Text(12));
        fasting.Data.QadhaDays[MyDays.Format(day)] = FastingPolicy.StatusPlanned;
        settings.EnablePrayerTimes = false;
        Assert.Null(Text(12));
    }

    [Fact]
    public void WithoutATimeZoneThereIsNoCountdown() =>
        Assert.Null(new PrayerSchedule { Date = FirstDay }.RamadanCountdown(_ => true));
}
