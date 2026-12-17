using System.Windows;
using MochiDock.Views.Cards;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class QuickControlsCardTests(WpfFixture wpf)
{
    // The card is built from the app's own resources (styles and brushes); a missing key would throw here, and the content has to fit the card height.
    [Fact]
    public void TheCardBuildsWithTheAppResourcesAndFitsItsHeight() => wpf.Run(() =>
    {
        AppResources.Load();
        var view = new QuickControlsCardView { Width = 620, Height = 170 };
        view.Measure(new Size(620, 170));
        view.Arrange(new Rect(0, 0, 620, 170));
        view.UpdateLayout();

        Assert.True(view.DesiredSize.Height <= 170, $"The card wants {view.DesiredSize.Height} DIPs.");
        Assert.NotNull(view.FindName("WifiSwitch"));
        Assert.NotNull(view.FindName("BluetoothSwitch"));
        Assert.NotNull(view.FindName("BrightnessSlider"));
    });
}
