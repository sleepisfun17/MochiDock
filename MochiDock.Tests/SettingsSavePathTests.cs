using System.IO;

namespace MochiDock.Tests;

/// <summary>
/// Runtime settings are saved only by MainViewModel (UpdateSettings, or SaveSettings for in-place edits and the exit save), so a
/// save always writes the live settings object. A window or card that saved its own reference could write an older copy over
/// an import, and would skip the live effects and the settings pages' refresh.
/// </summary>
public class SettingsSavePathTests
{
    [Fact]
    public void OnlyTheMainViewModelSavesSettings()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "MochiDock", "MochiDock.csproj"))) root = root.Parent;
        Assert.NotNull(root);
        string app = Path.Combine(root!.FullName, "MochiDock");

        var savers = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) &&
                        !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .Where(f => File.ReadAllText(f).Contains("SettingsService.Save("))
            .Select(f => Path.GetRelativePath(app, f).Replace('\\', '/'))
            .ToList();

        Assert.Equal(new[] { "ViewModels/MainViewModel.Settings.cs" }, savers);
    }
}
