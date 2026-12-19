using System;

namespace MochiDock.Core;

/// <summary>How long to leave an AI usage endpoint alone after it answered "too many requests" (HTTP 429).</summary>
public static class AiUsageBackoff
{
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan[] Steps =
    {
        TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), Longest
    };

    /// <summary>
    /// The wait after the given number of 429s in a row (1 = first). The server's Retry-After wins when it is longer than the
    /// step, but never past <see cref="Longest"/>, so one odd header cannot silence a tool for hours.
    /// </summary>
    public static TimeSpan Delay(int consecutiveFailures, TimeSpan? retryAfter = null)
    {
        var step = Steps[Math.Clamp(consecutiveFailures, 1, Steps.Length) - 1];
        if (retryAfter is { } asked && asked > step) step = asked;
        return step > Longest ? Longest : step;
    }
}
