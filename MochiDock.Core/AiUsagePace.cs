using System;
using System.Globalization;

namespace MochiDock.Core;

/// <summary>Pace calculation for one timed quota window.</summary>
public sealed record AiWindowPace(double ElapsedFraction, double DeltaPoints, DateTimeOffset? ProjectedRunOutAt)
{
    public bool IsDeficit => DeltaPoints > 0;
    public bool RunsOutEarly => ProjectedRunOutAt is not null;

    /// <summary>Compact caption for the progress bar, e.g. <c>+12% pace · runs out ~18:40</c> or <c>18% reserved</c>.</summary>
    public string Describe(DateTimeOffset now)
    {
        double mag = Math.Abs(DeltaPoints);
        string rounded = mag < 0.1 && mag > 0 ? "<0.1" : Math.Round(mag, 0).ToString("0", CultureInfo.InvariantCulture);
        if (!IsDeficit)
            return $"{rounded}% reserved";
        if (ProjectedRunOutAt is { } at)
        {
            var local = at.ToLocalTime();
            string when = local.Date == now.ToLocalTime().Date
                ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
                : local.ToString("MMM d HH:mm", CultureInfo.InvariantCulture);
            return $"+{rounded}% pace · out ~{when}";
        }
        return $"+{rounded}% ahead";
    }
}

/// <summary>Pure elapsed-time tick and straight-line burn-rate forecast math for AI usage windows.</summary>
public static class AiUsagePace
{
    /// <summary>Suppress run-out forecasts during the first 1/15th of a window to avoid noisy spikes.</summary>
    public const double MinElapsedFractionForForecast = 1.0 / 15.0;

    public static AiWindowPace? Compute(double usedRatio, TimeSpan? windowSpan, DateTimeOffset? renewsAt, DateTimeOffset now)
    {
        if (!double.IsFinite(usedRatio) || usedRatio < 0) return null;
        if (windowSpan is not { } span || span <= TimeSpan.Zero || renewsAt is not { } reset) return null;

        TimeSpan remaining = reset - now;
        if (remaining <= TimeSpan.Zero) return null;

        double elapsedFraction = 1.0 - Math.Clamp(remaining.TotalSeconds / span.TotalSeconds, 0.0, 1.0);
        double clampedUsed = Math.Clamp(usedRatio, 0.0, 1.0);
        double deltaPoints = (clampedUsed - elapsedFraction) * 100.0;

        DateTimeOffset? runOutAt = null;
        if (clampedUsed < 1.0 && elapsedFraction >= MinElapsedFractionForForecast)
        {
            double elapsedSeconds = elapsedFraction * span.TotalSeconds;
            double ratePerSecond = clampedUsed / elapsedSeconds;
            double projectedAtReset = clampedUsed + ratePerSecond * remaining.TotalSeconds;
            if (projectedAtReset > 1.0 && ratePerSecond > 0)
            {
                double secondsLeft = (1.0 - clampedUsed) / ratePerSecond;
                runOutAt = now + TimeSpan.FromSeconds(secondsLeft);
            }
        }

        return new AiWindowPace(elapsedFraction, deltaPoints, runOutAt);
    }
}
