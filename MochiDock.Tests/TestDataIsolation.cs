using System.Runtime.CompilerServices;
using MochiDock.Services;

/// <summary>
/// Runs before any test: every default data path (settings, log, caches, sealed credentials) goes to a scratch folder, so no test
/// can read or overwrite the real %AppData%\MochiDock or %LocalAppData%\MochiDock of the person running the tests.
/// </summary>
internal static class TestDataIsolation
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "MochiDock.Tests", Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Redirect() => AppDataPaths.RedirectForTests(Root);
}

[Collection(MochiDock.Tests.TestCollections.SettingsFile)]
public class TestDataIsolationTests
{
    [Fact]
    public void SettingsAndLogLiveInTheScratchFolder()
    {
        Assert.True(AppDataPaths.IsRedirected);
        Assert.StartsWith(TestDataIsolation.Root, SettingsService.SettingsFilePath, StringComparison.OrdinalIgnoreCase);
        // AppLog's own tests point the log at their temp folders while they run, so check the default it starts from instead.
        Assert.StartsWith(TestDataIsolation.Root, Path.Combine(AppDataPaths.Local, "logs"), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(TestDataIsolation.Root, AppDataPaths.Local, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfiguringWhatsAppNeverWritesSettings()
    {
        // A blank settings object used to be saved over settings.json when it had no webhook token.
        var settings = new MochiDock.Models.AppSettings();
        var service = new GowaService();
        service.ConfigureFromSettings(settings);
        Assert.False(string.IsNullOrEmpty(settings.RemoteWebhookToken));
        await SettingsService.FlushAsync();
        // Other tests may save settings to the scratch folder in parallel; this object (with its fresh token) must not be among them.
        string path = SettingsService.SettingsFilePath;
        Assert.False(File.Exists(path) && File.ReadAllText(path).Contains(settings.RemoteWebhookToken));
    }
}

public class DataPathSourceTests
{
    [Fact]
    public void OnlyAppDataPathsBuildsTheDataFolders()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        Assert.NotNull(root);
        var direct = new System.Text.RegularExpressions.Regex(@"SpecialFolder\.(Local)?ApplicationData\)\s*,\s*""MochiDock""");
        var offenders = Directory.EnumerateFiles(Path.Combine(root.FullName, "MochiDock"), "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "AppDataPaths.cs" && direct.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void EveryHarnessThatLoadsTheAppRedirectsItsData()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
        Assert.NotNull(root);
        var offenders = Directory.EnumerateFiles(Path.Combine(root.FullName, "tools", "verify"), "verify-*.ps1")
            .Where(f => { var s = File.ReadAllText(f); return s.Contains("MochiDock.dll") && !s.Contains("use-scratch-data.ps1"); })
            .Select(Path.GetFileName)
            .ToList();
        Assert.Empty(offenders);
    }
}
