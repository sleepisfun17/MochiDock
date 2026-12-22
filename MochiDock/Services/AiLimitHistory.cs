using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Remembers recent 5-hour and 7-day readings per tool (ai-limit-history.json, 30 days) so the AI card can say how much of
/// the weekly limit a full 5-hour window costs. Only healthy, fresh readings are recorded; nothing leaves the PC.
/// </summary>
internal sealed class AiLimitHistory
{
    private sealed record Stored(string Provider, DateTimeOffset At, string Key, double Short, double Long);

    private readonly string _path;
    private readonly object _gate = new();
    private List<Stored>? _items;

    public AiLimitHistory(string? path = null) => _path = path ?? Path.Combine(AppDataPaths.Local, "ai-limit-history.json");

    /// <summary>Records the readings of one tool, skipping repeats that add nothing.</summary>
    public void Record(string providerId, IEnumerable<AiUsageWindow> windows, DateTimeOffset now)
    {
        var pairs = AiLimitRatio.Pair(windows.Select(w => (w.Label, w.UsedRatio)));
        if (pairs.Count == 0) return;
        lock (_gate)
        {
            var items = Load();
            bool changed = false;
            foreach (var (key, shortUsed, longUsed) in pairs)
            {
                var next = new LimitSample(now, key, shortUsed, longUsed);
                var last = items.LastOrDefault(i => i.Provider == providerId && i.Key == key);
                if (AiLimitRatio.IsRedundant(last is null ? null : new LimitSample(last.At, last.Key, last.Short, last.Long), next)) continue;
                items.Add(new Stored(providerId, now, key, shortUsed, longUsed));
                changed = true;
            }
            if (!changed) return;
            var kept = items.Where(i => now - i.At <= AiLimitRatio.Retention).ToList();
            _items = kept;
            Save(kept);
        }
    }

    /// <summary>The card lines for one tool (one per group), empty while nothing can be said yet.</summary>
    public string Describe(string providerId, IEnumerable<AiUsageWindow> windows, DateTimeOffset now)
    {
        var pairs = AiLimitRatio.Pair(windows.Select(w => (w.Label, w.UsedRatio)));
        if (pairs.Count == 0) return "";
        List<Stored> mine;
        lock (_gate) mine = Load().Where(i => i.Provider == providerId).ToList();
        var lines = new List<string>();
        foreach (var (key, _, longUsed) in pairs)
        {
            var samples = mine.Where(i => i.Key == key).Select(i => new LimitSample(i.At, i.Key, i.Short, i.Long)).ToList();
            if (AiLimitRatio.Estimate(samples, longUsed, now) is { } estimate) lines.Add(AiLimitRatio.Describe(estimate, pairs.Count > 1 ? key : ""));
        }
        return string.Join("\n", lines);
    }

    /// <summary>One tool's saved readings by group ("" when it has only one), for the history chart.</summary>
    public IReadOnlyList<(string Key, IReadOnlyList<LimitSample> Samples)> Read(string providerId)
    {
        lock (_gate)
            return Load().Where(i => i.Provider == providerId)
                .GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key, (IReadOnlyList<LimitSample>)g.Select(i => new LimitSample(i.At, i.Key, i.Short, i.Long)).ToList()))
                .ToList();
    }

    private List<Stored> Load()
    {
        if (_items is not null) return _items;
        try
        {
            _items = File.Exists(_path) ? JsonSerializer.Deserialize<List<Stored>>(File.ReadAllText(_path)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _items = new();
        }
        return _items;
    }

    private void Save(List<Stored> items)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(items));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("AiUsage", $"Limit history not saved: {e.GetType().Name}");
        }
    }
}
