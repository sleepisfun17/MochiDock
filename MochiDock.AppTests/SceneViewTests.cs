using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;
using MochiDock.Views.Settings.Sections;
using Xunit;

namespace MochiDock.AppTests;

/// <summary>The row of scene chips and the Scenes page, in both a dark and a light theme.</summary>
[Collection(WpfCollection.Name)]
public sealed class SceneViewTests(WpfFixture wpf)
{
    private static MainViewModel Model(params string[] on)
    {
        AppResources.Load();
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        var settings = new AppSettings();
        foreach (var scene in settings.DeskScenes) scene.Enabled = on.Contains(scene.Id);
        typeof(MainViewModel).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, settings);
        return model;
    }

    private static List<Button> Chips(SceneChips row) => ((StackPanel)row.Children.OfType<ScrollViewer>().Single().Content).Children.OfType<Button>().ToList();

    // Loaded does not fire outside a window, so the row is connected by hand.
    private static void Connect(SceneChips row, MainViewModel? model) =>
        typeof(SceneChips).GetMethod("Follow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(row, [model]);

    [Fact]
    public void AFreshInstallShowsNoScenes() => wpf.Run(() =>
    {
        var row = new SceneChips();
        Connect(row, Model());
        Assert.Equal(Visibility.Collapsed, row.Visibility);
        Assert.Empty(Chips(row));
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void TheRowShowsTheTickedScenesAndMarksTheActiveOne(string theme) => wpf.Run(() =>
    {
        var model = Model("coding", "study", "standby");
        ThemeService.ApplyTheme(new Window(), theme);
        // The card is laid out in the taller dock it gets with scenes (371 less the dock's own 64).
        var card = new QuickControlsCardView();
        var row = (SceneChips)card.FindName("Scenes");
        Connect(row, model);
        typeof(DeskSceneService).GetProperty("ActiveSceneId")!.SetValue(model.Scenes, "study");
        typeof(SceneChips).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(row, null);
        CardPicture.Render(card, 335, "scenes-controls-" + theme);

        Assert.Equal(["Coding scene", "Study scene, active", "StandBy scene"], Chips(row).Select(AutomationProperties.GetName));
        Assert.True(row.ActualHeight is > 20 and <= 36, $"The row is {row.ActualHeight} high.");
        Assert.Single(Chips(row).Select(c => c.TranslatePoint(default, row).Y).Distinct());
        Connect(row, null);
    });

    [Fact]
    public void QuickSettingsHasTheRowToo() => wpf.Run(() =>
    {
        AppResources.Load();
        var card = new SettingsCardView();
        CardPicture.Render(card, 364, "scenes-quick-settings-none");
        var row = CardPicture.Descendants(card).OfType<SceneChips>().Single();
        Assert.Equal(0, row.ActualHeight);
        Connect(row, Model("coding", "gaming"));
        CardPicture.Render(card, 364, "scenes-quick-settings");
        Assert.Equal(2, Chips(row).Count);
        Assert.True(row.ActualHeight > 20);
        Connect(row, null);
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void TheScenesPageDrawsItsListAndEditor(string theme) => wpf.Run(() =>
    {
        var model = Model("coding", "study");
        model.Settings.DeskScenes[0].Hotkey = "Ctrl+Alt+F1";
        model.Settings.DeskScenes[0].LaunchTargets = ["https://example.com", "notepad.exe"];
        model.Settings.DeskScenes[0].AudioOutputDeviceId = "not-here";
        typeof(MainViewModel).GetField("_audioService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, RuntimeHelpers.GetUninitializedObject(typeof(AudioEndpointService)));
        ThemeService.ApplyTheme(new Window(), theme);
        model.SceneHotkeyProblem = "Coding: Ctrl+Alt+F1 is already used by MochiDock or another program.";
        var page = new ScenesSectionView { DataContext = model };
        typeof(ScenesSectionView).BaseType!.GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null);
        CardPicture.Render(page, 1250, "scenes-settings-" + theme);

        Assert.Equal(4, ((StackPanel)page.FindName("SceneList")).Children.Count);
        Assert.Equal("Coding", ((TextBox)page.FindName("NameBox")).Text);
        Assert.Equal("Ctrl+Alt+F1", ((TextBox)page.FindName("HotkeyBox")).Text);
        Assert.Equal("Not connected now", ((ComboBoxItem)((ComboBox)page.FindName("AudioCombo")).SelectedItem).Content);
        Assert.Equal("Off", ((ComboBoxItem)((ComboBox)page.FindName("QuietCombo")).SelectedItem).Content);
        Assert.Equal("Leave unchanged", ((ComboBoxItem)((ComboBox)page.FindName("ThemeCombo")).SelectedItem).Content);
        Assert.StartsWith("Line 2:", ((MochiDock.Views.Settings.SettingRow)page.FindName("LaunchRow")).Validation);
    });
}
