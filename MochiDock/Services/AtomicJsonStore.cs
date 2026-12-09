using System.IO;
using System.Collections.Concurrent;
using System.Text.Json;

namespace MochiDock.Services;

public enum JsonLoadStatus { Missing, Loaded, Recovered, Unreadable, Invalid }
public sealed record JsonLoadResult<T>(T Value, JsonLoadStatus Status, bool CanWrite, string? Error);

public static class AtomicJsonStore
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> Blocked = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public static event Action<string>? Error;
    private static object Gate(string path) => Gates.GetOrAdd(Path.GetFullPath(path), _ => new());

    public static JsonLoadResult<T> Load<T>(string path, Func<T> defaults)
    {
        path = Path.GetFullPath(path);
        lock (Gate(path))
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                T value = JsonSerializer.Deserialize<T>(stream) ?? throw new JsonException("JSON root cannot be null.");
                Blocked.TryRemove(path, out _);
                DeleteOldLeftovers(path);
                return new(value, JsonLoadStatus.Loaded, true, null);
            }
            catch (FileNotFoundException) { return LoadMissing(path, defaults); }
            catch (DirectoryNotFoundException) { return new(defaults(), JsonLoadStatus.Missing, true, null); }
            catch (JsonException ex)
            {
                try
                {
                    string preserved = path + ".corrupt-" + Guid.NewGuid().ToString("N");
                    File.Move(path, preserved);
                    var backup = NewestSavedCopy<T>(path);
                    Blocked.TryRemove(path, out _);
                    string message = $"Invalid JSON preserved at {preserved}: {ex.Message}" +
                        (backup is { } b ? $"; recovered from {Path.GetFileName(b.Source)}" : "");
                    Error?.Invoke(message);
                    return backup is { } found
                        ? new(found.Value, JsonLoadStatus.Recovered, true, message)
                        : new(defaults(), JsonLoadStatus.Invalid, true, message);
                }
                catch (Exception preserveError) when (preserveError is IOException or UnauthorizedAccessException)
                { return Unreadable(path, defaults(), preserveError); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Unreadable(path, defaults(), ex); }
        }
    }

    /// <summary>
    /// The file is gone but a save may have been cut short (older builds swapped files in two steps, so ending the process at
    /// shutdown could leave only the .bak and the new temp copy): load the newest valid copy instead of starting from defaults.
    /// </summary>
    private static JsonLoadResult<T> LoadMissing<T>(string path, Func<T> defaults)
    {
        if (NewestSavedCopy<T>(path) is not { } found) return new(defaults(), JsonLoadStatus.Missing, true, null);
        string message = $"{path} was missing; recovered from {Path.GetFileName(found.Source)}";
        Error?.Invoke(message);
        return new(found.Value, JsonLoadStatus.Recovered, true, message);
    }

    /// <summary>The newest .bak or leftover .tmp-* copy of <paramref name="path"/> that parses, or null.</summary>
    private static (T Value, string Source)? NewestSavedCopy<T>(string path)
    {
        try
        {
            string? folder = Path.GetDirectoryName(path);
            if (folder is null || !Directory.Exists(folder)) return null;
            var copies = Directory.EnumerateFiles(folder, Path.GetFileName(path) + ".tmp-*")
                .Append(path + ".bak")
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc);
            foreach (var copy in copies)
            {
                try { if (JsonSerializer.Deserialize<T>(File.ReadAllText(copy)) is { } value) return (value, copy); }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>
    /// Removes temp copies left by saves that were cut short, once the file itself has loaded. Only old ones: a save to the same
    /// path holds the same gate, but other writers (the lyrics cache) use the same suffix without it.
    /// </summary>
    private static void DeleteOldLeftovers(string path)
    {
        try
        {
            string? folder = Path.GetDirectoryName(path);
            if (folder is null) return;
            var cutoff = DateTime.UtcNow - TimeSpan.FromMinutes(10);
            foreach (var leftover in Directory.EnumerateFiles(folder, Path.GetFileName(path) + ".tmp-*"))
                if (File.GetLastWriteTimeUtc(leftover) < cutoff) File.Delete(leftover);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static JsonLoadResult<T> Unreadable<T>(string path, T value, Exception error)
    {
        Blocked[path] = 0;
        string message = $"Cannot read {path}; automatic writes are blocked: {error.Message}";
        Error?.Invoke(message);
        return new(value, JsonLoadStatus.Unreadable, false, message);
    }

    public static void SaveJson(string path, string json, bool explicitImport = false)
    {
        using var valid = JsonDocument.Parse(json);
        path = Path.GetFullPath(path);
        lock (Gate(path))
        {
            if (Blocked.ContainsKey(path) && !explicitImport) throw new IOException($"Automatic writes blocked for unreadable file: {path}");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file, leaveOpen: true))
                { writer.Write(json); writer.Flush(); file.Flush(true); }
                // File.Replace renames the old file away before moving the new one in, so a process killed in between
                // (Windows shutdown) leaves no file at all. Copy the backup first, then swap in one rename that never
                // leaves the path empty.
                if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
                File.Move(temporary, path, overwrite: true);
                Blocked.TryRemove(path, out _);
            }
            catch (Exception ex) { Error?.Invoke($"Cannot save {path}: {ex.Message}"); throw; }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    public static void Save<T>(string path, T value) => SaveJson(path, JsonSerializer.Serialize(value, Options));
}
