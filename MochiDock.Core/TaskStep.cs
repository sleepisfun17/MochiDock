using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>One small step of a task's checklist.</summary>
public sealed record TaskStep(string Text, bool Done = false);

/// <summary>A task's checklist: typed as "Pack: passport, charger, adapter" or edited as one step per line.</summary>
public static partial class TaskSteps
{
    public const int Max = 30, MaxLength = 120;

    [GeneratedRegex(@"^(?<title>.*?\S):\s+(?<steps>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex WithSteps();
    // Not the comma of "1,500".
    [GeneratedRegex(@"\s*,\s+")]
    private static partial Regex Comma();

    /// <summary>The title without its steps, and the steps; none unless a colon is followed by at least two things with a comma between.</summary>
    public static (string Title, IReadOnlyList<TaskStep>? Steps) Split(string title)
    {
        var match = WithSteps().Match(title);
        if (!match.Success) return (title, null);
        var steps = Clean(Comma().Split(match.Groups["steps"].Value.TrimEnd(',', ' ')).Select(s => new TaskStep(s)));
        return steps is { Count: >= 2 } ? (match.Groups["title"].Value, steps) : (title, null);
    }

    /// <summary>The steps as they are saved: trimmed, without empty ones; null when none is left. Also repairs a damaged file.</summary>
    public static IReadOnlyList<TaskStep>? Clean(IEnumerable<TaskStep?>? steps)
    {
        var clean = (steps ?? []).Where(s => !string.IsNullOrWhiteSpace(s?.Text)).Select(s => s! with { Text = Short(s.Text.Trim()) }).Take(Max).ToList();
        return clean.Count == 0 ? null : clean;
    }

    private static string Short(string text) => text.Length > MaxLength ? text[..MaxLength].TrimEnd() : text;

    /// <summary>The edited list, one step per line. A step that kept its text stays ticked, wherever it moved.</summary>
    public static IReadOnlyList<TaskStep>? FromLines(string? text, IReadOnlyList<TaskStep>? before)
    {
        var ticked = (before ?? []).Where(s => s.Done).Select(s => s.Text).ToList();
        return Clean(Clean((text ?? "").Split('\n').Select(l => new TaskStep(l)))?.Select(s => s with { Done = ticked.Remove(s.Text) }));
    }

    public static string ToLines(IReadOnlyList<TaskStep>? steps) => string.Join(Environment.NewLine, (steps ?? []).Select(s => s.Text));

    /// <summary>The same steps with none ticked, for the next occurrence of a repeating task.</summary>
    public static IReadOnlyList<TaskStep>? Fresh(IReadOnlyList<TaskStep>? steps) => steps?.Select(s => s with { Done = false }).ToList();

    public static bool Same(IReadOnlyList<TaskStep>? a, IReadOnlyList<TaskStep>? b) => (a ?? []).SequenceEqual(b ?? []);
}
