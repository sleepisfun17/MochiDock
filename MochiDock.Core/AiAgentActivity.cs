using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>Live execution state of a local AI coding agent session.</summary>
public enum AiAgentState { Idle, Working, WaitingForInput }

/// <summary>One observed local AI agent session (CLI, IDE, or T3 Code).</summary>
public sealed record AiAgentSession(
    string SessionId,
    string ProviderId,
    string ProviderName,
    string SessionName,
    string Detail,
    AiAgentState State,
    DateTimeOffset SinceUtc);

/// <summary>A noteworthy agent state change worth surfacing in the capsule.</summary>
public enum AiAgentTransitionKind { Finished, NeedsInput }

public sealed record AiAgentTransition(AiAgentTransitionKind Kind, AiAgentSession Session);

/// <summary>
/// Pure transition tracker for live agent activity.
/// Suppresses initial-launch sessions so startup never chimes, emits <see cref="AiAgentTransitionKind.NeedsInput"/>
/// on entering <see cref="AiAgentState.WaitingForInput"/>, and emits <see cref="AiAgentTransitionKind.Finished"/>
/// only on an explicit <see cref="AiAgentState.Working"/> → <see cref="AiAgentState.Idle"/> transition.
/// </summary>
public sealed class AiAgentTransitionPolicy
{
    private readonly Dictionary<string, AiAgentSession> _previous = new(StringComparer.OrdinalIgnoreCase);
    private bool _primed;

    public IReadOnlyList<AiAgentTransition> Evaluate(IEnumerable<AiAgentSession> currentSessions)
    {
        var current = currentSessions
            .Where(s => !string.IsNullOrWhiteSpace(s.SessionId))
            .GroupBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        if (!_primed)
        {
            _primed = true;
            _previous.Clear();
            foreach (var (id, s) in current) _previous[id] = s;
            return Array.Empty<AiAgentTransition>();
        }

        var transitions = new List<AiAgentTransition>();
        foreach (var (id, now) in current)
        {
            _previous.TryGetValue(id, out var prev);
            var prevState = prev?.State ?? AiAgentState.Idle;

            if (now.State == AiAgentState.WaitingForInput && prevState != AiAgentState.WaitingForInput)
            {
                transitions.Add(new AiAgentTransition(AiAgentTransitionKind.NeedsInput, now));
            }
            else if (prevState == AiAgentState.Working && now.State == AiAgentState.Idle)
            {
                transitions.Add(new AiAgentTransition(AiAgentTransitionKind.Finished, now));
            }
        }

        // Transcript-based watchers omit idle sessions after their quiet window passes.
        foreach (var (id, prev) in _previous)
        {
            if (prev.State == AiAgentState.Working && !current.ContainsKey(id))
            {
                transitions.Add(new AiAgentTransition(AiAgentTransitionKind.Finished, prev with { State = AiAgentState.Idle }));
            }
        }

        _previous.Clear();
        foreach (var (id, s) in current) _previous[id] = s;
        return transitions;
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
}
