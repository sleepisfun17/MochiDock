using System.Globalization;

namespace MochiDock.Core;

/// <summary>
/// Daily copies of a data file (settings.json as settings.backup-yyyyMMdd.json next to it), so a file that was overwritten by
/// mistake can be put back by hand. One copy per day, the newest few kept.
/// </summary>
public sealed class DailyBackupPolicy
{
    public static readonly DailyBackupPolicy Settings = new("settings");
    public static readonly DailyBackupPolicy Tasks = new("tasks");

    public const int Keep = 3;
    const string Suffix = ".json", DateFormat = "yyyyMMdd";
    string Prefix { get; }

    DailyBackupPolicy(string name)
    {
        Prefix = name + ".backup-";
        BeforeRestoreName = name + ".before-restore" + Suffix;
    }

    /// <summary>The copy of the current file made just before another one is restored.</summary>
    public string BeforeRestoreName { get; }

    public string SearchPattern => Prefix + "*" + Suffix;

    public string FileName(DateTime day) => Prefix + day.ToString(DateFormat, CultureInfo.InvariantCulture) + Suffix;

    /// <summary>The day a backup file name belongs to, or null for any other file.</summary>
    public DateTime? DayOf(string fileName) =>
        fileName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) &&
        DateTime.TryParseExact(fileName[Prefix.Length..^Suffix.Length], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day : null;

    /// <summary>Backup names to delete so that only the newest <paramref name="keep"/> remain; other names are ignored.</summary>
    public IReadOnlyList<string> ToDelete(IEnumerable<string> fileNames, int keep = Keep) =>
        fileNames.Select(n => (Name: n, Day: DayOf(n))).Where(x => x.Day != null)
                 .OrderByDescending(x => x.Day).Skip(Math.Max(0, keep)).Select(x => x.Name).ToList();
}
