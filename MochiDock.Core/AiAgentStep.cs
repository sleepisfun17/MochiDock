using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>What a working agent does right now. <see cref="Unknown"/> reads "Working".</summary>
public enum AiAgentStep { Unknown, Thinking, Reading, Searching, Editing, Running }

/// <summary>
/// Turns the tools an agent logs into one word. Pure. Only the kind of tool counts: commands, file names and answers never leave this class.
/// </summary>
public static class AiAgentSteps
{
    /// <summary>Every word the capsule can show, so its space can fit the longest.</summary>
    public static IReadOnlyList<string> Words { get; } = [.. Enum.GetValues<AiAgentStep>().Select(Word)];

    public static string Word(AiAgentStep step) => step == AiAgentStep.Unknown ? "Working" : step.ToString();

    /// <summary>The tools of Claude Code, Antigravity and Codex; any other tool is just work.</summary>
    public static AiAgentStep OfTool(string? name) => name switch
    {
        "Read" or "NotebookRead" or "LS" or "WebFetch" or "read_file" or "view_file" or "list_dir" => AiAgentStep.Reading,
        "Grep" or "Glob" or "WebSearch" or "grep_search" or "search_web" or "web_search" => AiAgentStep.Searching,
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" or "edit_file" or "write_file" or "apply_patch" => AiAgentStep.Editing,
        "Bash" or "PowerShell" or "run_command" or "shell" or "exec_command" => AiAgentStep.Running,
        _ => AiAgentStep.Unknown,
    };

    /// <summary>From the end of an Antigravity transcript: a reply lists its tool calls, and one record follows for each that is done.</summary>
    public static AiAgentStep OfAntigravity(string? tail)
    {
        int done = 0;
        foreach (string line in Lines(tail).Reverse())
        {
            if (Parse(line) is not { } doc) continue;
            using (doc)
            {
                var root = doc.RootElement;
                switch (Text(root, "type"))
                {
                    case "GENERIC":
                        if (Text(root, "status") != "RUNNING") done++;
                        break;
                    case "PLANNER_RESPONSE":
                        if (!root.TryGetProperty("tool_calls", out var calls) || calls.ValueKind != JsonValueKind.Array || done >= calls.GetArrayLength()) return AiAgentStep.Thinking;
                        return OfTool(Text(calls[done], "name"));
                    case "USER_INPUT": return AiAgentStep.Thinking;
                }
            }
        }
        return AiAgentStep.Unknown;
    }

    /// <summary>From the end of a Codex session log: the newest tool call without an output.</summary>
    public static AiAgentStep OfCodex(string? tail)
    {
        var open = new List<(string Id, AiAgentStep Step)>();
        bool any = false;
        foreach (string line in Lines(tail))
        {
            if (!line.Contains("\"response_item\"", StringComparison.Ordinal) && !line.Contains("\"task_started\"", StringComparison.Ordinal)) continue;
            if (Parse(line) is not { } doc) continue;
            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("payload", out var item) || Text(item, "type") is not { } type) continue;
                any = true;
                if (type == "task_started") { open.Clear(); continue; }
                if (Text(item, "call_id") is not { } id) continue;
                if (type.EndsWith("_call_output", StringComparison.Ordinal)) open.RemoveAll(c => c.Id == id);
                else if (type.EndsWith("_call", StringComparison.Ordinal)) open.Add((id, OfCodexCall(type, item)));
            }
        }
        return open.Count > 0 ? open[^1].Step : any ? AiAgentStep.Thinking : AiAgentStep.Unknown;
    }

    // Newer versions wrap the tools in a script: "exec" with tools.apply_patch(...) or tools.exec_command(...) in it.
    private static AiAgentStep OfCodexCall(string type, JsonElement item)
    {
        if (type == "local_shell_call") return AiAgentStep.Running;
        string? name = Text(item, "name");
        if (name != "exec") return OfTool(name);
        string script = Text(item, "input") ?? "";
        return script.Contains("tools.apply_patch", StringComparison.Ordinal) ? AiAgentStep.Editing
            : script.Contains("tools.exec_command", StringComparison.Ordinal) ? AiAgentStep.Running : AiAgentStep.Unknown;
    }

    private static string[] Lines(string? tail) => (tail ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // Null for the first line of a tail, which starts in the middle, and for one that is still being written.
    private static JsonDocument? Parse(string line)
    {
        if (!line.StartsWith('{')) return null;
        try { return JsonDocument.Parse(line); }
        catch (JsonException) { return null; }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>Keeps each step on screen for a moment: an agent can change it every second.</summary>
public sealed class AgentStepHold
{
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(4);

    private AiAgentStep? _shown;
    private DateTimeOffset _since;

    /// <summary>The step to show now, and when to ask again because a newer one waits.</summary>
    public (AiAgentStep Step, TimeSpan? Again) Next(AiAgentStep step, DateTimeOffset now)
    {
        var shownFor = now - _since;
        if (_shown is { } shown && shown != step && shownFor >= TimeSpan.Zero && shownFor < Shortest) return (shown, Shortest - shownFor);
        if (_shown != step) (_shown, _since) = (step, now);
        return (step, null);
    }

    /// <summary>No single agent works any more: the next step shows at once.</summary>
    public void Reset() => _shown = null;
}
