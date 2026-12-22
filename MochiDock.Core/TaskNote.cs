using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>The optional note under a task: free text, with the web links in it.</summary>
public static partial class TaskNote
{
    public const int MaxLength = 2000;

    [GeneratedRegex(@"(?:https?://|www\.)[^\s<>""']+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    /// <summary>The note as it is saved: trimmed and no longer than <see cref="MaxLength"/>, or null when nothing is left.</summary>
    public static string? Clean(string? text)
    {
        string note = (text ?? "").Trim();
        if (note.Length > MaxLength) note = note[..MaxLength].TrimEnd();
        return note.Length == 0 ? null : note;
    }

    /// <summary>The web links in the note, each once and in order. Only http and https; "www." gets https.</summary>
    public static IReadOnlyList<string> Links(string? note)
    {
        var links = new List<string>();
        foreach (Match match in LinkPattern().Matches(note ?? ""))
        {
            string link = match.Value.TrimEnd('.', ',', ';', ':', '!', '?');
            // "(see https://a.b/c)" ends before the bracket; "https://a.b/c_(d)" keeps its own.
            if (link.EndsWith(')') && link.Count(c => c == ')') > link.Count(c => c == '(')) link = link[..^1];
            if (link.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) link = "https://" + link;
            if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Host.Contains('.') && !links.Contains(link)) links.Add(link);
        }
        return links;
    }

    /// <summary>A short name for a link: its site and the start of its path.</summary>
    public static string LinkName(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)) return link;
        string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        string name = host + (uri.AbsolutePath == "/" ? "" : uri.AbsolutePath);
        return name.Length > 40 ? name[..39] + "…" : name;
    }
}
