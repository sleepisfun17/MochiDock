using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>
/// Shares chosen groups of settings between PCs through the same folder as <see cref="MyDaysLink"/>, and in the same way: each PC writes
/// one file of its own and reads the others. The rules are in <see cref="LinkState"/>; this class reads and writes. With
/// <paramref name="records"/> it is the link of the tasks and habit ticks (<see cref="LinkRecords"/>), which have files of their own.
/// </summary>
public sealed class SettingsLink(string pc, string? statePath = null, bool records = false)
{
    private const int MaxFiles = 50;
    private static readonly Dictionary<string, PropertyInfo> Properties =
        typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).ToDictionary(p => p.Name, StringComparer.Ordinal);

    private readonly string _statePath = statePath ?? Path.Combine(AppDataPaths.Local, records ? "RecordsLink.json" : "SettingsLink.json");
    private readonly QueuedJsonWriter _writer = new();
    private readonly Dictionary<string, (long Length, DateTime Written, LinkFile? File)> _read = new(StringComparer.OrdinalIgnoreCase);
    private LinkState? _state;
    private int _savedVersion;
    private string _logged = "";

    /// <param name="Problem">What went wrong, for the settings page; empty when all is well.</param>
    public sealed record Folder(IReadOnlyList<LinkFile> Others, bool Found, string Problem);

    /// <summary>What this PC knows; use it on the UI thread only.</summary>
    public LinkState State => _state ??= AtomicJsonStore.Load(_statePath, () => new LinkState()).Value.Clean();

    public void SaveState()
    {
        _savedVersion = State.Version;
        _writer.Enqueue(_statePath, State, message => AppLog.Warn("SettingsLink", message));
    }

    /// <summary>
    /// Saves the state when it changed, but only after the settings themselves: if the PC stops in between, the state must not say that
    /// something was here that is not in their file, or the next start would take that for a deletion.
    /// </summary>
    public async Task SaveStateAfterAsync(Func<Task<bool>> settingsSaved)
    {
        if (State.Version != _savedVersion && await settingsSaved()) SaveState();
    }
    public Task FlushAsync() => _writer.FlushAsync();

    /// <summary>The files of the other PCs. One call at a time, not on the UI thread.</summary>
    public Folder Read(string folder)
    {
        if (!Directory.Exists(folder)) return Done([], false, "The folder cannot be found. Your settings here are safe, and linking goes on when it is back.");
        var others = new List<LinkFile>();
        string problem = "", detail = "";
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(LinkFile.FileName("*", records)).Take(MaxFiles))
            {
                if (string.Equals(file.Name, LinkFile.FileName(pc, records), StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (ReadOne(file) is not { } other) { problem = "A file from another PC cannot be read yet."; detail = file.Name; }
                    else if (!string.Equals(other.Pc, pc, StringComparison.OrdinalIgnoreCase)) others.Add(other);
                }
                // Being written by the sync tool, or only in the cloud while offline: the next look tries again.
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = "A file from another PC cannot be read yet."; detail = ex.Message; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problem = "The folder cannot be read."; detail = ex.Message; }
        return Done(others, true, problem, detail);
    }

    /// <summary>Writes this PC's file when it is out of date; returns what went wrong, or "".</summary>
    public string Write(string folder, LinkFile mine)
    {
        try
        {
            string path = Path.Combine(folder, LinkFile.FileName(pc, records)), text = mine.ToText();
            if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
            return "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            const string problem = "This PC's settings cannot be saved in the folder.";
            if (_logged != problem) AppLog.Warn("SettingsLink", problem + " " + ex.Message);
            return _logged = problem;
        }
    }

    /// <summary>Takes this PC's file away, for when it no longer shares anything.</summary>
    public void Remove(string folder)
    {
        try { File.Delete(Path.Combine(folder, LinkFile.FileName(pc, records))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Warn("SettingsLink", ex); }
    }

    public LinkFile Mine() => State.ToFile(pc);

    private LinkFile? ReadOne(FileInfo file)
    {
        if (_read.TryGetValue(file.FullName, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc) return known.File;
        var read = file.Length > LinkFile.MaxBytes ? null : LinkFile.Parse(File.ReadAllText(file.FullName));
        _read[file.FullName] = (file.Length, file.LastWriteTimeUtc, read);
        return read;
    }

    private Folder Done(List<LinkFile> others, bool found, string problem, string detail = "")
    {
        if (problem != _logged && problem.Length > 0) AppLog.Warn("SettingsLink", problem + " " + detail);
        _logged = problem;
        return new(others, found, problem);
    }

    // ---- The settings themselves.

    /// <summary>The settings of these groups, as they are saved.</summary>
    public static Dictionary<string, JsonNode?> Values(AppSettings settings, IEnumerable<string> groups) =>
        LinkGroups.All.Where(g => groups.Contains(g.Id)).SelectMany(g => g.Keys)
            .ToDictionary(k => k, k => JsonSerializer.SerializeToNode(Properties[k].GetValue(settings), Properties[k].PropertyType), StringComparer.Ordinal);

    /// <summary>Whether a value from another PC can be read as the setting it is for.</summary>
    public static bool Usable(string key, string value)
    {
        try { return Rebuilt(LinkGroups.Rebuild(new Dictionary<string, JsonNode?>(), new Dictionary<string, string?> { [key] = value }).Single()) != null; }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException) { return false; }
    }

    private static object? Rebuilt(KeyValuePair<string, JsonNode?> value) => value.Value.Deserialize(Properties[value.Key].PropertyType);

    /// <summary>Puts values into the settings after the same checks and clean-up as settings that are loaded from the disk.</summary>
    public static void Apply(AppSettings settings, IReadOnlyDictionary<string, JsonNode?> values)
    {
        var checkedCopy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        foreach (var value in values) Properties[value.Key].SetValue(checkedCopy, Rebuilt(value));
        SettingsService.Prepare(checkedCopy, strict: false, hasGowaSession: false);
        foreach (var key in values.Keys) Properties[key].SetValue(settings, Properties[key].GetValue(checkedCopy));
    }
}
