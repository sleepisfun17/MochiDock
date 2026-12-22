using MochiDock.Core;
using MochiDock.Services;

public class PrayerLogTests
{
    static readonly DateTime Day = new(2026, 12, 22);

    [Fact]
    public void MarksAreKeptPerPrayerAndEmptyDaysAreDropped()
    {
        var data = new PrayerLogData();
        PrayerLog.Set(data, Day, 0, PrayerMark.Prayed);
        PrayerLog.Set(data, Day, 2, PrayerMark.Missed);
        Assert.Equal("P-M--", data.Days["2026-12-22"]);
        Assert.Equal(PrayerMark.Missed, PrayerLog.Get(data, Day, 2));
        Assert.Equal(PrayerMark.None, PrayerLog.Get(data, Day.AddDays(1), 2));
        PrayerLog.Set(data, Day, 0, PrayerMark.None);
        PrayerLog.Set(data, Day, 2, PrayerMark.None);
        Assert.Empty(data.Days);
    }

    [Fact]
    public void OnlyMarkedOnesAreOwedAndTheOldestIsMadeUpFirst()
    {
        var data = new PrayerLogData();
        foreach (int back in new[] { 1, 9 }) PrayerLog.Set(data, Day.AddDays(-back), 0, PrayerMark.Missed);
        PrayerLog.Set(data, Day, 4, PrayerMark.Prayed);
        Assert.Equal(new[] { 2, 0, 0, 0, 0 }, PrayerLog.Owed(data));
        Assert.True(PrayerLog.MakeUp(data, 0));
        Assert.Equal(PrayerMark.MadeUp, PrayerLog.Get(data, Day.AddDays(-9), 0));
        Assert.True(PrayerLog.MakeUp(data, 0));
        Assert.False(PrayerLog.MakeUp(data, 0));
        Assert.Equal(0, PrayerLog.Owed(data).Sum());
    }

    [Fact]
    public void ClicksGoAroundAndUndoAMakeUp()
    {
        Assert.Equal(PrayerMark.Prayed, PrayerLog.After(PrayerMark.None));
        Assert.Equal(PrayerMark.Missed, PrayerLog.After(PrayerMark.Prayed));
        Assert.Equal(PrayerMark.None, PrayerLog.After(PrayerMark.Missed));
        Assert.Equal(PrayerMark.Missed, PrayerLog.After(PrayerMark.MadeUp));
    }

    [Fact]
    public void TheLogSurvivesARestartAndADamagedFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "MochiDock.PrayerLog." + Guid.NewGuid().ToString("N"), "prayer-log.json");
        try
        {
            var service = new PrayerLogService(path);
            PrayerLog.Set(service.Data, Day, 1, PrayerMark.Prayed);
            service.Save();
            Assert.Equal(PrayerMark.Prayed, PrayerLog.Get(new PrayerLogService(path).Data, Day, 1));
            File.WriteAllText(path, """{"Days":{"soon":"MMMMM","2026-12-21":"MX","2026-12-20":null}}""");
            var data = new PrayerLogService(path).Data;
            Assert.Equal(new[] { 1, 0, 0, 0, 0 }, PrayerLog.Owed(data));
            Assert.Equal("2026-12-21", Assert.Single(data.Days).Key);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}
