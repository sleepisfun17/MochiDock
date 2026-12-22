using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Keeps dated copies of a data file next to it, so a file that was overwritten by mistake can be restored by hand.</summary>
internal static class DailyBackup
{
    /// <summary>
    /// Copies <paramref name="path"/> once a day and keeps the newest three. Call it only for a file that just loaded cleanly.
    /// Best effort: a failure is logged and never stops the app.
    /// </summary>
    public static void Run(string path, DailyBackupPolicy policy)
    {
        try
        {
            string folder = Path.GetDirectoryName(path)!;
            string today = Path.Combine(folder, policy.FileName(DateTime.Now));
            if (!File.Exists(today)) File.Copy(path, today);
            var names = Directory.EnumerateFiles(folder, policy.SearchPattern).Select(Path.GetFileName).OfType<string>();
            foreach (var old in policy.ToDelete(names)) File.Delete(Path.Combine(folder, old));
        }
        catch (Exception ex) { AppLog.Warn("Backup", ex); }
    }
}
