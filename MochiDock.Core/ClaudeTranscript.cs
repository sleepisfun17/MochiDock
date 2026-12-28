using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>What Claude Code itself says about a running session (<c>~/.claude/sessions/&lt;pid&gt;.json</c>).</summary>
public enum ClaudeSessionStatus { Unknown, Busy, Waiting, Idle }

/// <summary>
/// Follows one Claude Code session log line by line. Reading each new line once (instead of a fixed tail of the file) matters: single
/// lines are often larger than any reasonable tail, and a tail without a readable line used to look like a finished session.
/// </summary>
public sealed partial class ClaudeTranscript
{
    private enum Phase { Unknown, Working, Ended, Failed, Stopped }

    // The last lines of one reply are written a few seconds apart.
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(4);
    // After a reply Claude Code can still be busy for a moment (stop hooks); it is not waited for longer than this.
    private static readonly TimeSpan BusyAfterReply = TimeSpan.FromMinutes(1);
    // Without Claude Code's own status a silent session is given up on, without a "finished".
    private static readonly TimeSpan SilentTool = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan SilentReply = TimeSpan.FromMinutes(5);
    // A job started in this turn holds the "finished" back, but not forever: it may be a server that never ends.
    private static readonly TimeSpan BackgroundJobLimit = TimeSpan.FromMinutes(30);

    private readonly HashSet<string> _questions = new(StringComparer.Ordinal);
    private readonly List<(string Id, AiAgentStep Step)> _tools = [];   // still running, the newest last
    private readonly Dictionary<string, DateTimeOffset> _jobs = new(StringComparer.Ordinal);
    private Phase _phase;

    /// <summary>When the request being worked on was sent; null when that is further back than what was read.</summary>
    public DateTimeOffset? TurnStartedAt { get; private set; }
    public DateTimeOffset? LastActivityAt { get; private set; }
    /// <summary>The project folder.</summary>
    public string? Folder { get; private set; }
    public string? Title { get; private set; }
    /// <summary>The newest tool that still runs; without one it thinks or writes its reply.</summary>
    public AiAgentStep Step => _tools.Count > 0 ? _tools[^1].Step : _phase == Phase.Working ? AiAgentStep.Thinking : AiAgentStep.Unknown;
    /// <summary>The last request ended because the usage limit was reached.</summary>
    public bool HitUsageLimit { get; private set; }

    [GeneratedRegex("<task-id>([^<]+)</task-id>")]
    private static partial Regex TaskId();

    /// <summary>Lines that cannot matter are skipped without parsing them: some are megabytes.</summary>
    private static bool Matters(ReadOnlySpan<byte> line)
    {
        if (line.Length < 2 || line[0] != '{') return false;
        if (line.StartsWith("{\"type\":\"api-"u8)) return false;
        return line.IndexOf("\"type\":\"assistant\""u8) >= 0 || line.IndexOf("\"type\":\"user\""u8) >= 0 ||
               line.IndexOf("<task-id>"u8) >= 0 || line.IndexOf("-title\""u8) >= 0;
    }

    public void Read(string line) => Read(Encoding.UTF8.GetBytes(line));

    public void Read(ReadOnlyMemory<byte> line)
    {
        if (!Matters(line.Span)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            Read(doc.RootElement);
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }   // a field with another type than expected
    }

    private void Read(JsonElement root)
    {
        if (root.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True) return;
        var at = Text(root, "timestamp") is { } stamp && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed : (DateTimeOffset?)null;
        switch (Text(root, "type"))
        {
            case "custom-title": Title = Text(root, "customTitle") ?? Title; break;
            case "ai-title": Title ??= Text(root, "aiTitle"); break;
            case "queue-operation":
                // The agent goes on a moment later: until then this is not the end either.
                if (EndJobs(Text(root, "content"))) LastActivityAt = at ?? LastActivityAt;
                break;
            case "attachment" when root.TryGetProperty("attachment", out var attachment) && Text(attachment, "commandMode") == "task-notification":
                EndJobs(attachment.TryGetProperty("prompt", out var prompt) ? prompt.ToString() : null);
                break;
            case "assistant": Folder ??= Text(root, "cwd"); Assistant(root, at); break;
            case "user": Folder ??= Text(root, "cwd"); User(root, at); break;
        }
    }

    private void Assistant(JsonElement root, DateTimeOffset? at)
    {
        if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return;
        LastActivityAt = at ?? LastActivityAt;
        if (root.TryGetProperty("isApiErrorMessage", out var error) && error.ValueKind == JsonValueKind.True)
        {
            _phase = Phase.Failed;
            HitUsageLimit = Text(root, "error") == "rate_limit";
            Settled();
            return;
        }
        foreach (var block in Blocks(message))
        {
            if (Text(block, "type") != "tool_use" || Text(block, "id") is not { } id) continue;
            if (!_tools.Exists(t => t.Id == id)) _tools.Add((id, AiAgentSteps.OfTool(Text(block, "name"))));
            if (Text(block, "name") is "AskUserQuestion" or "ExitPlanMode") _questions.Add(id);
        }
        // No reason yet means that the reply is still being written.
        bool ended = Text(message, "stop_reason") is { Length: > 0 } reason && reason is not ("tool_use" or "pause_turn");
        _phase = ended ? Phase.Ended : Phase.Working;
        if (ended) Settled();
    }

