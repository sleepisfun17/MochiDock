using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Shares the user's own days between PCs through a folder that something else keeps in sync (OneDrive, Syncthing, a network share).
/// Each PC writes one file of its own and reads all of them, conflict copies included, so two PCs never change the same file.
/// </summary>
public sealed class MyDaysLink(string pc, Func<DateTimeOffset>? now = null)
{
    private const int MaxFiles = 50;
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly Dictionary<string, (long Length, DateTime Written, (string Pc, List<MyDay> Days)? Read)> _read = new(StringComparer.OrdinalIgnoreCase);
    private string _logged = "";

    /// <param name="OtherPcs">How many other PCs have written to the folder.</param>
    /// <param name="Problem">What went wrong, for the settings page; empty when all is well.</param>
    public sealed record Result(List<MyDay> Days, int OtherPcs, string Problem);

    /// <summary>Reads what the other PCs wrote, joins it with <paramref name="mine"/> and writes this PC's file when it is out of date. One call at a time, not on the UI thread.</summary>
    public Result Sync(string folder, IReadOnlyList<MyDay> mine)
    {
        var merged = MyDays.Clean(mine, _now());
        if (!Directory.Exists(folder)) return Problem(merged, 0, "The folder cannot be found. Your days here are safe, and linking goes on when it is back.");
        var pcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string problem = "", detail = "";
        string own = Path.Combine(folder, MyDays.FileName(pc));
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(MyDays.FilePattern).Take(MaxFiles))
            {
                try
                {
                    if (Read(file) is not { } other) { if (!Same(file.FullName, own)) { problem = "A file from another PC cannot be read yet."; detail = file.Name; } continue; }
                    merged = MyDays.Merge(merged, other.Days, _now());
                    if (!Same(other.Pc, pc)) pcs.Add(other.Pc);
                }
                // Being written by the sync tool, or only in the cloud while offline: the next look tries again.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = "A file from another PC cannot be read yet."; detail = ex.Message; }
            }
            string text = MyDays.ToFile(pc, merged);
            if (!File.Exists(own) || File.ReadAllText(own) != text) File.WriteAllText(own, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = "This PC's days cannot be saved in the folder."; detail = ex.Message; }
        return Problem(merged, pcs.Count, problem, detail);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private (string Pc, List<MyDay> Days)? Read(FileInfo file)
    {
        if (_read.TryGetValue(file.FullName, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc) return known.Read;
        var read = file.Length > MyDays.MaxFileBytes ? null : MyDays.FromFile(File.ReadAllText(file.FullName), _now());
        _read[file.FullName] = (file.Length, file.LastWriteTimeUtc, read);
        return read;
    }

    private Result Problem(List<MyDay> days, int others, string problem, string detail = "")
    {
        if (problem != _logged && problem.Length > 0) AppLog.Warn("MyDays", problem + " " + detail);
        _logged = problem;
        return new(days, others, problem);
    }
}
