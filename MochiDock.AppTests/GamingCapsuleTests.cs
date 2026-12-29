using System.Reflection;
using System.Runtime.CompilerServices;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>A click-through game capsule keeps its readout: the prayer reminder is one short line there, never a button.</summary>
[Collection(WpfCollection.Name)]
public sealed class GamingCapsuleTests(WpfFixture wpf)
{
    private static void Set(MainViewModel model, string name, object value) =>
        typeof(MainViewModel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, value);

    private static MainViewModel Model(bool gaming)
    {
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        var day = new DateTime(2026, 12, 29);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time");
        var schedule = new PrayerSchedule { TimeZoneId = zone.Id, Date = day, TomorrowFajr = PrayerTime.At(day.AddDays(1).AddHours(5), zone) };
        schedule.Fajr.Time = new TimeSpan(5, 0, 0);
        schedule.Dhuhr.Time = new TimeSpan(12, 0, 0);
        schedule.Asr.Time = new TimeSpan(15, 0, 0);
        schedule.Maghrib.Time = new TimeSpan(17, 20, 0);
        schedule.Isha.Time = new TimeSpan(18, 40, 0);
        schedule.Clock = () => new DateTimeOffset(day.AddHours(14 - 9).AddMinutes(52), TimeSpan.Zero);
        schedule.UpdateCountdown();
        Set(model, "_settings", new AppSettings { EnablePrayerTimes = true, EnablePrayerPreNotification = true, ShowPrayerInCapsule = true, QuietHoursEnabled = false });
        Set(model, "_displayAwake", true);
        Set(model, "_notificationQueue", new List<IslandCardType>());
        Set(model, "_currentMedia", new MediaInfo());
        Set(model, "_hardwareStats", new Services.HardwareStats { CurrentFps = 144 });
        Set(model, "_prayerCountdown", new PrayerCountdownState());
        Set(model, "_currentPrayerSchedule", schedule);
        Set(model, "_gamingPassText", "");
        Set(model, "_wasGaming", gaming);
        return model;
    }

    private static void Announce(MainViewModel model) =>
        typeof(MainViewModel).GetMethod("AnnouncePrayerInGame", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(model, null);

    [Fact]
    public void TheReminderLeavesTheReadoutAloneInAGameAndReturnsAfterIt() => wpf.Run(() =>
    {
        var model = Model(gaming: true);
        Assert.False(model.IsPrayerReminderVisible);
        Assert.StartsWith("144 fps", model.CompactCapsuleText);

        Set(model, "_wasGaming", false);
        Assert.True(model.IsPrayerReminderVisible);
        Assert.Equal("Asr 8 min", model.CompactCapsuleText);
    });

    [Fact]
    public void AGameShowsOneShortLineThatEndsByItself() => wpf.Run(() =>
    {
        var model = Model(gaming: true);
        Assert.Null(model.GamingCapsuleNotice);
        Announce(model);
        Assert.Equal("Asr in 8 min", model.GamingCapsuleNotice);
        Assert.Equal("Asr in 8 min", model.CompactCapsuleText);

        Set(model, "_gamingPassUntilUtc", DateTime.UtcNow.AddSeconds(-1));
        Assert.Null(model.GamingCapsuleNotice);
        Assert.StartsWith("144 fps", model.CompactCapsuleText);
    });

    [Fact]
    public void WithoutAGameThereIsNoLine() => wpf.Run(() =>
    {
        var model = Model(gaming: false);
        Announce(model);
        Assert.Null(model.GamingCapsuleNotice);
    });
}
