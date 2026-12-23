using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>A task made from a message: the text to start from, and who sent what, for the note.</summary>
/// <param name="From">"Ana · WhatsApp"; empty for a copied text.</param>
public sealed partial record MessageTask(string Title, string From, string Body)
{
    public const int MaxTitleLength = 120;

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Spaces();
    [GeneratedRegex(@"^(?:(?:re|fw|fwd)\s*:\s*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex ReplyMark();

    /// <summary>The title is the subject, or else the first line of the message. Null when there is no text at all.</summary>
    public static MessageTask? Create(string? sender, string? app, string? subject, string? body)
    {
        string text = (body ?? "").Trim();
        string title = ReplyMark().Replace(OneLine(subject), "");
        if (title.Length == 0) title = OneLine(text.Split('\n').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)));
        if (title.Length == 0) return null;
        return new(Shorten(title), string.Join(" · ", new[] { OneLine(sender), OneLine(app) }.Where(p => p.Length > 0)), text);
    }

    /// <summary>What Enter can add. A date in the message itself is only offered second; once the text was edited, it is what the user means.</summary>
    public IReadOnlyList<CommandOption> Options(string? text, DateTime now)
    {
        string input = OneLine(text);
        if (input.Length == 0) return [];
        var plain = new CommandOption(CommandKind.Task, input, "Add task", input);
        var dated = CommandInput.TaskOption(input, now);
        return dated.When.Length == 0 ? [plain] : input == Title ? [plain, dated] : [dated, plain];
    }

    /// <summary>The note of the finished task: the sender, and the message when the title does not already hold all of it.</summary>
    public string? NoteFor(string title) => TaskNote.Clean(string.Join("\n",
        new[] { From.Length > 0 ? "From " + From : "", OneLine(title).Contains(OneLine(Body), StringComparison.OrdinalIgnoreCase) ? "" : Body }.Where(p => p.Length > 0)));

    private static string OneLine(string? text) => Spaces().Replace(text ?? "", " ").Trim();

    private static string Shorten(string title)
    {
        if (title.Length <= MaxTitleLength) return title;
        int space = title.LastIndexOf(' ', MaxTitleLength - 1);
        int end = space > MaxTitleLength / 2 ? space : MaxTitleLength - 1;
        if (char.IsHighSurrogate(title[end - 1])) end--;
        return title[..end].TrimEnd(' ', ',', ';', ':', '.') + "…";
    }
}
