using System.IO;
using System.Text.RegularExpressions;

namespace MochiDock.Tests;

public class AmericanSpellingTests
{
    private static readonly Regex BritishWords = new(
        @"\b(colou?rs?|centres?|centred|maximised|minimised|organis(?:e|ed|ing)|cancelled|grey|behaviour)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex UiAttribute = new(
        @"(?:Label|Description|Text|Content|Header|ToolTip|Title)=""([^""]+)""",
        RegexOptions.Compiled);

    [Fact]
    public void SettingsAndCardXaml_UseAmericanSpelling()
    {
        string root = RepoRoot();
        var xamlFiles = Directory.GetFiles(Path.Combine(root, "MochiDock", "Views"), "*.xaml", SearchOption.AllDirectories);
        var hits = new List<string>();

        foreach (string file in xamlFiles)
        {
            string text = File.ReadAllText(file);
            foreach (Match attr in UiAttribute.Matches(text))
            {
                string val = attr.Groups[1].Value;
                if (val.StartsWith("{", StringComparison.Ordinal)) continue;
                foreach (Match m in BritishWords.Matches(val))
                {
                    if (string.Equals(m.Value, "color", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(m.Value, "colors", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    hits.Add($"{Path.GetFileName(file)}: \"{m.Value}\" in \"{val}\"");
                }
            }
        }

        Assert.True(hits.Count == 0, "British spelling in UI XAML:\n" + string.Join("\n", hits));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
