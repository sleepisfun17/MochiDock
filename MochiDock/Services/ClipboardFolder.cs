using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Reads and writes the files of <see cref="ClipboardLink"/> in the shared folder. Not on the UI thread; one call at a time.</summary>
public sealed class ClipboardFolder(string pc, Func<DateTimeOffset>? now = null)
{
    private const int MaxFiles = 50;
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private string? _folder;
    private bool _logged;

    /// <summary>
    /// The text that came since the last look, or null. What is there at the first look is left alone: it may be minutes old, and would
    /// replace what was copied since.
    /// </summary>
    public LinkedClip? Look(string folder)
    {
        try
        {
            var clips = new List<LinkedClip>();
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(ClipboardLink.Pattern).Take(MaxFiles))
            {
                if (file.Name.Equals(ClipboardLink.FileName(pc), StringComparison.OrdinalIgnoreCase)) { Expire(file); continue; }
                if (file.Length > ClipboardLink.MaxFileBytes) continue;
                // Being written right now: the next look gets it.
                try { if (ClipboardLink.Parse(File.ReadAllText(file.FullName)) is { } clip) clips.Add(clip); } catch (IOException) { }
            }
            bool first = _folder != folder;
            _folder = folder;
            _logged = false;
            var newest = ClipboardLink.Newest(clips.Where(c => !_seen.Contains(c.Id)), _now());
            _seen.Clear();
            _seen.UnionWith(clips.Select(c => c.Id));
            return first ? null : newest;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex); return null; }
    }

    // What this PC sent does not stay in the folder.
    private void Expire(FileInfo file) { if (_now().UtcDateTime - file.LastWriteTimeUtc > ClipboardLink.Lifetime) try { file.Delete(); } catch (IOException) { } }

    /// <summary>Hands a text to the phone; false when the folder cannot be written to.</summary>
    public bool Send(string folder, string text)
    {
        try
        {
            File.WriteAllText(Path.Combine(folder, ClipboardLink.FileName(pc)), ClipboardLink.ToText(new(Environment.MachineName, Guid.NewGuid().ToString("N"), _now(), text, ToPhone: true)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex); return false; }
    }

    private void Log(Exception ex) { if (!_logged) AppLog.Warn("ClipboardLink", ex); _logged = true; }
}
