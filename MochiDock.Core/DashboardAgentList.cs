using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MochiDock.Core;

/// <summary>
/// The AI agents that ended a moment ago, so a dashboard that is only glanced at can still tell. Pure. One leaves when it works again,
/// when it was opened or dismissed, or after <see cref="KeepFor"/>.
/// </summary>
public sealed class RecentAgents
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);
    private const int Limit = 8;

    private readonly List<EndedAgent> _ended = [];

    public void Note(IEnumerable<AiAgentTransition> transitions, DateTimeOffset now)
    {
        foreach (var t in transitions)
        {
            _ended.RemoveAll(e => Same(e.Session, t.Session));
            if (t.Kind != AiAgentTransitionKind.NeedsInput && AiAgentNotices.IsWorthTelling(t)) _ended.Insert(0, new EndedAgent(t.Session, t.Kind == AiAgentTransitionKind.Failed, now));
        }
        if (_ended.Count > Limit) _ended.RemoveRange(Limit, _ended.Count - Limit);
    }

    /// <summary>Forgets those that work or ask again.</summary>
    public void Follow(IEnumerable<AiAgentSession> sessions)
    {
        if (_ended.Count == 0) return;
        foreach (var session in sessions.Where(s => s.IsActive)) Forget(session);
    }

    public void Forget(AiAgentSession session) => _ended.RemoveAll(e => Same(e.Session, session));

    /// <summary>Newest first.</summary>
    public IReadOnlyList<EndedAgent> At(DateTimeOffset now)
    {
        _ended.RemoveAll(e => now - e.EndedUtc >= KeepFor);
        return _ended.ToList();
    }

    private static bool Same(AiAgentSession a, AiAgentSession b) => a.SessionId.Equals(b.SessionId, StringComparison.OrdinalIgnoreCase);
}

public sealed record EndedAgent(AiAgentSession Session, bool Failed, DateTimeOffset EndedUtc);

/// <summary>
/// One agent on a dashboard. <paramref name="Id"/> is for "agent:open:" and "agent:dismiss:" only. The chat title is left out on purpose: a
/// dashboard is always in view, and MochiDock itself shows titles only on hover. <paramref name="State"/> is "NeedsInput", "Working",
/// "Background", "Finished" or "Failed"; <paramref name="Status"/> the word MochiDock shows for it. Times are ISO 8601.
/// </summary>
public sealed record DashboardAgent(string Id, string ProviderId, string Provider, string Project, string State, string Status, string Since, string? Ended);

/// <summary>Those that need the user first, then those that work, then those that ended.</summary>
public sealed record DashboardAgents(int Waiting, int Working, IReadOnlyList<DashboardAgent> Sessions);

/// <summary>Turns the agent sessions into what the dashboard pipe sends. Pure.</summary>
public static class DashboardAgentList
{
    public const int MaxSessions = 8;

    public static DashboardAgents Build(IReadOnlyList<AiAgentSession> active, IReadOnlyList<EndedAgent> ended)
    {
        var shown = AgentsBubble.Order(active);
        int waiting = shown.Count(s => s.State == AiAgentState.WaitingForInput);
        return new DashboardAgents(waiting, shown.Count - waiting,
        [
            .. shown.Select(s => Agent(s, s.State switch
            {
                AiAgentState.WaitingForInput => "NeedsInput",
                AiAgentState.Background => "Background",
                _ => "Working",
            }, AgentsBubble.Badge(s), null))
            .Concat(ended.Select(e => Agent(e.Session, e.Failed ? "Failed" : "Finished", e.Failed ? "Stopped" : "Finished", e.EndedUtc)))
            .Take(MaxSessions),
        ]);
    }

    /// <summary>A short name for a session. The real id can hold a file path, which is nobody else's business.</summary>
    public static string IdOf(AiAgentSession session) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(session.SessionId.ToUpperInvariant())), 0, 6);

    /// <summary>"agent:open:1f3a..." gives (Open: true, id), "agent:dismiss:..." (false, id); null for anything else.</summary>
    public static (bool Open, string Id)? Target(string actionId)
    {
        foreach (var (prefix, open) in new[] { ("agent:open:", true), ("agent:dismiss:", false) })
            if (actionId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && actionId.Length > prefix.Length)
                return (open, actionId[prefix.Length..].Trim());
        return null;
    }

    private static DashboardAgent Agent(AiAgentSession s, string state, string status, DateTimeOffset? ended) =>
        new(IdOf(s), s.ProviderId, s.ProviderName, s.SessionName, state, status, Time(s.SinceUtc), ended is { } e ? Time(e) : null);

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
