using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>One scannable highlight item parsed from CHANGELOG.md or a GitHub release body.</summary>
public sealed record ReleaseHighlight(string Category, string Title, string Summary)
{
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
}

/// <summary>Pure parser for extracting concise, user-facing release highlights from CHANGELOG.md and GitHub release bodies.</summary>
public static partial class ReleaseHighlights
{
    private const int MaxSummaryLength = 140;

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    public static IReadOnlyList<ReleaseHighlight> ParseFromChangelog(string? markdown, string? version, int maxItems = 4)
    {
        if (string.IsNullOrWhiteSpace(markdown) || string.IsNullOrWhiteSpace(version) || maxItems <= 0)
            return Array.Empty<ReleaseHighlight>();

        string target = version.Trim();
        if (target.StartsWith('v') || target.StartsWith('V')) target = target[1..];
        if (target.Length == 0) return Array.Empty<ReleaseHighlight>();

        var lines = markdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        int start = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (ReleaseHistory.TryParseHeading(lines[i], out string found, out _) && found.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                start = i + 1;
                break;
            }
        }
        if (start < 0) return Array.Empty<ReleaseHighlight>();

        return ParseSection(lines, start, maxItems, stopAtReleaseFooter: false);
    }

    public static IReadOnlyList<ReleaseHighlight> ParseFromReleaseBody(string? markdown, int maxItems = 3)
    {
        if (string.IsNullOrWhiteSpace(markdown) || maxItems <= 0)
            return Array.Empty<ReleaseHighlight>();

        var lines = markdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        return ParseSection(lines, 0, maxItems, stopAtReleaseFooter: true);
    }

    public static string FormatInlineSummary(IReadOnlyList<ReleaseHighlight>? highlights, int maxTitles = 3)
    {
        if (highlights == null || highlights.Count == 0 || maxTitles <= 0) return "";
        var titles = highlights.Take(maxTitles).Select(h => h.Title).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
        return titles.Length == 0 ? "" : "Includes: " + string.Join(" · ", titles);
    }

    private static IReadOnlyList<ReleaseHighlight> ParseSection(string[] lines, int startIndex, int maxItems, bool stopAtReleaseFooter)
    {
        var list = new List<ReleaseHighlight>(Math.Min(maxItems, 8));
        string category = "";

        for (int i = startIndex; i < lines.Length && list.Count < maxItems; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.StartsWith("## ", StringComparison.Ordinal)) break;
            if (stopAtReleaseFooter && IsReleaseFooter(trimmed)) break;

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                category = trimmed[4..].Trim();
                continue;
            }

            if (!trimmed.StartsWith("- ", StringComparison.Ordinal) && !trimmed.StartsWith("* ", StringComparison.Ordinal))
                continue;

            string raw = trimmed[2..].Trim();
            if (raw.Length == 0) continue;

            var (title, summary) = SplitTitleAndSummary(raw);
            if (title.Length == 0) continue;

            list.Add(new ReleaseHighlight(category, title, summary));
        }

        return list;
    }

    private static (string Title, string Summary) SplitTitleAndSummary(string raw)
    {
        string cleaned = CleanMarkdown(raw);
        int colon = cleaned.IndexOf(':');
        if (colon > 0 && colon < 72)
        {
            string title = cleaned[..colon].Trim();
            string summary = Truncate(cleaned[(colon + 1)..].Trim());
            return (title, summary);
        }
        return (Truncate(cleaned), "");
    }

    /// <summary>The update and install text scripts/release-notes.ps1 puts below a release's changes.</summary>
    internal static bool IsReleaseFooter(string line) =>
        line.StartsWith("**Updating:", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("**Unsigned beta", StringComparison.OrdinalIgnoreCase) ||
        line.StartsWith("See the [changelog]", StringComparison.OrdinalIgnoreCase);

    internal static string CleanMarkdown(string text)
    {
        string s = MarkdownLinkRegex().Replace(text, "$1");
        s = s.Replace("**", "", StringComparison.Ordinal)
             .Replace("`", "", StringComparison.Ordinal);
        return WhitespaceRegex().Replace(s, " ").Trim();
    }

    internal static string Truncate(string text)
    {
        if (text.Length <= MaxSummaryLength) return text;
        int cut = text.LastIndexOf(' ', MaxSummaryLength - 1);
        if (cut < 40) cut = MaxSummaryLength - 1;
        return text[..cut].TrimEnd('.', ',', ';', ' ') + "…";
    }
}

/// <summary>Decides when to surface the post-update What's New banner without colliding with first-run onboarding.</summary>
public static class WhatsNewPolicy
{
    public static bool ShouldShow(string? currentVersion, string? lastSeenVersion, bool onboardingDismissed)
    {
        if (!onboardingDismissed) return false;
        if (!ReleaseVersion.TryParse(currentVersion, out var current)) return false;
        if (string.IsNullOrWhiteSpace(lastSeenVersion)) return true;
        if (!ReleaseVersion.TryParse(lastSeenVersion, out var seen)) return true;
        return current > seen;
    }
}
