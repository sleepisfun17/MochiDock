using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>Aggregated local CLI token counts (input, output, cached) for a time window.</summary>
public readonly record struct AiTokenTotals(long InputTokens, long OutputTokens, long CachedTokens)
{
    public long Total => InputTokens + OutputTokens;
    public bool HasAny => InputTokens > 0 || OutputTokens > 0 || CachedTokens > 0;

    public AiTokenTotals Add(AiTokenTotals other) =>
        new(InputTokens + other.InputTokens, OutputTokens + other.OutputTokens, CachedTokens + other.CachedTokens);
}

/// <summary>
/// Pure JSONL token-usage parsers and compact formatters for local CLI session logs (Claude Code, Codex, Antigravity/T3).
/// </summary>
public static class AiTokenUsage
{
    public static string FormatCompact(long count)
    {
        if (count < 0) count = 0;
        if (count < 1_000) return count.ToString(CultureInfo.InvariantCulture);
        if (count < 10_000) return (count / 1_000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k";
        if (count < 1_000_000) return Math.Round(count / 1_000.0).ToString("0", CultureInfo.InvariantCulture) + "k";
        return (count / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture) + "M";
    }

    public static string FormatSummary(AiTokenTotals today, AiTokenTotals week)
    {
        if (today.HasAny)
            return $"Tokens today: {FormatCompact(today.InputTokens)} in · {FormatCompact(today.OutputTokens)} out";
        if (week.HasAny)
            return $"Tokens (7d): {FormatCompact(week.InputTokens)} in · {FormatCompact(week.OutputTokens)} out";
        return "";
    }

    /// <summary>
    /// Adds up one log file's token lines into a today total and a 7-day total. A line without a timestamp counts at the file's
    /// write time. A parsed line with a Key (Claude's message id) counts once per file, because Claude Code repeats a message's
    /// full usage on each of its content-block lines.
    /// </summary>
    public static (AiTokenTotals Today, AiTokenTotals Week) SumLines(
        IEnumerable<string> lines,
        Func<string, (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)?> parser,
        DateTime fileWriteUtc, DateTime todayStartUtc, DateTime weekCutoffUtc)
    {
        var today = default(AiTokenTotals);
        var week = default(AiTokenTotals);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (parser(line) is not { } parsed || (parsed.Key is { } key && !seen.Add(key))) continue;
            var tsUtc = parsed.Timestamp?.UtcDateTime ?? fileWriteUtc;
            if (tsUtc >= weekCutoffUtc) week = week.Add(parsed.Tokens);
            if (tsUtc >= todayStartUtc) today = today.Add(parsed.Tokens);
        }
        return (today, week);
    }

    /// <summary>Parses a Claude Code JSONL line for message.usage.{input_tokens, output_tokens, cache_read_input_tokens}.</summary>
    public static (DateTimeOffset? Timestamp, AiTokenTotals Tokens)? ParseClaudeLine(string line) =>
        ParseClaudeEntry(line) is { } entry ? (entry.Timestamp, entry.Tokens) : null;

    /// <summary>
    /// Like <see cref="ParseClaudeLine"/>, plus the assistant message id. Claude Code writes one log line per content block of
    /// a message, each repeating the message's full usage, so callers must count each MessageId once per file (null when absent).
    /// </summary>
    public static (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? MessageId)? ParseClaudeEntry(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || !line.Contains("tokens", StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            DateTimeOffset? ts = ReadTimestamp(root, "timestamp");
            JsonElement usage;
            string? messageId = null;
            if (root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.Object && msg.TryGetProperty("usage", out usage) && usage.ValueKind == JsonValueKind.Object)
            {
                if (msg.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String) messageId = id.GetString();
            }
            else if (!root.TryGetProperty("usage", out usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            long input = ReadLong(usage, "input_tokens");
            long output = ReadLong(usage, "output_tokens");
            long cached = ReadLong(usage, "cache_read_input_tokens") + ReadLong(usage, "cache_creation_input_tokens");
            var totals = new AiTokenTotals(input, output, cached);
            return totals.HasAny ? (ts, totals, messageId) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Parses a Codex rollout JSONL line for token_count / last_token_usage events.</summary>
    public static (DateTimeOffset? Timestamp, AiTokenTotals Tokens)? ParseCodexLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || !line.Contains("token", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            DateTimeOffset? ts = ReadTimestamp(root, "timestamp");
            if (root.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object &&
                payload.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object &&
                info.TryGetProperty("last_token_usage", out var last) && last.ValueKind == JsonValueKind.Object)
            {
                long input = ReadLong(last, "input_tokens");
                long output = ReadLong(last, "output_tokens");
                long cached = ReadLong(last, "cached_input_tokens");
                var totals = new AiTokenTotals(input, output, cached);
                return totals.HasAny ? (ts, totals) : null;
            }
            return null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Parses a generic Antigravity / T3 JSONL transcript line for usage / tokenUsage fields.</summary>
    public static (DateTimeOffset? Timestamp, AiTokenTotals Tokens)? ParseAntigravityLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || (!line.Contains("token", StringComparison.OrdinalIgnoreCase) && !line.Contains("usage", StringComparison.OrdinalIgnoreCase)))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            DateTimeOffset? ts = ReadTimestamp(root, "timestamp") ?? ReadTimestamp(root, "createdAt");
            JsonElement usage = default;
            bool found = (root.TryGetProperty("usage", out usage) && usage.ValueKind == JsonValueKind.Object)
                      || (root.TryGetProperty("tokenUsage", out usage) && usage.ValueKind == JsonValueKind.Object)
                      || (root.TryGetProperty("usageMetadata", out usage) && usage.ValueKind == JsonValueKind.Object);
            if (!found) return null;

            long input = ReadLong(usage, "inputTokens") + ReadLong(usage, "input_tokens") + ReadLong(usage, "promptTokenCount");
            long output = ReadLong(usage, "outputTokens") + ReadLong(usage, "output_tokens") + ReadLong(usage, "candidatesTokenCount");
            long cached = ReadLong(usage, "cachedTokens") + ReadLong(usage, "cachedContentTokenCount");
            var totals = new AiTokenTotals(input, output, cached);
            return totals.HasAny ? (ts, totals) : null;
        }
        catch (JsonException) { return null; }
    }

    private static DateTimeOffset? ReadTimestamp(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop)) return null;
        if (prop.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(prop.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
            return dto;
        return null;
    }

    private static long ReadLong(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var v) && v > 0 ? v : 0;
}
