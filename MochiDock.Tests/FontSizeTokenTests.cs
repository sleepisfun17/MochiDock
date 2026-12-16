using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>Text sizes come from the shared values in TypographyResources.xaml, and nothing is drawn smaller than 10.</summary>
public class FontSizeTokenTests
{
    private static readonly double[] SharedSizes = [10, 10.5, 11, 12, 13, 15];

    [Fact]
    public void XamlNamesTheSharedSizesInsteadOfNumbers()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        Assert.NotNull(root);
        var literal = new Regex(@"(?:(?<![A-Za-z])FontSize=""|Property=""(?:TextElement\.|TextBlock\.)?FontSize""\s+Value="")([0-9.]+)""");
        string app = Path.Combine(root.FullName, "MochiDock");
        var offenders = Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(app, f).StartsWith("bin") && !Path.GetRelativePath(app, f).StartsWith("obj"))
            .SelectMany(f => literal.Matches(File.ReadAllText(f))
                .Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Where(size => size < 10 || SharedSizes.Contains(size))
                .Select(size => $"{Path.GetFileName(f)}: {size}"))
            .ToList();
        Assert.Empty(offenders);
    }
}
