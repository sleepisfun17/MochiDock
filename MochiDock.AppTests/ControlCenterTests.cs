using System.Windows;
using MochiDock.Controls;
using MochiDock.Views.Cards;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class ControlCenterTests(WpfFixture wpf)
{
    [Fact]
    public void QuickControlsCardIncludesAudioSwitcherAndAppVolumeMixerWithinHeight() => wpf.Run(() =>
    {
        AppResources.Load();
        // Content area height inside the 365 DIP expanded card (minus ~60 DIP dock header & padding).
        const double contentHeight = 305;
        var view = new QuickControlsCardView { Width = 592, Height = contentHeight };
        view.Measure(new Size(592, contentHeight));
        view.Arrange(new Rect(0, 0, 592, contentHeight));
        view.UpdateLayout();

        Assert.True(view.DesiredSize.Height <= contentHeight, $"The card wants {view.DesiredSize.Height} DIPs.");
        var audioButton = Assert.IsType<AudioOutputButton>(view.FindName("AudioOutputButton"));
        Assert.True(audioButton.ShowPickerButton);
        Assert.NotNull(audioButton.FindName("PickerButton"));
        Assert.NotNull(view.FindName("DisplaysTabButton"));
        Assert.NotNull(view.FindName("AppVolumeTabButton"));
        Assert.NotNull(view.FindName("AppVolumeMixer"));

        // Every toggle tile must have enough vertical room so the title never clips into the top icon/toggle row.
        var tilesGrid = Assert.IsType<System.Windows.Controls.Primitives.UniformGrid>(view.FindName("TilesGrid"));
        Assert.Equal(7, tilesGrid.Children.Count);
        foreach (System.Windows.Controls.Border tile in tilesGrid.Children)
        {
            var grid = Assert.IsType<System.Windows.Controls.Grid>(tile.Child);
            var toggle = grid.Children.OfType<System.Windows.Controls.CheckBox>().Single();
            var textPanel = grid.Children.OfType<System.Windows.Controls.StackPanel>().Single();
            var toggleBottom = toggle.TranslatePoint(new Point(0, toggle.ActualHeight), grid).Y;
            var textTop = textPanel.TranslatePoint(new Point(0, 0), grid).Y;
            var textBottom = textPanel.TranslatePoint(new Point(0, textPanel.ActualHeight), grid).Y;
            Assert.True(textTop >= toggleBottom - 0.5, $"Tile text top ({textTop:F1}) overlaps toggle bottom ({toggleBottom:F1}).");
            Assert.True(textBottom <= grid.ActualHeight + 0.5, $"Tile text bottom ({textBottom:F1}) overflows grid height ({grid.ActualHeight:F1}).");
        }
    });

    [Fact]
    public void ModernMenuStylesAreAvailableInApplicationResources() => wpf.Run(() =>
    {
        AppResources.Load();
        Assert.NotNull(Application.Current.TryFindResource("ModernTrayMenuStyle"));
        Assert.NotNull(Application.Current.TryFindResource("ModernTrayMenuItemStyle"));
        Assert.NotNull(Application.Current.TryFindResource("ModernTraySeparatorStyle"));
    });

    [Fact]
    public void AppVolumeMixerControlBuildsWithAppResources() => wpf.Run(() =>
    {
        AppResources.Load();
        var mixer = new AppVolumeMixerControl { Width = 340, Height = 240 };
        mixer.Measure(new Size(340, 240));
        mixer.Arrange(new Rect(0, 0, 340, 240));
        mixer.UpdateLayout();

        Assert.NotNull(mixer.FindName("RowsList"));
        Assert.NotNull(mixer.FindName("EmptyText"));
    });

    [Fact]
    public void RestingCapsuleClockStaysNonEmptyWhileExpanded() => wpf.Run(() =>
    {
        var model = (ViewModels.MainViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ViewModels.MainViewModel));
        static void Set(ViewModels.MainViewModel m, string field, object value) =>
            typeof(ViewModels.MainViewModel).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(m, value);

        Set(model, "_settings", new Models.AppSettings());
        Set(model, "_notificationQueue", new List<ViewModels.IslandCardType>());
        Set(model, "_currentMedia", new Models.MediaInfo());
        Set(model, "_hardwareStats", new Services.HardwareStats());
        Set(model, "_prayerCountdown", new Core.PrayerCountdownState());
        Set(model, "_isExpanded", true);

        Assert.False(string.IsNullOrEmpty(model.CurrentTimeText));
        Assert.Equal(model.CurrentTimeText, model.CompactCapsuleText);
        Assert.True(model.IsRestingClockPill);
    });

    [Fact]
    public void ModernDarkSliderEnablesDragAnywhereAndSnapsTicks() => wpf.Run(() =>
    {
        AppResources.Load();
        var slider = new System.Windows.Controls.Slider
        {
            Style = (Style)Application.Current.FindResource("ModernDarkSlider"),
            Minimum = 0,
            Maximum = 100,
            IsSnapToTickEnabled = true,
            TickFrequency = 5,
        };
        slider.ApplyTemplate();

        Assert.True(SliderDragAnywhere.GetEnabled(slider));
        Assert.Equal(35, SliderDragAnywhere.ClampAndSnap(slider, 33.8));
        Assert.Equal(100, SliderDragAnywhere.ClampAndSnap(slider, 140));
        Assert.Equal(0, SliderDragAnywhere.ClampAndSnap(slider, -12));
    });

    [Fact]
    public void ModernDarkComboBoxEnablesWheelGuard() => wpf.Run(() =>
    {
        AppResources.Load();
        var combo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)Application.Current.FindResource("ModernDarkComboBox"),
        };
        combo.ApplyTemplate();

        Assert.True(ComboBoxWheelGuard.GetEnabled(combo));
    });
}
