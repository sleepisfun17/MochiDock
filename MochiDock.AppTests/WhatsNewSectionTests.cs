using System.Windows;
using System.Windows.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Settings.Sections;

namespace MochiDock.AppTests;

/// <summary>The What's New page in Settings: which versions it lists, which start open, and the search.</summary>
[Collection(WpfCollection.Name)]
public sealed class WhatsNewSectionTests(WpfFixture wpf)
{
    private static readonly ReleaseNotes Newest = new("99.1.0", new DateOnly(2027, 1, 5), [new("Added", "Later", "a feature that is not installed yet.")]);
    private static readonly ReleaseNotes Between = new("99.0.0", new DateOnly(2027, 1, 2), [new("Fixed", "", "Something small.")]);

    private static IReadOnlyList<ReleaseNotes> History()
    {
        using var stream = typeof(UpdatesViewModel).Assembly.GetManifestResourceStream("MochiDock.CHANGELOG.md")!;
        using var reader = new System.IO.StreamReader(stream);
        return ReleaseHistory.ParseChangelog(reader.ReadToEnd());
    }

    private static List<WhatsNewSectionView.ReleaseItem> Items(WhatsNewSectionView view) =>
        ((ItemsControl)view.FindName("ReleaseList")).ItemsSource.Cast<WhatsNewSectionView.ReleaseItem>().ToList();

    private static void Load(string theme)
    {
        AppResources.Load();
        Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MochiDock;component/Views/Settings/SettingsResources.xaml", UriKind.Relative) });
        ThemeService.ApplyTheme(new Window(), theme);
    }

    [Fact]
    public void TheInstalledVersionIsOpenAndOlderOnesAreOneLine() => wpf.Run(() =>
    {
        var history = History();
        foreach (string theme in new[] { ThemePolicy.Matcha, ThemePolicy.Default })
        {
            Load(theme);
            var view = new WhatsNewSectionView();
            view.ShowReleases([], history, history[0].Version);
            CardPicture.Render(view, 900, $"whatsnew-{theme}");

            var items = Items(view);
            Assert.Equal(history.Count, items.Count);
            Assert.Equal("Installed", items[0].Badge);
            Assert.All(items.Skip(1), i => Assert.False(i.HasBadge));
            Assert.Equal([history[0].Version], items.Where(i => i.IsExpanded).Select(i => i.Version));
            Assert.All(items, i => Assert.NotEmpty(i.Date));
            Assert.Equal(history.Count, CardPicture.Descendants(view).OfType<Expander>().Count());
        }
    });

    [Fact]
    public void AWaitingUpdateIsOnTopAndWhatTheUserOpenedStaysOpen() => wpf.Run(() =>
    {
        Load(ThemePolicy.Default);
        var history = History();
        var view = new WhatsNewSectionView();
        view.ShowReleases([], history, history[0].Version);
        Items(view)[0].IsExpanded = false;
        Items(view)[3].IsExpanded = true;

        view.ShowReleases([Newest, Between], history, history[0].Version);
        CardPicture.Render(view, 700, "whatsnew-available");

        var items = Items(view);
        Assert.Equal(["Available", "Not installed", "Installed", ""], items.Take(4).Select(i => i.Badge));
        Assert.Equal([true, true, false, false, false, true, false], items.Take(7).Select(i => i.IsExpanded));

        // The same content again (a settings change) keeps the same list, so nothing flickers.
        view.ShowReleases([Newest, Between], history, history[0].Version);
        Assert.Same(items[0], Items(view)[0]);
    });

    [Fact]
    public void SearchOpensOnlyTheMatchingChanges() => wpf.Run(() =>
    {
        Load(ThemePolicy.Matcha);
        var history = History();
        var view = new WhatsNewSectionView();
        ((TextBox)view.FindName("FindBox")).Text = "clipboard";
        view.ShowReleases([], history, history[0].Version);
        CardPicture.Render(view, 900, "whatsnew-search");

        var items = Items(view);
        Assert.InRange(items.Count, 3, history.Count - 1);
        Assert.All(items, i => Assert.True(i.IsExpanded));
        Assert.All(items.SelectMany(i => i.ShownGroups).SelectMany(g => g.Changes),
            c => Assert.Contains("clipboard", c.Title + c.Text + c.Category, StringComparison.OrdinalIgnoreCase));

        ((TextBox)view.FindName("FindBox")).Text = "zzz nothing";
        view.ShowReleases([], history, history[0].Version);
        Assert.Empty(Items(view));
        Assert.Equal(Visibility.Visible, ((TextBlock)view.FindName("NothingFoundText")).Visibility);
    });
}
