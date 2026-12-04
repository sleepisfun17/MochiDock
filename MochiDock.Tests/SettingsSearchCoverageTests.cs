using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using MochiDock.Core;

namespace MochiDock.Tests;

/// <summary>
/// The Settings search matches section text and keywords, then scrolls to the matching row. Every word of every row label must
/// therefore find the row's own section, or a new row could be impossible to search for.
/// </summary>
public class SettingsSearchCoverageTests
{
    // Short or common words people do not search for.
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "with", "when", "from", "that", "this", "your", "into", "while", "shows", "show", "optional", "only", "every", "each",
        "which", "what", "them", "they", "after", "before", "where", "runs", "make", "keep", "turn", "about", "listed", "names",
        "enable", "ignore", "during", "pick", "open", "save", "across",
    };

    [Fact]
    public void EveryRowLabelFindsItsOwnSection()
    {
        string root = RepoRoot();
        string window = File.ReadAllText(Path.Combine(root, "MochiDock", "Views", "Settings", "AdvancedSettingsWindow.xaml.cs"));
        var ids = typeof(SettingsSections).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

        var misses = new List<string>();
        int rows = 0;
        foreach (Match m in Regex.Matches(window, @"SettingsSections\.(\w+) => new (\w+) \{"))
        {
            var section = SettingsSections.Find(ids[m.Groups[1].Value])!;
            string xaml = File.ReadAllText(Path.Combine(root, "MochiDock", "Views", "Settings", "Sections", m.Groups[2].Value + ".xaml"));
            foreach (Match label in Regex.Matches(xaml, @"<s:SettingRow\b[^>]*?\bLabel=""([^""]+)"""))
            {
                rows++;
                foreach (string word in Regex.Split(label.Groups[1].Value.Replace("&amp;", " "), @"[^\p{L}\p{N}\-]+"))
                {
                    string w = word.Trim('-');
                    if (w.Length < 4 || Ignored.Contains(w)) continue;
                    if (!SettingsSections.Matches(section, w)) misses.Add($"{section.Id}: \"{label.Groups[1].Value}\" ({w})");
                }
            }
        }

        Assert.True(rows > 100, $"Only {rows} rows found: the section list in AdvancedSettingsWindow was not read.");
        Assert.True(misses.Count == 0, "Add these words to the section keywords:\n" + string.Join("\n", misses));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
