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
        Assert.NotNull(view.FindName("AudioOutputButton"));
        Assert.NotNull(view.FindName("AudioOutputPickerButton"));
        Assert.NotNull(view.FindName("DisplaysTabButton"));
        Assert.NotNull(view.FindName("AppVolumeTabButton"));
        Assert.NotNull(view.FindName("AppVolumeMixer"));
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
}
