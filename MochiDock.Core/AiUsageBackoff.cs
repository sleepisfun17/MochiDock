using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>Persisted backoff state for one AI provider/account.</summary>
public sealed record AiBackoffEntry(int Failures, DateTimeOffset BlockedUntil);

/// <summary>How long to leave an AI usage endpoint alone after it answered "too many requests" (HTTP 429).</summary>
public static class AiUsageBackoff
{
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ClaudeMinAttemptFloor = TimeSpan.FromMinutes(5);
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

    /// <summary>Serializes active (non-expired) backoff entries so restarts respect server 429 deadlines.</summary>
    public static string Serialize(IReadOnlyDictionary<string, AiBackoffEntry> entries, DateTimeOffset now)
    {
        var active = entries
            .Where(kv => kv.Value.BlockedUntil > now && !string.IsNullOrWhiteSpace(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        return JsonSerializer.Serialize(new SavedBackoff(1, active));
    }

    /// <summary>Parses persisted backoff state, dropping expired or malformed entries. Never throws.</summary>
    public static Dictionary<string, AiBackoffEntry> Parse(string? json, DateTimeOffset now)
    {
        var result = new Dictionary<string, AiBackoffEntry>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            var saved = JsonSerializer.Deserialize<SavedBackoff>(json);
            if (saved is not { Version: 1, Entries: { } entries }) return result;
            foreach (var (key, entry) in entries)
            {
                if (string.IsNullOrWhiteSpace(key) || entry is null) continue;
                if (entry.BlockedUntil > now)
                    result[key] = new AiBackoffEntry(Math.Max(1, entry.Failures), entry.BlockedUntil);
            }
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException)
        {
        }
        return result;
    }

    private sealed record SavedBackoff(int Version, Dictionary<string, AiBackoffEntry>? Entries);
}
