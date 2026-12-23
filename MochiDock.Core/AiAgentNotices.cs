using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>A capsule notice about one or more AI agents.</summary>
/// <param name="ProviderId">Whose logo to show; empty when several tools are meant.</param>
public sealed record AiAgentNotice(string Title, string Detail, string ToolTip, string ProviderId, NoticeTone Tone, int Seconds);

/// <summary>What the capsule says when agents finish, fail or need the user. Pure.</summary>
public static class AiAgentNotices
{
    /// <summary>A quick answer is read while it comes: no "finished" for it.</summary>
    public static readonly TimeSpan ShortestWork = TimeSpan.FromSeconds(10);
    public const int Seconds = 8;
    /// <summary>The agent waits, so this one stays longer.</summary>
    public const int NeedsYouSeconds = 15;

    public static bool IsWorthTelling(AiAgentTransition transition) =>
        transition.Kind != AiAgentTransitionKind.Finished || transition.Worked >= ShortestWork;

    /// <summary>
    /// One notice for everything that is still to be told, newest last, or null for nothing. An agent that needs the user goes first,
    /// then one that failed; those that finished are counted together.
    /// </summary>
    public static AiAgentNotice? Build(IReadOnlyList<AiAgentTransition> transitions)
    {
        // What a session said last is what counts.
        var latest = transitions.GroupBy(t => t.Session.SessionId, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()).ToList();
        foreach (var kind in new[] { AiAgentTransitionKind.NeedsInput, AiAgentTransitionKind.Failed, AiAgentTransitionKind.Finished })
        {
            var those = latest.Where(t => t.Kind == kind).ToList();
            if (those.Count == 0) continue;
            return those.Count == 1 ? One(those[0]) : Several(kind, those);
        }
        return null;
    }

    private static AiAgentNotice One(AiAgentTransition transition)
    {
        var session = transition.Session;
        string what = transition.Kind switch
        {
            AiAgentTransitionKind.NeedsInput => "waiting for your answer",
            AiAgentTransitionKind.Failed => session.Detail,
            _ => $"worked {Duration(transition.Worked)}",
        };
        string detail = session.SessionName.Length > 0 ? $"{session.SessionName} · {what}" : char.ToUpperInvariant(what[0]) + what[1..];
        return new AiAgentNotice($"{session.ProviderName} {Verb(transition.Kind, 1)}", detail, session.Title, session.ProviderId, Tone(transition.Kind), Time(transition.Kind));
    }

    private static AiAgentNotice Several(AiAgentTransitionKind kind, List<AiAgentTransition> those)
    {
        string? provider = those.Select(t => t.Session.ProviderId).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? those[0].Session.ProviderId : null;
        var names = those.Select(t => t.Session.SessionName.Length > 0 ? t.Session.SessionName : t.Session.ProviderName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string detail = string.Join(", ", names.Take(2)) + (names.Count > 2 ? $" and {names.Count - 2} more" : "");
        string tip = string.Join("\n", those.Select(t => t.Session.Title).Where(t => t.Length > 0));
        return new AiAgentNotice($"{those.Count} agents {Verb(kind, those.Count)}", detail, tip, provider ?? "", Tone(kind), Time(kind));
    }

    private static string Verb(AiAgentTransitionKind kind, int count) => kind switch
    {
        AiAgentTransitionKind.NeedsInput => count == 1 ? "needs you" : "need you",
        AiAgentTransitionKind.Failed => "stopped",
        _ => "finished",
    };

    private static NoticeTone Tone(AiAgentTransitionKind kind) => kind switch
    {
        AiAgentTransitionKind.NeedsInput => NoticeTone.Attention,
        AiAgentTransitionKind.Failed => NoticeTone.Problem,
        _ => NoticeTone.Good,
    };

    private static int Time(AiAgentTransitionKind kind) => kind == AiAgentTransitionKind.Finished ? Seconds : NeedsYouSeconds;

    /// <summary>"45 s", "12 min", "1 h 5 min".</summary>
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.FromMinutes(1)) return $"{Math.Max(1, (int)span.TotalSeconds)} s";
        int minutes = (int)Math.Round(span.TotalMinutes);
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }
}
