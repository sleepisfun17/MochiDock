using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>One change of a release. <paramref name="Title"/> is empty when the note is a plain sentence.</summary>
public sealed record ReleaseChange(string Category, string Title, string Text)
{
    /// <summary>The bold start of the line: "Title: ", or empty.</summary>
    public string Lead => Title.Length == 0 ? "" : Text.Length == 0 ? Title : Title + ": ";
}

/// <summary>The changes of one release under one heading ("Added", "Fixed"); the heading is empty for notes without one.</summary>
public sealed record ReleaseChangeGroup(string Category, IReadOnlyList<ReleaseChange> Changes)
{
    public bool HasCategory => Category.Length > 0;
}

/// <summary>Everything one release changed, in the order it was written.</summary>
public sealed record ReleaseNotes(string Version, DateOnly? Date, IReadOnlyList<ReleaseChange> Changes)
{
    public IReadOnlyList<ReleaseChangeGroup> Groups =>
        Changes.GroupBy(c => c.Category, StringComparer.OrdinalIgnoreCase).Select(g => new ReleaseChangeGroup(g.Key, g.ToList())).ToList();

    /// <summary>"5 added, 2 fixed".</summary>
    public string CountSummary => string.Join(", ", Groups.Select(g =>
        g.HasCategory ? $"{g.Changes.Count} {g.Category.ToLowerInvariant()}" : g.Changes.Count == 1 ? "1 note" : $"{g.Changes.Count} notes"));

    /// <summary>The same release with each change cut to about one sentence, for the update pop-up.</summary>
    public ReleaseNotes Brief() => this with { Changes = Changes.Select(c => c with { Text = ReleaseHighlights.Truncate(c.Text) }).ToList() };
}

/// <summary>Reads the whole changelog, or the notes of one GitHub release, into <see cref="ReleaseNotes"/>. Pure.</summary>
public static partial class ReleaseHistory
{
    // "## [0.22.0] - 2026-12-22"; the date is optional.
    [GeneratedRegex(@"^## \[(?<version>[^\]]+)\](?:\s+-\s+(?<date>\d{4}-\d{2}-\d{2}))?\s*$")]
    private static partial Regex HeadingRegex();

    // "**Title:** text" and "**Title**: text". Bold words inside a sentence ("**Mic mute** in the…") are not a title.
    [GeneratedRegex(@"^\*\*(?<title>[^*]+?)(?::\*\*|\*\*\s*:)\s*(?<text>.*)$")]
    private static partial Regex TitleRegex();

    /// <summary>The version and date of a changelog heading. False for "Unreleased" and anything else.</summary>
    public static bool TryParseHeading(string line, out string version, out DateOnly? date)
    {
        version = "";
        date = null;
        var m = HeadingRegex().Match(line.Trim());
        if (!m.Success || !ReleaseVersion.TryParse(m.Groups["version"].Value, out _)) return false;
        version = m.Groups["version"].Value.Trim();
        if (DateOnly.TryParseExact(m.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) date = d;
        return true;
    }

    /// <summary>Every released version in CHANGELOG.md, in file order (newest first). Unreleased notes are left out.</summary>
    public static IReadOnlyList<ReleaseNotes> ParseChangelog(string? markdown)
    {
        var releases = new List<ReleaseNotes>();
        if (string.IsNullOrWhiteSpace(markdown)) return releases;
        var lines = Lines(markdown);
        for (int i = 0; i < lines.Length; i++)
        {
            if (!TryParseHeading(lines[i], out string version, out var date)) continue;
            var changes = Section(lines, i + 1);
            if (changes.Count > 0) releases.Add(new ReleaseNotes(version, date, changes));
        }
        return releases;
    }

    /// <summary>The notes of one GitHub release, without the update and install text below them.</summary>
    public static ReleaseNotes ParseReleaseBody(string version, DateOnly? date, string? body) =>
        new(version, date, string.IsNullOrWhiteSpace(body) ? Array.Empty<ReleaseChange>() : Section(Lines(body), 0));

    /// <summary>
    /// The releases with a match for every word of <paramref name="query"/>, each with only its matching changes. A match in the
    /// version number keeps the whole release. A blank query returns everything.
    /// </summary>
    public static IReadOnlyList<ReleaseNotes> Search(IReadOnlyList<ReleaseNotes> releases, string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return releases;
        var found = new List<ReleaseNotes>();
        foreach (var release in releases)
        {
            if (words.Length == 1 && release.Version.StartsWith(words[0].TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(words[0].TrimStart('v', 'V').FirstOrDefault()))
            {
                found.Add(release);
                continue;
            }
            var changes = release.Changes.Where(c => words.All(w =>
                c.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || c.Text.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList();
            if (changes.Count > 0) found.Add(release with { Changes = changes });
        }
        return found;
    }

    private static string[] Lines(string markdown) => markdown.Split(["\r\n", "\n"], StringSplitOptions.None);

    private static List<ReleaseChange> Section(string[] lines, int start)
    {
        var changes = new List<ReleaseChange>();
        string category = "";
        for (int i = start; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal) || ReleaseHighlights.IsReleaseFooter(line)) break;
            if (line.StartsWith("### ", StringComparison.Ordinal)) { category = line[4..].Trim(); continue; }
            bool bullet = line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);
            // Text outside a list is only a note when it opens the section ("First public release.").
            if (line.Length == 0 || (!bullet && category.Length > 0)) continue;
            string raw = bullet ? line[2..].Trim() : line;
            var m = TitleRegex().Match(raw);
            string title = m.Success ? ReleaseHighlights.CleanMarkdown(m.Groups["title"].Value) : "";
            string text = ReleaseHighlights.CleanMarkdown(m.Success ? m.Groups["text"].Value : raw);
            if (title.Length + text.Length > 0) changes.Add(new ReleaseChange(category, title, text));
        }
        return changes;
    }
}
