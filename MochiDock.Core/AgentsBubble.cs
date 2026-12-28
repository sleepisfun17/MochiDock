using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>How the capsule shows the running AI agents.</summary>
/// <remarks><see cref="Bubble"/> is the logo inside the capsule ("Logo" in Settings); the saved name is from 0.35.0, when it was a bubble beside it.</remarks>
public enum AgentIndicatorStyle { Off, Dot, Bubble }

public enum AgentsBubbleMode { Idle, Working, NeedsInput }

/// <summary>What the capsule (and the companion's bubble) shows of the running agents. <paramref name="ProviderIds"/>: whose logos, at most <see cref="AgentsBubble.MaxIcons"/>.</summary>
public sealed record AgentsBubbleState(AgentsBubbleMode Mode, string Label, IReadOnlyList<string> ProviderIds, int Waiting, int Working)
{
    /// <summary>The logos of only those that need the user.</summary>
    public IReadOnlyList<string> WaitingProviderIds { get; init; } = [];

    /// <summary>What the one working agent does; with several, or while one asks, <see cref="AiAgentStep.Unknown"/>.</summary>
    public AiAgentStep Step { get; init; }

    public static AgentsBubbleState Idle { get; } = new(AgentsBubbleMode.Idle, "", [], 0, 0);

    public NoticeTone Tone => Mode == AgentsBubbleMode.NeedsInput ? NoticeTone.Attention : NoticeTone.Good;
}

/// <summary>What the capsule, the companion's bubble and the session list show of the running agents. Pure.</summary>
public static class AgentsBubble
{
    public const int MaxIcons = 3;
    /// <summary>A request that runs longer than this may be a leftover, so it can be dismissed.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>The saved setting; anything unknown is the default.</summary>
    public static AgentIndicatorStyle ParseStyle(string? text) =>
        Enum.TryParse<AgentIndicatorStyle>(text, ignoreCase: true, out var style) && Enum.IsDefined(style) ? style : AgentIndicatorStyle.Bubble;

    /// <summary>Those that need the user first, then those that work; the one that started first leads.</summary>
    public static IReadOnlyList<AiAgentSession> Order(IEnumerable<AiAgentSession> sessions) => sessions
        .Where(s => s.IsActive)
        .OrderBy(s => s.State == AiAgentState.WaitingForInput ? 0 : 1)
        .ThenBy(s => s.SinceUtc)
        .ThenBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
        .ToList();

    public static AgentsBubbleState Build(IEnumerable<AiAgentSession> sessions)
    {
        var active = Order(sessions);
        if (active.Count == 0) return AgentsBubbleState.Idle;
        int waiting = active.Count(s => s.State == AiAgentState.WaitingForInput);
        int working = active.Count - waiting;
        string label = (waiting, working) switch
        {
            (0, 1) => $"{ShortName(active[0])} · working",
            (0, _) => $"{working} working",
            (1, 0) => $"{ShortName(active[0])} · needs you",
            (_, 0) => $"{waiting} need you",
            _ => $"{waiting} {(waiting == 1 ? "needs" : "need")} you · {working} working",
        };
        return new AgentsBubbleState(waiting > 0 ? AgentsBubbleMode.NeedsInput : AgentsBubbleMode.Working, label, Providers(active), waiting, working)
        {
            WaitingProviderIds = Providers(active.Where(s => s.State == AiAgentState.WaitingForInput)),
            Step = waiting == 0 && working == 1 ? active[0].Step : AiAgentStep.Unknown,
        };
    }

    private static List<string> Providers(IEnumerable<AiAgentSession> sessions) =>
        sessions.Select(s => s.ProviderId).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxIcons).ToList();

    /// <summary>The few words inside the capsule, where the logo already says who.</summary>
    /// <param name="step">The step to show for one working agent (see <see cref="AgentStepHold"/>); null shows words only when an agent needs the user.</param>
    public static string CapsuleLabel(AgentsBubbleState state, AiAgentStep? step = null) => state switch
    {
        { Waiting: 1 } => "needs you",
        { Waiting: > 1 } => $"{state.Waiting} need you",
        { Working: 0 } => "",
        _ when step is null => "",
        { Working: 1 } => AiAgentSteps.Word(step.Value),
        _ => $"{state.Working} working",
    };

    /// <summary>One more agent asks: the bubble draws attention to itself once.</summary>
    public static bool ShouldPop(AgentsBubbleState before, AgentsBubbleState now) => now.Waiting > before.Waiting;

    public static string Badge(AiAgentSession session) => session.State switch
    {
        AiAgentState.WaitingForInput => "Needs input",
        AiAgentState.Background => "Background job",
        _ => AiAgentSteps.Word(session.Step),
    };

    /// <summary>How long the current request runs, in the words of the notices.</summary>
    public static string Elapsed(AiAgentSession session, DateTimeOffset now) => AiAgentNotices.Duration(now - session.SinceUtc);

    public static bool CanDismiss(AiAgentSession session, DateTimeOffset now) =>
        session.State is AiAgentState.WaitingForInput or AiAgentState.Background || now - session.SinceUtc >= StaleAfter;

    /// <summary>"MochiDock · Fix the clock": the project and the chat title, as far as they are known.</summary>
    public static string Subject(AiAgentSession session) =>
        string.Join(" · ", new[] { session.SessionName, session.Title }.Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>The notices beside the bubble: it already tells who needs the user, and keeps telling it.</summary>
    public static IReadOnlyList<AiAgentTransition> NotToldByBubble(IReadOnlyList<AiAgentTransition> transitions, bool bubbleVisible) =>
        bubbleVisible ? transitions.Where(t => t.Kind != AiAgentTransitionKind.NeedsInput).ToList() : transitions;

    private static string ShortName(AiAgentSession session) => session.ProviderId.Equals("claude", StringComparison.OrdinalIgnoreCase) ? "Claude" : session.ProviderName;
}

/// <summary>The sessions the user dismissed. One comes back when it asks or works again, or gets a new request.</summary>
public sealed class AgentDismissals
{
    private readonly Dictionary<string, (bool Waiting, DateTimeOffset Since)> _dismissed = new(StringComparer.OrdinalIgnoreCase);

    public void Dismiss(AiAgentSession session) => _dismissed[session.SessionId] = KeyOf(session);

    /// <summary>The sessions still to be shown. A dismissal ends as soon as its session is over or changed.</summary>
    public IReadOnlyList<AiAgentSession> Filter(IReadOnlyList<AiAgentSession> sessions)
    {
        if (_dismissed.Count == 0) return sessions;
        var held = sessions.Where(s => _dismissed.TryGetValue(s.SessionId, out var key) && key == KeyOf(s)).Select(s => s.SessionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string id in _dismissed.Keys.Where(id => !held.Contains(id)).ToList()) _dismissed.Remove(id);
        return sessions.Where(s => !held.Contains(s.SessionId)).ToList();
    }

    private static (bool, DateTimeOffset) KeyOf(AiAgentSession session) => (session.State == AiAgentState.WaitingForInput, session.SinceUtc);
}
