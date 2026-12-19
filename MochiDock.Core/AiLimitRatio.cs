using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MochiDock.Core;

/// <summary>One reading of a short (5 hour) and a long (7 day) limit that belong together, as shares 0..1 spent.</summary>
public sealed record LimitSample(DateTimeOffset At, string Key, double Short, double Long);

/// <summary>What one full short window costs of the long limit, measured from the user's own readings.</summary>
public sealed record LimitRatioEstimate(double WeeklyShare, double WindowsPerWeek, double WindowsLeft);

/// <summary>
/// Measures how much of the weekly limit one full 5-hour window costs. Between two readings taken close together with
/// no reset in between, both limits rise while work happens; the total weekly rise divided by the total 5-hour rise is
/// the answer. Percentages are rounded by the providers, so the rises are added up over a week before a figure is shown.
/// </summary>
public static class AiLimitRatio
{
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Lookback = TimeSpan.FromDays(7);
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>The 5-hour rise (as a share of a full window) that must be seen before a figure is shown.</summary>
    public const double MinShortProgress = 0.30;

    /// <summary>
    /// Matches each tool's 5-hour bar with its 7-day bar. A label is either the span alone ("5 hours") or "Group, span";
    /// the group is the key, empty when there is none. Bars with no partner (Opus, 7 days) are left out.
    /// </summary>
    public static IReadOnlyList<(string Key, double Short, double Long)> Pair(IEnumerable<(string Label, double Used)> bars)
    {
        var shorts = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var longs = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (label, used) in bars)
        {
            if (Split(label, UsageLabels.FiveHours) is { } s) shorts[s] = used;
            else if (Split(label, UsageLabels.SevenDays) is { } l) longs[l] = used;
        }
        return shorts.Where(p => longs.ContainsKey(p.Key)).Select(p => (p.Key, p.Value, longs[p.Key])).ToList();
    }

    private static string? Split(string label, string span)
    {
        if (string.Equals(label, span, StringComparison.OrdinalIgnoreCase)) return "";
        string tail = ", " + span;
        return label.EndsWith(tail, StringComparison.OrdinalIgnoreCase) ? label[..^tail.Length] : null;
    }

    /// <summary>True when the new sample adds nothing over the last one and is too recent to be needed as a heartbeat.</summary>
    public static bool IsRedundant(LimitSample? last, LimitSample next) =>
        last is not null && last.Short == next.Short && last.Long == next.Long && next.At - last.At < Heartbeat;

    /// <summary>Drops samples older than the retention period.</summary>
    public static List<LimitSample> Prune(IEnumerable<LimitSample> samples, DateTimeOffset now) =>
        samples.Where(s => now - s.At <= Retention).OrderBy(s => s.At).ToList();

    /// <summary>
    /// The estimate for one key from its samples, or null while there is not enough movement. Pairs that span a reset (a
    /// bar went down), a long pause (readings further apart than MaxGap) or the past week are skipped.
    /// </summary>
    public static LimitRatioEstimate? Estimate(IReadOnlyList<LimitSample> samples, double currentLong, DateTimeOffset now)
    {
        double shortRise = 0, longRise = 0;
        var ordered = samples.OrderBy(s => s.At).ToList();
        for (int i = 1; i < ordered.Count; i++)
        {
            var before = ordered[i - 1];
            var after = ordered[i];
            if (now - after.At > Lookback || after.At - before.At > MaxGap) continue;
            if (after.Short < before.Short || after.Long < before.Long) continue;
            shortRise += after.Short - before.Short;
            longRise += after.Long - before.Long;
        }
        if (shortRise < MinShortProgress || longRise <= 0) return null;
        double share = longRise / shortRise;
        double left = Math.Clamp(1.0 - currentLong, 0, 1) / share;
        return new LimitRatioEstimate(share, 1.0 / share, left);
    }

    /// <summary>The card line, for example "5h ≈ 9% of weekly · 3.1 full windows left".</summary>
    public static string Describe(LimitRatioEstimate estimate, string group = "")
    {
        double pct = estimate.WeeklyShare * 100.0;
        string share = pct < 10 ? pct.ToString("0.0", CultureInfo.InvariantCulture) : Math.Round(pct).ToString("0", CultureInfo.InvariantCulture);
        double left = estimate.WindowsLeft;
        string windows = left < 10 ? left.ToString("0.0", CultureInfo.InvariantCulture) : Math.Round(left).ToString("0", CultureInfo.InvariantCulture);
        string prefix = group.Length == 0 ? "" : group + ": ";
        return $"{prefix}5h ≈ {share}% of weekly · {windows} full windows left";
    }
}
