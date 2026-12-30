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
        var view = new QuickControlsCardView { Width = 620, Height = 335 };
        view.Measure(new Size(620, 335));
        view.Arrange(new Rect(0, 0, 620, 335));
        view.UpdateLayout();

        Assert.True(view.DesiredSize.Height <= 335, $"The card wants {view.DesiredSize.Height} DIPs.");
        var audioButton = Assert.IsType<AudioOutputButton>(view.FindName("AudioOutputButton"));
        Assert.True(audioButton.ShowPickerButton);
        Assert.NotNull(audioButton.FindName("PickerButton"));
        Assert.NotNull(view.FindName("DisplaysTabButton"));
        Assert.NotNull(view.FindName("AppVolumeTabButton"));
        Assert.NotNull(view.FindName("AppVolumeMixer"));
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
}
