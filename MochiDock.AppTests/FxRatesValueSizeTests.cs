using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MochiDock.Controls;
using MochiDock.Views.Cards;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class FxRatesValueSizeTests(WpfFixture wpf)
{
    // The app's implicit TextBlock style (12 pt) used to beat the inherited font size of the rolling value, so the rates looked smaller.
    [Fact]
    public void TheRateValuesAreDrawnAt17InTheRealCard() => wpf.Run(() =>
    {
        AppResources.Load();
        var view = new FxRatesCardView { Width = 760, Height = 360 };
        view.Measure(new Size(760, 360));
        view.Arrange(new Rect(0, 0, 760, 360));
        view.UpdateLayout();

        var sizes = new List<double>();
        var stack = new Stack<DependencyObject>();
        stack.Push(view);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) stack.Push(VisualTreeHelper.GetChild(node, i));
            if (node is RollingNumberTextBlock roller)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(roller); i++)
                    if (VisualTreeHelper.GetChild(roller, i) is TextBlock text) sizes.Add(text.FontSize);
        }

        Assert.NotEmpty(sizes);
        Assert.All(sizes, size => Assert.Equal(17, size));
    });
}
