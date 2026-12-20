using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MochiDock.Core;

/// <summary>One discovered CLI profile (default or named <c>~/.&lt;tool&gt;-&lt;slug&gt;</c> directory).</summary>
public sealed record AiProfileInfo(string ProviderId, string DisplayName, string Slug, string DirectoryPath);

/// <summary>
/// Pure discovery rules for multi-account Claude Code and Codex profiles, plus GitHub CLI <c>hosts.yml</c> token parsing.
/// Default profile always comes first, then named profiles alphabetically.
/// </summary>
public static class AiProfileDiscovery
{
    public static IReadOnlyList<AiProfileInfo> Discover(
        string baseId,
        string baseDisplayName,
        string defaultDir,
        IEnumerable<string> siblingDirectories,
        string dirPrefix)
    {
        var result = new List<AiProfileInfo>();
        if (!string.IsNullOrWhiteSpace(defaultDir))
            result.Add(new AiProfileInfo(baseId, baseDisplayName, "", defaultDir));

        var extras = new List<AiProfileInfo>();
        foreach (var path in siblingDirectories)
        {
            string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (!name.StartsWith(dirPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            string slug = name[dirPrefix.Length..].Trim();
            if (string.IsNullOrEmpty(slug) || slug.Contains(' ')) continue;
            extras.Add(new AiProfileInfo(
                $"{baseId}:{slug.ToLowerInvariant()}",
                $"{baseDisplayName} ({slug})",
                slug.ToLowerInvariant(),
                path));
        }

        result.AddRange(extras.OrderBy(p => p.Slug, StringComparer.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>
    /// Reads <c>oauth_token</c> under the <c>github.com:</c> section of GitHub CLI's <c>hosts.yml</c>.
    /// </summary>
    public static string? ParseGitHubHostsYmlToken(string? yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml)) return null;
        bool inGitHub = false;
        foreach (var raw in yaml.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;

            // Top-level host entry (no leading indentation).
            if (!char.IsWhiteSpace(line[0]) && trimmed.EndsWith(':'))
            {
                inGitHub = string.Equals(trimmed[..^1].Trim(), "github.com", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inGitHub && trimmed.StartsWith("oauth_token:", StringComparison.OrdinalIgnoreCase))
            {
                string value = trimmed["oauth_token:".Length..].Trim().Trim('"', '\'');
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }
        return null;
    }
}
