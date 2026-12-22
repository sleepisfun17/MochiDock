using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MochiDock.Core;

/// <summary>
/// Shapes of the AI usage history chart in a <c>width</c> x <c>height</c> box (y grows downwards, 0 to 100 % used). Each line is a list of
/// segments: it breaks where nothing was read for a while, so time without readings is not drawn as steady use.
/// </summary>
public sealed record AiLimitChartGeometry(
    IReadOnlyList<IReadOnlyList<ChartPoint>> ShortLine,
    IReadOnlyList<IReadOnlyList<ChartPoint>> LongLine,
    IReadOnlyList<double> WeeklyResets,
    IReadOnlyList<ChartPoint> LimitHits);

/// <summary>What the readings of one span add up to.</summary>
public sealed record AiLimitHistorySummary(int ShortHits, int LongHits, double ShortPeak, double LongPeak);

/// <summary>The 5-hour and 7-day limits over time, from the readings in ai-limit-history.json.</summary>
public static class AiLimitChart
{
    /// <summary>The spans to choose from, in days.</summary>
    public static readonly IReadOnlyList<int> Spans = new[] { 1, 7, 30 };
    public const int DefaultSpan = 7;

    /// <summary>Longer without a reading than this breaks the line. Readings come at least every 10 minutes while a tool is polled.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(45);

    // Providers round to whole percent, so 99.5 % and up is a spent limit; a fall of 5 points is a reset and not a correction.
    const double Spent = 0.995, ResetDrop = 0.05;

    public static string SpanLabel(int days) => days == 1 ? "24h" : $"{days}d";

    /// <summary>The readings of the last <paramref name="days"/> days, oldest first.</summary>
    public static IReadOnlyList<LimitSample> InSpan(IEnumerable<LimitSample> samples, int days, DateTimeOffset now) =>
        samples.Where(s => s.At <= now && now - s.At <= TimeSpan.FromDays(days)).OrderBy(s => s.At).ToList();

    /// <summary>Null with fewer than two readings in the span: there is nothing to draw yet.</summary>
    public static AiLimitChartGeometry? Build(IReadOnlyList<LimitSample> inSpan, int days, DateTimeOffset now, double width, double height)
    {
        if (inSpan.Count < 2 || width <= 0 || height <= 0) return null;
        double X(LimitSample s) => PositionOf(s, days, now) * width;
        double Y(double used) => height - 1 - Math.Clamp(used, 0, 1) * (height - 2);

        var shorts = new List<IReadOnlyList<ChartPoint>>();
        var longs = new List<IReadOnlyList<ChartPoint>>();
        List<ChartPoint> shortRun = new(), longRun = new();
        var resets = new List<double>();
        for (int i = 0; i < inSpan.Count; i++)
        {
            var s = inSpan[i];
            if (i > 0)
            {
                var before = inSpan[i - 1];
                if (s.At - before.At > MaxGap)
                {
                    shorts.Add(shortRun); longs.Add(longRun);
                    shortRun = new(); longRun = new();
                }
                if (before.Long - s.Long >= ResetDrop) resets.Add(X(s));
            }
            shortRun.Add(new(X(s), Y(s.Short)));
            longRun.Add(new(X(s), Y(s.Long)));
        }
        shorts.Add(shortRun); longs.Add(longRun);

        var hits = Hits(inSpan, s => s.Short).Concat(Hits(inSpan, s => s.Long)).OrderBy(s => s.At)
            .Select(s => new ChartPoint(X(s), Y(1))).Distinct().ToList();
        return new(shorts, longs, resets, hits);
    }

    // The first reading of each time a limit was used up; it counts again only after a reset.
    static IEnumerable<LimitSample> Hits(IReadOnlyList<LimitSample> samples, Func<LimitSample, double> used)
    {
        bool spent = false;
        foreach (var s in samples)
        {
            bool now = used(s) >= Spent;
            if (now && !spent) yield return s;
            spent = now || (spent && used(s) > Spent - ResetDrop);
        }
    }

    public static AiLimitHistorySummary Summarize(IReadOnlyList<LimitSample> inSpan) => inSpan.Count == 0
        ? new(0, 0, 0, 0)
        : new(Hits(inSpan, s => s.Short).Count(), Hits(inSpan, s => s.Long).Count(), inSpan.Max(s => s.Short), inSpan.Max(s => s.Long));

    /// <summary>"Hit the 5h limit 2× · weekly peak 71%".</summary>
    public static string Describe(AiLimitHistorySummary s)
    {
        string five = s.ShortHits > 0 ? $"Hit the 5h limit {s.ShortHits}×" : $"5h peak {Percent(s.ShortPeak)}";
        string week = s.LongHits > 0 ? $"weekly limit {s.LongHits}×" : $"weekly peak {Percent(s.LongPeak)}";
        return $"{five} · {week}";
    }

    /// <summary>The reading closest to a pointer at <paramref name="position"/> (0 left to 1 right), or null when none is within 4 % of the span.</summary>
    public static LimitSample? Nearest(IReadOnlyList<LimitSample> inSpan, int days, DateTimeOffset now, double position)
    {
        var nearest = inSpan.MinBy(s => Math.Abs(PositionOf(s, days, now) - position));
        return nearest is not null && Math.Abs(PositionOf(nearest, days, now) - position) <= 0.04 ? nearest : null;
    }

    public static double PositionOf(LimitSample s, int days, DateTimeOffset now) => 1 - (now - s.At) / TimeSpan.FromDays(days);

    /// <summary>"12/21 14:20 · 5h 62% · weekly 18%" in the user's date format and local time.</summary>
    public static string PointText(LimitSample s)
    {
        var at = s.At.ToLocalTime().DateTime;
        return $"{DateDisplay.Short(at)} {at:HH:mm} · 5h {Percent(s.Short)} · weekly {Percent(s.Long)}";
    }

    // 100% only for a limit that counts as used up.
    static string Percent(double used) =>
        (used >= Spent ? 100 : Math.Min(99, Math.Round(Math.Clamp(used, 0, 1) * 100))).ToString("0", CultureInfo.InvariantCulture) + "%";
}
