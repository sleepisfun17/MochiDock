using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

public sealed record PinnedClipboardEntry(string Id, string Text, DateTime CopiedAt, string Name = "");

/// <summary>
/// Pinned clipboard items sealed with Windows DPAPI for the current user in %LocalAppData%\MochiDock\clipboard-pinned.dat.
/// Never written to settings.json or exported.
/// </summary>
public sealed class PinnedClipboardStore
{
    private readonly string _path;
    private readonly ISecretProtector _protector;
    private readonly object _gate = new();

    public PinnedClipboardStore(string? path = null, ISecretProtector? protector = null)
    {
        _path = path ?? Path.Combine(AppDataPaths.Local, "clipboard-pinned.dat");
        _protector = protector ?? new DpapiProtector();
    }

    public static PinnedClipboardStore Default { get; } = new();

    public IReadOnlyList<PinnedClipboardEntry> Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return Array.Empty<PinnedClipboardEntry>();
            try
            {
                var json = Encoding.UTF8.GetString(_protector.Unprotect(File.ReadAllBytes(_path)));
                var raw = JsonSerializer.Deserialize<List<PinnedClipboardEntry>>(json);
                return NormalizeEntries(raw);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Clipboard", ex);
                return Array.Empty<PinnedClipboardEntry>();
            }
        }
    }

    public void Save(IEnumerable<PinnedClipboardEntry> items)
    {
        lock (_gate)
        {
            try
            {
                var normalized = NormalizeEntries(items);
                if (normalized.Count == 0)
                {
                    if (File.Exists(_path)) File.Delete(_path);
                    return;
                }

                var bytes = _protector.Protect(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized)));
                DpapiProtector.WriteAtomicBytes(_path, bytes);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Clipboard", ex);
            }
        }
    }

    public void Delete()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_path)) File.Delete(_path);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Clipboard", ex);
            }
        }
    }

    private static List<PinnedClipboardEntry> NormalizeEntries(IEnumerable<PinnedClipboardEntry>? items)
    {
        var result = new List<PinnedClipboardEntry>();
        if (items == null) return result;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in items)
        {
            if (entry == null || !ClipboardPolicy.ShouldCapture(true, entry.Text)) continue;
            if (!seen.Add(entry.Text)) continue;

            string id = string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id.Trim();
            result.Add(entry with { Id = id, Name = ClipboardPolicy.CleanName(entry.Name) });
            if (result.Count >= ClipboardPolicy.MaxHistoryItems) break;
        }
        return result;
    }
}
