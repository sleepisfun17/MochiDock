using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>A copy that can be restored. <see cref="Day"/> is null for the copy made just before the last restore, or before settings were linked.</summary>
public sealed record BackupCopy(bool IsTasks, string Path, DateTime? Day)
{
    public string Name => (IsTasks ? "Tasks · " : "Settings · ") + (Day is { } day ? DateDisplay.Full(day) : "before the last restore or link");
}

/// <summary>
/// Lists and restores the daily copies of settings.json and tasks.json (<see cref="DailyBackup"/>). A restore first keeps the current
/// file as "before-restore", so it can be taken back the same way.
/// </summary>
public static class BackupRestore
{
    private static (bool IsTasks, string File, DailyBackupPolicy Policy)[] Kinds => new[]
    {
        (true, "tasks.json", DailyBackupPolicy.Tasks), (false, "settings.json", DailyBackupPolicy.Settings)
    };

    /// <summary>The copies in a folder: tasks, then settings, each with the newest first and the one before the last restore on top.</summary>
    public static IReadOnlyList<BackupCopy> List(string folder)
    {
        var copies = new List<BackupCopy>();
        try
        {
            if (!Directory.Exists(folder)) return copies;
            foreach (var (isTasks, _, policy) in Kinds)
            {
                string before = Path.Combine(folder, policy.BeforeRestoreName);
                if (File.Exists(before)) copies.Add(new(isTasks, before, null));
                copies.AddRange(Directory.EnumerateFiles(folder, policy.SearchPattern)
                    .Select(path => new BackupCopy(isTasks, path, policy.DayOf(Path.GetFileName(path))))
                    .Where(copy => copy.Day != null).OrderByDescending(copy => copy.Day));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn("Backup", ex); }
        return copies;
    }

    /// <summary>Replaces the whole task list with the copy's and returns how many tasks it holds. Throws when the copy cannot be read.</summary>
    public static async Task<int> RestoreTasksAsync(BackupCopy copy, TasksService service)
    {
        var json = JsonNode.Parse(File.ReadAllText(copy.Path)) as JsonArray ?? throw new JsonException("The copy holds no task list.");
        var tasks = TasksService.ParseTasks(json);
        await service.FlushAsync();
        KeepCurrent(copy);
        service.ReplaceTasks(tasks);
        await service.FlushAsync();
        return tasks.Count;
    }

    /// <summary>
    /// Reads a settings copy and saves it as the settings. Unlike an import it is from this PC, so monitors, positions and ports come
    /// back too. Returns the settings to apply. Throws when the copy cannot be read, before anything is changed.
    /// </summary>
    public static AppSettings RestoreSettings(BackupCopy copy)
    {
        var settings = SettingsService.ReadCopy(copy.Path);
        KeepCurrent(copy);
        SettingsService.CommitImport(settings);
        return settings;
    }

    /// <summary>Keeps the settings as they are now, before the ones of another PC are taken. Flush them first.</summary>
    public static void KeepSettings() => KeepCurrent(new BackupCopy(false, SettingsService.SettingsFilePath, null));

    /// <summary>Keeps the tasks as they are now, before they are joined with those of another PC. Flush them first.</summary>
    public static void KeepTasks(TasksService service) => KeepCurrent(new BackupCopy(true, service.FilePath, null));

    private static void KeepCurrent(BackupCopy copy)
    {
        var (_, file, policy) = Kinds.First(k => k.IsTasks == copy.IsTasks);
        string folder = Path.GetDirectoryName(copy.Path)!, current = Path.Combine(folder, file);
        if (File.Exists(current)) File.Copy(current, Path.Combine(folder, policy.BeforeRestoreName), overwrite: true);
    }
}
