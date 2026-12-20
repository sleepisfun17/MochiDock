using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MochiDock.Core;

/// <summary>One project's aggregated token usage for the AI usage card's expandable breakdown.</summary>
public sealed record AiProjectUsageRow(string ProjectName, long TodayTokens, long WeekTokens, double SharePercent);

/// <summary>
/// Pure path-decoding and top-N aggregation rules for grouping local CLI session logs by project.
/// </summary>
public static class AiProjectAttribution
{
    public const int DefaultMaxRows = 4;

    /// <summary>
    /// Converts a working directory path or Claude-encoded project folder name (e.g. <c>D--Project-MochiDock</c>)
    /// into a short display name.
    /// </summary>
    public static string ShortProjectName(string? pathOrEncoded)
    {
        if (string.IsNullOrWhiteSpace(pathOrEncoded)) return "Unknown";
        string cleaned = pathOrEncoded.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (cleaned.Contains(Path.DirectorySeparatorChar) || cleaned.Contains(Path.AltDirectorySeparatorChar))
        {
            string leaf = Path.GetFileName(cleaned);
            return string.IsNullOrWhiteSpace(leaf) ? cleaned : leaf;
        }

        // Claude encodes Windows/Unix paths with "--" (for example "D--Project-MochiDock").
        if (cleaned.Contains("--", StringComparison.Ordinal))
        {
            var parts = cleaned.Split('-', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[^1] : cleaned;
        }
        return cleaned;
    }

    /// <summary>
    /// Aggregates per-project totals, keeps the top <paramref name="maxRows"/> by 7-day tokens,
    /// and rolls any remainder into <c>Other</c>.
    /// </summary>
    public static IReadOnlyList<AiProjectUsageRow> Rollup(
        IEnumerable<(string Project, long TodayTokens, long WeekTokens)> entries,
        int maxRows = DefaultMaxRows)
    {
        var grouped = entries
            .Where(e => e.TodayTokens > 0 || e.WeekTokens > 0)
            .GroupBy(e => ShortProjectName(e.Project), StringComparer.OrdinalIgnoreCase)
            .Select(g => (
                Name: g.Key,
                Today: g.Sum(x => Math.Max(0, x.TodayTokens)),
                Week: g.Sum(x => Math.Max(0, x.WeekTokens))))
            .OrderByDescending(x => x.Week)
            .ThenByDescending(x => x.Today)
            .ToList();

        long totalWeek = grouped.Sum(x => x.Week);
        if (totalWeek <= 0) return Array.Empty<AiProjectUsageRow>();

        var rows = new List<AiProjectUsageRow>();
        var top = grouped.Take(Math.Max(1, maxRows)).ToList();
        foreach (var item in top)
        {
            rows.Add(new AiProjectUsageRow(
                item.Name,
                item.Today,
                item.Week,
                Math.Round(item.Week * 100.0 / totalWeek, 1)));
        }

        if (grouped.Count > top.Count)
        {
            long otherToday = grouped.Skip(top.Count).Sum(x => x.Today);
            long otherWeek = grouped.Skip(top.Count).Sum(x => x.Week);
            rows.Add(new AiProjectUsageRow(
                "Other",
                otherToday,
                otherWeek,
                Math.Round(otherWeek * 100.0 / totalWeek, 1)));
        }

        return rows;
    }
}
