using MochiDock.Core;

public class DailyBackupPolicyTests
{
    [Fact]
    public void NamesADayAndReadsItBack()
    {
        var name = DailyBackupPolicy.Settings.FileName(new DateTime(2026, 11, 20, 10, 21, 0));
        Assert.Equal("settings.backup-20261120.json", name);
        Assert.Equal(new DateTime(2026, 11, 20), DailyBackupPolicy.Settings.DayOf(name));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("settings.json.bak")]
    [InlineData("settings.backup-2026.json")]
    [InlineData("settings.backup-20261340.json")]
    [InlineData("tasks.backup-20261120.json")]
    public void OtherFilesAreNotBackups(string name) => Assert.Null(DailyBackupPolicy.Settings.DayOf(name));

    [Fact]
    public void KeepsTheNewestThreeAndLeavesOtherFilesAlone()
    {
        var names = new[] { "settings.backup-20261117.json", "settings.json", "settings.backup-20261120.json", "settings.backup-20261118.json", "settings.backup-20261119.json", "tasks.json" };
        Assert.Equal(new[] { "settings.backup-20261117.json" }, DailyBackupPolicy.Settings.ToDelete(names));
        Assert.Empty(DailyBackupPolicy.Settings.ToDelete(names.Take(3)));
    }
}
