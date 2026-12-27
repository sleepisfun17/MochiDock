using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>A top-level window of another program.</summary>
public sealed record DesktopWindow(nint Handle, int ProcessId, string ProcessName, string Title);

/// <summary>Which window an agent session is in: a best guess, and none rather than a wrong one. Pure.</summary>
public static class AgentWindowMatch
{
    // Programs that host a command-line agent. Their windows count only when the title names the project or the chat.
    private static readonly string[] Hosts =
        ["WindowsTerminal", "wt", "conhost", "cmd", "powershell", "pwsh", "wezterm-gui", "alacritty", "Code", "Cursor", "Windsurf", "Antigravity", "T3 Code", "devenv", "rider64", "idea64"];

    private static readonly string[] NeverHosts = ["explorer", "MochiDock"];

    /// <param name="windows">Front to back.</param>
    /// <param name="ancestors">The session's process, its parent and so on; empty when the process is not known.</param>
    public static nint? Pick(AiAgentSession session, IReadOnlyList<DesktopWindow> windows, IReadOnlyList<int> ancestors)
    {
        var candidates = windows.Where(w => !NeverHosts.Contains(w.ProcessName, StringComparer.OrdinalIgnoreCase)).ToList();

        // The program that started the agent is certain; the title only chooses between its windows.
        foreach (int id in ancestors)
            if (Best(candidates.Where(w => w.ProcessId == id), session) is { } own) return own.Handle;

        var app = AppsOf(session);
        var apps = candidates.Where(w => app.Any(name => IsProgram(w, name))).ToList();
        var named = apps.Concat(candidates.Where(w => Hosts.Any(name => IsProgram(w, name)))).Where(w => TitleScore(w, session) > 0);
        return (Best(named, session) ?? apps.FirstOrDefault())?.Handle;
    }

    private static DesktopWindow? Best(IEnumerable<DesktopWindow> windows, AiAgentSession session) => windows.MaxBy(w => TitleScore(w, session));

    private static string[] AppsOf(AiAgentSession session)
    {
        // T3 Code runs agents of its own and keeps their logs in its folder.
        if (session.SessionId.Contains(@"\.t3\", StringComparison.OrdinalIgnoreCase)) return ["T3 Code"];
        return session.ProviderId.ToLowerInvariant() switch
        {
            "claude" => ["claude"],
            "codex" => ["codex"],
            "cursor" => ["Cursor"],
            "antigravity" => ["Antigravity"],
            _ => [],
        };
    }

    // "T3 Code (Beta)" is T3 Code, but "Codex" is not Code.
    private static bool IsProgram(DesktopWindow window, string name) =>
        window.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase) || window.ProcessName.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase);

    private static int TitleScore(DesktopWindow window, AiAgentSession session) =>
        (Names(window.Title, session.Title, 6) ? 2 : 0) + (Names(window.Title, session.SessionName, 3) ? 1 : 0);

    /// <summary>Whether the title has the text as whole words; a very short text would match by chance.</summary>
    private static bool Names(string title, string text, int shortest)
    {
        text = text.Trim();
        if (text.Length < shortest) return false;
        for (int at = title.IndexOf(text, StringComparison.OrdinalIgnoreCase); at >= 0; at = title.IndexOf(text, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = at + text.Length;
            if ((at == 0 || !char.IsLetterOrDigit(title[at - 1])) && (end == title.Length || !char.IsLetterOrDigit(title[end]))) return true;
        }
        return false;
    }
}
