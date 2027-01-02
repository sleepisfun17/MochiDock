using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MochiDock.Services;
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
        var view = new QuickControlsCardView { Width = 620, Height = 335 };
        view.Measure(new Size(620, 335));
        view.Arrange(new Rect(0, 0, 620, 335));
        view.UpdateLayout();

        Assert.True(view.DesiredSize.Height <= 335, $"The card wants {view.DesiredSize.Height} DIPs.");
        Assert.NotNull(view.FindName("TilesGrid"));
        Assert.NotNull(view.FindName("DisplaysPanel"));
    });

    // The speakers of the PC are not touched: the card has no audio service here and is only told what to show.
    [Theory]
    [InlineData("Default")]
    [InlineData("Matcha")]
    public void TheMuteButtonShowsWhetherTheSpeakersAreMuted(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var view = new QuickControlsCardView();
        CardPicture.Render(view, 335, $"mute-off-{theme}");
        var button = (Button)view.FindName("MuteButton");
        var show = typeof(QuickControlsCardView).GetMethod("ShowVolume", BindingFlags.Instance | BindingFlags.NonPublic)!;
        System.Windows.Shapes.Path Icon() { view.UpdateLayout(); return CardPicture.Descendants(button).OfType<System.Windows.Shapes.Path>().Single(); }

        show.Invoke(view, [40f, false]);
        string on = Icon().Data.ToString();
        Assert.Equal("Mute the speakers", AutomationProperties.GetName(button));

        show.Invoke(view, [40f, true]);
        Assert.NotEqual(on, Icon().Data.ToString());
        Assert.Same(view.FindResource("IslandRedBrush"), Icon().Stroke);
        Assert.Equal("Unmute the speakers", button.ToolTip);
        CardPicture.Render(view, 335, $"mute-on-{theme}");

        show.Invoke(view, [40f, false]);
        Assert.Equal(on, Icon().Data.ToString());
    });
}
