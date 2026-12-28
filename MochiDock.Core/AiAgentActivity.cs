using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>Live execution state of a local AI coding agent session.</summary>
public enum AiAgentState
{
    /// <summary>The request was answered.</summary>
    Idle,
    Working,
    WaitingForInput,
    /// <summary>The reply is there, but a job it started is still running and will wake the agent again.</summary>
    Background,
    /// <summary>The user canceled it, or it went silent: over, but not finished.</summary>
    Stopped,
    /// <summary>It ended with an error.</summary>
    Failed,
}

/// <summary>One observed local AI agent session (CLI, IDE, or T3 Code). <paramref name="SinceUtc"/> is when the current request started.</summary>
public sealed record AiAgentSession(
    string SessionId,
    string ProviderId,
    string ProviderName,
    string SessionName,
    string Detail,
    AiAgentState State,
    DateTimeOffset SinceUtc)
{
    /// <summary>The chat title. Shown only on hover and in the opened session list: it can tell others what is being worked on.</summary>
    public string Title { get; init; } = "";
    /// <summary>The process it runs in, when the tool says so.</summary>
    public int? ProcessId { get; init; }
    /// <summary>What it does right now, while it is <see cref="AiAgentState.Working"/>.</summary>
    public AiAgentStep Step { get; init; }

    public bool IsWorking => State is AiAgentState.Working or AiAgentState.Background;
    public bool IsActive => IsWorking || State == AiAgentState.WaitingForInput;
}

/// <summary>A noteworthy agent state change worth surfacing in the capsule.</summary>
public enum AiAgentTransitionKind { Finished, NeedsInput, Failed }

/// <param name="Worked">How long the request took.</param>
public sealed record AiAgentTransition(AiAgentTransitionKind Kind, AiAgentSession Session, TimeSpan Worked);

/// <summary>
/// Pure transition tracker for live agent activity. Sessions already there at launch are not announced. "Finished" needs a session
/// that was working and now says <see cref="AiAgentState.Idle"/>: one that disappears, or stops for another reason, is never announced as finished.
/// </summary>
public sealed class AiAgentTransitionPolicy
{
    private readonly Dictionary<string, AiAgentSession> _previous = new(StringComparer.OrdinalIgnoreCase);
    private bool _primed;

    public IReadOnlyList<AiAgentTransition> Evaluate(IEnumerable<AiAgentSession> currentSessions, DateTimeOffset now)
    {
        var current = currentSessions
            .Where(s => !string.IsNullOrWhiteSpace(s.SessionId))
            .GroupBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var transitions = new List<AiAgentTransition>();
        if (_primed)
        {
            foreach (var session in current)
            {
                if (Change(_previous.GetValueOrDefault(session.SessionId), session) is not { } kind) continue;
                var worked = now - session.SinceUtc;
                transitions.Add(new AiAgentTransition(kind, session, worked > TimeSpan.Zero ? worked : TimeSpan.Zero));
            }
        }

        _primed = true;
        _previous.Clear();
        foreach (var session in current) _previous[session.SessionId] = session;
        return transitions;
    }

    private static AiAgentTransitionKind? Change(AiAgentSession? before, AiAgentSession now)
    {
        if (before?.State == now.State) return null;
        if (now.State == AiAgentState.WaitingForInput) return AiAgentTransitionKind.NeedsInput;
        // A question can be answered so quickly that no "working" is seen before the end.
        if (now.State == AiAgentState.Idle && before is { State: AiAgentState.Working or AiAgentState.WaitingForInput }) return AiAgentTransitionKind.Finished;
        if (now.State == AiAgentState.Failed && before is { IsActive: true }) return AiAgentTransitionKind.Failed;
        return null;   // from Background to Idle: the job it waited for never came back, so there is nothing new to tell
    }

    public void Reset()
    {
        _previous.Clear();
        _primed = false;
    }

    /// <summary>
    /// Classifies a single Codex rollout JSONL line into an agent state, or null for bookkeeping lines.
    /// </summary>
    public static AiAgentState? ClassifyCodexRolloutLine(string? line, TimeSpan age)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        if (line.Contains("\"turn_aborted\"", StringComparison.Ordinal) ||
            line.Contains("\"task_complete\"", StringComparison.Ordinal))
            return AiAgentState.Idle;

        if (line.Contains("\"function_call\"", StringComparison.Ordinal) ||
            line.Contains("\"local_shell_call\"", StringComparison.Ordinal) ||
            line.Contains("\"custom_tool_call\"", StringComparison.Ordinal))
            return age < TimeSpan.FromMinutes(10) ? AiAgentState.Working : AiAgentState.Idle;

        if (line.Contains("\"reasoning\"", StringComparison.Ordinal) ||
            line.Contains("\"function_call_output\"", StringComparison.Ordinal) ||
            line.Contains("\"task_started\"", StringComparison.Ordinal))
            return age < TimeSpan.FromMinutes(2) ? AiAgentState.Working : AiAgentState.Idle;

        if (line.Contains("\"agent_message\"", StringComparison.Ordinal))
            return age < TimeSpan.FromSeconds(6) ? AiAgentState.Working : AiAgentState.Idle;

        return null;
    }

    // A single step (a build, a long command, a long thought) can be silent for minutes.
    private static readonly TimeSpan AntigravityStepLimit = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AntigravityThoughtLimit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Parses the tail of an Antigravity / T3 Code <c>transcript.jsonl</c> into an agent state, or null when it has no readable step.
    /// Only a reply without tool calls is the end; a long silence ends as <see cref="AiAgentState.Stopped"/>, which is not announced.
    /// </summary>
    public static AiAgentState? ClassifyAntigravityTail(string? tail, TimeSpan quiet)
    {
        if (string.IsNullOrWhiteSpace(tail)) return null;

        var lines = tail.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool sawLaterRecord = false;
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            string line = lines[i];
            if (!line.StartsWith('{')) continue;

            if (line.Contains("\"PLANNER_RESPONSE\"", StringComparison.Ordinal))
            {
                bool hasToolCalls = line.Contains("\"tool_calls\":[{", StringComparison.Ordinal) ||
                                    line.Contains("\"tool_calls\": [{", StringComparison.Ordinal);
                if (!sawLaterRecord)
                {
                    if (line.Contains("\"ask_question\"", StringComparison.Ordinal) ||
                        line.Contains("\"RequestFeedback\":true", StringComparison.Ordinal) ||
                        line.Contains("\"RequestFeedback\": true", StringComparison.Ordinal))
                        return AiAgentState.WaitingForInput;
                    if (line.Contains("\"status\":\"ERROR\"", StringComparison.Ordinal)) return AiAgentState.Failed;
                    if (!hasToolCalls) return AiAgentState.Idle;
                }
                return Busy(hasToolCalls && !sawLaterRecord ? AntigravityStepLimit : AntigravityThoughtLimit);
            }

            if (line.Contains("\"USER_INPUT\"", StringComparison.Ordinal)) return Busy(AntigravityThoughtLimit);

            sawLaterRecord = true;
        }
        return null;

        AiAgentState Busy(TimeSpan limit) => quiet < limit ? AiAgentState.Working : AiAgentState.Stopped;
    }
}
