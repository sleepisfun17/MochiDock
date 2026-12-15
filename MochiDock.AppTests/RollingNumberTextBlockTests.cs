using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MochiDock.Controls;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class RollingNumberTextBlockTests(WpfFixture wpf)
{
    [Fact]
    public void TheValueKeepsTheFontSizeWeightAndBrushItWasGiven() => wpf.Run(() =>
    {
        var brush = Brushes.Red;
        var roller = new RollingNumberTextBlock { Text = "¥161.93" };
        TextElement.SetFontSize(roller, 17);
        TextElement.SetFontWeight(roller, FontWeights.SemiBold);
        TextElement.SetForeground(roller, brush);
        var host = new Grid { Width = 200, Height = 40 };
        host.Children.Add(roller);
        host.Measure(new Size(200, 40));
        host.Arrange(new Rect(0, 0, 200, 40));
        host.UpdateLayout();

        var texts = new List<TextBlock>();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(roller); i++)
            if (VisualTreeHelper.GetChild(roller, i) is TextBlock t) texts.Add(t);

        Assert.Equal(2, texts.Count);
        foreach (var t in texts)
        {
            Assert.Equal(17, t.FontSize);
            Assert.Equal(FontWeights.SemiBold, t.FontWeight);
            Assert.Same(brush, t.Foreground);
        }
    });
}