    private void User(JsonElement root, DateTimeOffset? at)
    {
        if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return;
        bool results = false;
        foreach (var block in Blocks(message))
        {
            if (Text(block, "type") != "tool_result") continue;
            results = true;
            if (Text(block, "tool_use_id") is { } id) { _tools.RemoveAll(t => t.Id == id); _questions.Remove(id); }
        }
        if (results)
        {
            LastActivityAt = at ?? LastActivityAt;
            if (root.TryGetProperty("toolUseResult", out var result) && result.ValueKind == JsonValueKind.Object) StartJob(result, at);
            if (_phase is not (Phase.Stopped or Phase.Failed)) _phase = Phase.Working;
            return;
        }

        string text = message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
            ? content.GetString() ?? "" : Blocks(message).Select(b => Text(b, "text")).FirstOrDefault(t => t != null) ?? "";
        if (text.StartsWith("[Request interrupted", StringComparison.Ordinal))
        {
            LastActivityAt = at ?? LastActivityAt;
            _phase = Phase.Stopped;
            Settled();
            return;
        }
        if (root.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.Object && Text(origin, "kind") == "task-notification")
        {
            // Claude Code goes on by itself: still the same request.
            EndJobs(text);
            LastActivityAt = at ?? LastActivityAt;
            _phase = Phase.Working;
            return;
        }
        if (IsTrue(root, "isMeta") || IsTrue(root, "isCompactSummary") || text.StartsWith("<local-command", StringComparison.Ordinal)) return;
        LastActivityAt = at ?? LastActivityAt;
        if (_phase != Phase.Working) TurnStartedAt = at;
        HitUsageLimit = false;
        _phase = Phase.Working;
    }

    private void Settled()
    {
        _tools.Clear();
        _questions.Clear();
    }

    private void StartJob(JsonElement result, DateTimeOffset? at)
    {
        string? id = Text(result, "backgroundTaskId") ?? (IsTrue(result, "isAsync") ? Text(result, "agentId") : null);
        if (id is { Length: > 0 }) _jobs[id] = at ?? LastActivityAt ?? DateTimeOffset.MinValue;
    }

    private bool EndJobs(string? text)
    {
        bool any = false;
        if (text is null) return any;
        foreach (Match match in TaskId().Matches(text)) any |= _jobs.Remove(match.Groups[1].Value);
        return any;
    }

    /// <summary>Jobs that were started for the current request. Older ones (a server left running) do not hold it back.</summary>
    private int OpenJobs(DateTimeOffset now) =>
        _jobs.Values.Count(start => (TurnStartedAt is not { } turn || start >= turn) && now - start < BackgroundJobLimit);

    /// <summary>The state now, or null when nothing readable was seen yet: that never counts as finished.</summary>
    /// <param name="statusSince">When Claude Code last changed <paramref name="status"/>.</param>
    /// <param name="writtenAt">When the log was last written, for lines without a time.</param>
    public AiAgentState? State(DateTimeOffset now, DateTimeOffset writtenAt, ClaudeSessionStatus status = ClaudeSessionStatus.Unknown, DateTimeOffset? statusSince = null)
    {
        var last = LastActivityAt ?? writtenAt;
        var quiet = now - last;
        // "Idle" from before the newest line says nothing about that line.
        bool idleNow = status == ClaudeSessionStatus.Idle && statusSince is { } since && since >= last && quiet >= Settle;
        if (status == ClaudeSessionStatus.Waiting) return AiAgentState.WaitingForInput;
        switch (_phase)
        {
            case Phase.Working when idleNow: return AiAgentState.Stopped;
            case Phase.Working when _questions.Count > 0: return AiAgentState.WaitingForInput;
            case Phase.Working when status == ClaudeSessionStatus.Busy: return AiAgentState.Working;
            case Phase.Working: return now - writtenAt < (_tools.Count > 0 ? SilentTool : SilentReply) ? AiAgentState.Working : AiAgentState.Stopped;
            case Phase.Ended:
                if (quiet < Settle) return AiAgentState.Working;
                if (OpenJobs(now) > 0) return AiAgentState.Background;
                return status == ClaudeSessionStatus.Busy && quiet < BusyAfterReply ? AiAgentState.Working : AiAgentState.Idle;
            case Phase.Failed: return AiAgentState.Failed;
            case Phase.Stopped: return AiAgentState.Stopped;
            default: return status == ClaudeSessionStatus.Busy ? AiAgentState.Working : null;
        }
    }

    public static ClaudeSessionStatus ParseStatus(string? status) => status switch
    {
        "busy" => ClaudeSessionStatus.Busy,
        "waiting" => ClaudeSessionStatus.Waiting,
        "idle" => ClaudeSessionStatus.Idle,
        _ => ClaudeSessionStatus.Unknown,
    };

    private static IEnumerable<JsonElement> Blocks(JsonElement message) =>
        message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array
            ? content.EnumerateArray().Where(b => b.ValueKind == JsonValueKind.Object) : [];

    private static bool IsTrue(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
