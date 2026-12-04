using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Core;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>
/// Holiday labels on the Today card draw their flags. Windows' emoji font has no country flags, so a regional-indicator pair
/// (🇯🇵, 🇮🇩) would show as the letters "JP" or "ID"; no label may contain one.
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class HolidayLabelTests(WpfFixture wpf)
{
    private static readonly HolidayItem Japan = new("2026-01-01", "元日", "New Year's Day", "jp");
    private static readonly HolidayItem Indonesia = new("2026-12-25", "Hari Raya Natal", "Christmas Day", "id");

    private static bool HasRegionalIndicator(string text) =>
        text.EnumerateRunes().Any(r => r.Value is >= 0x1F1E6 and <= 0x1F1FF);

    [Fact]
    public void TheBannerShowsADrawnFlagBeforeEachNameAndNoFlagLetters() => wpf.Run(() =>
    {
        var text = new TextBlock();
        HolidayLabel.Fill(text, new[] { Japan, Indonesia }, onePerLine: false);

        var inlines = text.Inlines.ToList();
        Assert.Equal(2, inlines.OfType<InlineUIContainer>().Count());
        Assert.IsType<InlineUIContainer>(inlines[0]);
        string written = string.Concat(inlines.OfType<Run>().Select(r => r.Text));
        Assert.Equal(" 元日 (New Year's Day) ·  Hari Raya Natal (Christmas Day)", written);
        Assert.False(HasRegionalIndicator(written));
        Assert.Empty(inlines.OfType<LineBreak>());
    });

    [Fact]
    public void TheDayTooltipListsOneHolidayPerLine() => wpf.Run(() =>
    {
        var tip = HolidayLabel.ToolTip(new[] { Japan, Indonesia });
        Assert.Single(tip.Inlines.OfType<LineBreak>());
        Assert.Equal(2, tip.Inlines.OfType<InlineUIContainer>().Count());
    });

    [Fact]
    public void JapanIsWhiteWithARedDiscAndIndonesiaIsRedOverWhite() => wpf.Run(() =>
    {
        var japan = (Grid)((Border)HolidayLabel.Flag("jp")).Child;
        Assert.Equal(Colors.White, ((SolidColorBrush)((Rectangle)japan.Children[0]).Fill).Color);
        Assert.IsType<Ellipse>(japan.Children[1]);

        var indonesia = (Grid)((Border)HolidayLabel.Flag("id")).Child;
        Assert.Equal(2, indonesia.RowDefinitions.Count);
        var top = (Rectangle)indonesia.Children[0];
        var bottom = (Rectangle)indonesia.Children[1];
        Assert.Equal(0, Grid.GetRow(top));
        Assert.Equal(1, Grid.GetRow(bottom));
        Assert.Equal(Colors.White, ((SolidColorBrush)bottom.Fill).Color);
        Assert.NotEqual(Colors.White, ((SolidColorBrush)top.Fill).Color);
    });
}
