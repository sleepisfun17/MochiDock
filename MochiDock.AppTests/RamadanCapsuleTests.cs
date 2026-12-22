using System.Reflection;
using System.Runtime.CompilerServices;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>The last half hour before iftar borrows the weather's place in the capsule; Maghrib is called Iftar on a fasted day.</summary>
[Collection(WpfCollection.Name)]
public sealed class RamadanCapsuleTests(WpfFixture wpf)
{
    private static readonly DateTime Day = FastingPolicy.FindNextRamadanStart(new DateTime(2027, 1, 1));

    private static MainViewModel Model(int hour, int minute, Action<AppSettings>? change = null, DateTime? date = null)
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        void Set(string name, object value) =>
            typeof(MainViewModel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, value);
        var day = date ?? Day;
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time");
        var schedule = new PrayerSchedule { TimeZoneId = zone.Id, Date = day, TomorrowFajr = PrayerTime.At(day.AddDays(1).AddHours(5), zone) };
        schedule.Imsak.Time = new TimeSpan(4, 50, 0);
        schedule.Fajr.Time = new TimeSpan(5, 0, 0);
        schedule.Sunrise.Time = new TimeSpan(6, 20, 0);
        schedule.Dhuhr.Time = new TimeSpan(12, 0, 0);
        schedule.Asr.Time = new TimeSpan(15, 0, 0);
        schedule.Maghrib.Time = new TimeSpan(17, 20, 0);
        schedule.Isha.Time = new TimeSpan(18, 40, 0);
        schedule.Clock = () => new DateTimeOffset(day.AddHours(hour - 9).AddMinutes(minute), TimeSpan.Zero);
        schedule.UpdateCountdown();

        var settings = new AppSettings
        {
            EnablePrayerTimes = true, EnablePrayerPreNotification = false, ShowPrayerInCapsule = true, ShowWeatherInCapsule = true,
            EnableFastingTracker = true, QuietHoursEnabled = false
        };
        change?.Invoke(settings);
        Set("_settings", settings);
        Set("_displayAwake", true);
        Set("_notificationQueue", new List<IslandCardType>());
        Set("_currentMedia", new MediaInfo());
        Set("_weatherInfo", new WeatherInfo { Temperature = 9 });
        Set("_prayerCountdown", new PrayerCountdownState());
        Set("_fastingService", new FastingService(System.IO.Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N") + ".json")));
        Set("_currentPrayerSchedule", schedule);
        return model;
    }

    [Theory]
    [InlineData(16, 49, false, "Iftar")]
    [InlineData(16, 50, true, "Iftar")]
    [InlineData(17, 19, true, "Iftar")]
    [InlineData(17, 20, false, "Isha")]
    [InlineData(4, 25, true, "Fajr")]
    [InlineData(4, 50, false, "Fajr")]
    public void TheCountdownTakesTheWeathersPlaceAndGivesItBack(int hour, int minute, bool countdown, string label) => wpf.Run(() =>
    {
        var model = Model(hour, minute);
        Assert.Equal((countdown, !countdown), (model.IsPrayerBesideClock, model.IsWeatherInMainPill));
        Assert.Equal(label, model.NextPrayerLabel);
    });

    [Fact]
    public void TheWeatherStaysWhenTheCountdownIsNotWanted() => wpf.Run(() =>
    {
        foreach (var model in new[]
        {
            Model(17, 0, s => s.ShowPrayerInCapsule = false),
            Model(17, 0, s => s.EnableFastingTracker = false),
            Model(17, 0, date: Day.AddDays(-20)),
        })
        {
            Assert.True(model.IsWeatherInMainPill);
            Assert.False(model.IsPrayerBesideClock);
        }
        Assert.Equal("Maghrib", Model(17, 0, date: Day.AddDays(-20)).NextPrayerLabel);

        var missed = Model(17, 0);
        FastingPolicy.SetRamadanDay(missed.Fasting.Data, Day, FastingPolicy.StatusMissed);
        Assert.True(missed.IsWeatherInMainPill);
        Assert.Equal("Maghrib", missed.NextPrayerLabel);
    });
}
