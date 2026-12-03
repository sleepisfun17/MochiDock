using System.Windows;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.AppTests;

/// <summary>
/// Every theme must set the same application resources. A key that one theme sets and another does not keeps the previous
/// theme's value after a switch, so a colour from one theme leaks into another.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ThemeParityTests(WpfFixture wpf)
{
    static readonly string[] Themes = [ThemePolicy.Default, ThemePolicy.Matcha, ThemePolicy.Hojicha, ThemePolicy.KuroNight, ThemePolicy.Penguin];

    HashSet<string> KeysSetBy(string theme) => wpf.Run(() =>
    {
        var app = Application.Current;
        app.Resources.Clear();
        app.Resources["QuicksandFont"] = new System.Windows.Media.FontFamily("Segoe UI");
        // ApplyTheme skips a theme that is already applied, so apply a different one first.
        ThemeService.ApplyTheme(new Window(), theme == ThemePolicy.Matcha ? ThemePolicy.Default : ThemePolicy.Matcha);
        app.Resources.Clear();
        app.Resources["QuicksandFont"] = new System.Windows.Media.FontFamily("Segoe UI");
        ThemeService.ApplyTheme(new Window(), theme);
        return app.Resources.Keys.Cast<object>().Select(k => k.ToString()!).Where(k => k != "QuicksandFont").ToHashSet();
    });

    [Fact]
    public void ThemeNamesAreTheOnesThePolicyKnows()
    {
        foreach (string theme in Themes) Assert.Equal(theme, ThemePolicy.Normalize(theme));
    }

    [Fact]
    public void EveryThemeSetsTheSameResources()
    {
        var byTheme = Themes.ToDictionary(t => t, KeysSetBy);
        var all = byTheme.Values.SelectMany(k => k).ToHashSet();
        Assert.True(all.Count > 50, $"Only {all.Count} resources were set; the theme did not apply.");

        var gaps = byTheme
            .Select(p => (Theme: p.Key, Missing: all.Except(p.Value).Order().ToList()))
            .Where(g => g.Missing.Count > 0)
            .Select(g => $"{g.Theme} does not set: {string.Join(", ", g.Missing)}")
            .ToList();
        Assert.True(gaps.Count == 0, string.Join(Environment.NewLine, gaps));
    }
}
