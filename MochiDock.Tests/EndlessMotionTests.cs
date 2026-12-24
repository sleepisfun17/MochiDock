using System.Text.RegularExpressions;
using System.Xml.Linq;

/// <summary>
/// An animation that repeats forever has a frame-rate cap. Without one WPF runs it at the monitor's refresh rate (280 Hz costs about seven
/// times the CPU of 30). Code starts one only through MotionTokens.Endless; XAML sets the rate on the storyboard, because WPF ignores it
/// on the animations inside.
/// </summary>
public class EndlessMotionTests
{
    private const string Cap = "{x:Static controls:MotionTokens.LoopFrameRate}";

    [Fact]
    public void CodeStartsEndlessAnimationsOnlyThroughTheSharedHelper()
    {
        var offenders = Sources("*.cs")
            .Where(f => Path.GetFileName(f) != "MotionTokens.cs")
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, line, i))
                .Where(x => Regex.IsMatch(x.line, @"RepeatBehavior\s*\.\s*Forever|""Forever""")))
            .Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}: use MotionTokens.Endless").ToList();
        Assert.Empty(offenders);
        string tokens = File.ReadAllText(Sources("MotionTokens.cs").Single());
        Assert.Contains("Timeline.SetDesiredFrameRate(animation, LoopFrameRate);", tokens);
        Assert.Single(Regex.Matches(tokens, @"RepeatBehavior\.Forever"));
    }

    [Fact]
    public void XamlEndlessAnimationsAreCappedAndStopWhenNobodySeesThem()
    {
        var offenders = new List<string>();
        int found = 0;
        foreach (string file in Sources("*.xaml"))
        {
            foreach (var element in XDocument.Parse(File.ReadAllText(file)).Descendants())
            {
                string? repeat = element.Attribute("RepeatBehavior")?.Value;
                // Any other way to write it (a setter, a property element) would slip past the checks below.
                if (repeat != "Forever" && (element.Attributes().Any(a => a.Value == "Forever") || !element.HasElements && element.Value.Trim() == "Forever"))
                    offenders.Add($"{Path.GetFileName(file)}: write RepeatBehavior=\"Forever\" on the storyboard");
                if (repeat != "Forever") continue;
                found++;
                if (element.Parent?.Name.LocalName != "BeginStoryboard" || element.Attribute("Timeline.DesiredFrameRate")?.Value != Cap)
                    offenders.Add($"{Path.GetFileName(file)}: an endless storyboard without Timeline.DesiredFrameRate=\"{Cap}\"");
                string trigger = string.Concat(element.Ancestors().First(a => a.Name.LocalName.EndsWith("Trigger")).Elements()
                    .Where(e => e.Name.LocalName.EndsWith(".Conditions")));
                if (!trigger.Contains("{Binding IsVisible, RelativeSource=") || !trigger.Contains("(controls:MotionPause.IsRunning)"))
                    offenders.Add($"{Path.GetFileName(file)}: an endless storyboard that keeps running while hidden, locked or with the display off");
            }
        }
        Assert.Empty(offenders);
        Assert.Equal(5, found);   // four equalizer bars and the progress bar: the scan still sees them
    }

    private static IEnumerable<string> Sources(string pattern)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        Assert.NotNull(root);
        string app = Path.Combine(root.FullName, "MochiDock");
        return Directory.EnumerateFiles(app, pattern, SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(app, f), @"^(bin|obj)[\\/]"));
    }
}
