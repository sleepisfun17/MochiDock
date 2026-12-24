using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;

namespace MochiDock.AppTests;

/// <summary>
/// Loads the resources declared in MochiDock/App.xaml into the test <see cref="Application"/> without creating the app's own
/// <c>App</c> object, whose startup takes the single-instance mutex. Call on the WPF thread.
/// </summary>
internal static partial class AppResources
{
    public static string RepoRoot { get; } = FindRepoRoot();

    static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MochiDock.sln"))) return dir.FullName;
        throw new InvalidOperationException("MochiDock.sln not found above " + AppContext.BaseDirectory);
    }

    public static void Load()
    {
        // Make sure the app assembly is loaded so pack URIs into it resolve.
        _ = typeof(MochiDock.Services.ThemeService).Assembly;
        string xaml = File.ReadAllText(Path.Combine(RepoRoot, "MochiDock", "App.xaml"));
        var match = ResourcesBlock().Match(xaml);
        if (!match.Success) throw new InvalidOperationException("App.xaml has no Application.Resources block");
        string body = match.Groups[1].Value
            .Replace("Source=\"Views/", "Source=\"/MochiDock;component/Views/")
            .Replace("clr-namespace:MochiDock.Views\"", "clr-namespace:MochiDock.Views;assembly=MochiDock\"")
            .Replace("clr-namespace:MochiDock.Controls\"", "clr-namespace:MochiDock.Controls;assembly=MochiDock\"")
            .Replace("clr-namespace:MochiDock\"", "clr-namespace:MochiDock;assembly=MochiDock\"");
        // Re-root the block so it carries the namespace declarations of the <Application> element.
        var root = RootElement().Match(xaml);
        string namespaces = string.Join(" ", XmlnsDeclarations().Matches(root.Value).Select(m => m.Value))
            .Replace("clr-namespace:MochiDock.Views\"", "clr-namespace:MochiDock.Views;assembly=MochiDock\"")
            .Replace("clr-namespace:MochiDock.Controls\"", "clr-namespace:MochiDock.Controls;assembly=MochiDock\"")
            .Replace("clr-namespace:MochiDock\"", "clr-namespace:MochiDock;assembly=MochiDock\"");
        string wrapped = body.Trim();
        wrapped = wrapped.Insert(wrapped.IndexOf("<ResourceDictionary", StringComparison.Ordinal) + "<ResourceDictionary".Length, " " + namespaces);
        var dictionary = (ResourceDictionary)XamlReader.Parse(wrapped);
        var app = Application.Current;
        app.Resources = dictionary;
        // The colors are the Default ones again. Without this, applying the theme of the test before would do nothing.
        typeof(MochiDock.Services.ThemeService).GetField("_appliedTheme", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, null);
    }

    [GeneratedRegex(@"<Application\.Resources>(.*)</Application\.Resources>", RegexOptions.Singleline)]
    private static partial Regex ResourcesBlock();

    [GeneratedRegex(@"<Application\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex RootElement();

    [GeneratedRegex(@"xmlns(:\w+)?=""[^""]*""")]
    private static partial Regex XmlnsDeclarations();
}
