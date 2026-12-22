using System.IO;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class BackupRestoreTests(WpfFixture wpf)
{
    private static string Folder() => Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public void CopiesAreListedNewestFirst()
    {
        string folder = Folder();
        foreach (string name in new[] { "tasks.json", "tasks.backup-20261220.json", "tasks.backup-20261222.json", "tasks.backup-x.json", "settings.backup-20261221.json", "settings.before-restore.json" })
            File.WriteAllText(Path.Combine(folder, name), "[]");
        Assert.Equal(new[] { "tasks.backup-20261222.json", "tasks.backup-20261220.json", "settings.before-restore.json", "settings.backup-20261221.json" },
            BackupRestore.List(folder).Select(c => Path.GetFileName(c.Path)));
        Assert.Empty(BackupRestore.List(Path.Combine(folder, "none")));
    }

    [Fact]
    public void RestoredTasksReplaceTheListAndCanBeTakenBack() => wpf.Run(() =>
    {
        string folder = Folder();
        var service = new TasksService(Path.Combine(folder, "tasks.json"));
        service.AddTaskWithNaturalLanguage("Now");
        File.WriteAllText(Path.Combine(folder, "tasks.backup-20261220.json"), """[{"Id":"a","Title":"Old one"},{"Id":"b","Title":"Old two"}]""");

        Assert.Equal(2, Restore(service, BackupRestore.List(folder).Single()));
        Assert.Equal("Old one,Old two", Titles(service));
        Assert.Equal(1, Restore(service, BackupRestore.List(folder)[0]));   // "before the last restore"
        Assert.Equal("Now", Titles(service));

        string bad = Path.Combine(folder, "tasks.backup-20261221.json");
        File.WriteAllText(bad, "{ damaged");
        Assert.ThrowsAny<Exception>(() => Restore(service, new BackupCopy(true, bad, DateTime.Today)));
        Assert.Equal("Now", Titles(service));
    });

    [Fact]
    public void RestoredSettingsBringBackThisPcsValuesToo() => wpf.Run(() =>
    {
        var settings = SettingsService.Load();
        settings.SecondClockCity = "Jakarta";
        settings.TopMargin = 21;
        settings.RemoteWebhookToken = "token-of-this-pc";
        SettingsService.CommitImport(settings);
        string copy = Path.Combine(AppDataPaths.Roaming, DailyBackupPolicy.Settings.FileName(new DateTime(2026, 12, 1)));
        File.Copy(SettingsService.SettingsFilePath, copy, overwrite: true);
        settings.SecondClockCity = "";
        settings.TopMargin = 3;
        SettingsService.CommitImport(settings);

        var restored = BackupRestore.RestoreSettings(new BackupCopy(false, copy, new DateTime(2026, 12, 1)));
        Assert.Equal(("Jakarta", 21d, "token-of-this-pc"), (restored.SecondClockCity, restored.TopMargin, restored.RemoteWebhookToken));
        Assert.Equal("Jakarta", SettingsService.Load().SecondClockCity);
        string before = Path.Combine(AppDataPaths.Roaming, DailyBackupPolicy.Settings.BeforeRestoreName);
        Assert.Equal(3d, SettingsService.ReadCopy(before).TopMargin);
    });

    // The writer runs on the thread pool; the test thread has no message loop to come back to.
    private static int Restore(TasksService service, BackupCopy copy)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try { return BackupRestore.RestoreTasksAsync(copy, service).GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }

    private static string Titles(TasksService service) => string.Join(",", service.Tasks.Select(t => t.Title));
}
