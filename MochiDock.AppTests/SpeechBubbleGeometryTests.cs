using System.Windows;
using MochiDock.Controls;

namespace MochiDock.AppTests;

/// <summary>The Desktop Companion speech bubble is one outline whose tail reaches past the body at the requested x.</summary>
[Collection(WpfCollection.Name)]
public sealed class SpeechBubbleGeometryTests(WpfFixture wpf)
{
    [Theory]
    [InlineData(false, 40.0)]
    [InlineData(false, 100.0)]
    [InlineData(true, 40.0)]
    [InlineData(true, 150.0)]
    public void TheTailReachesPastTheBodyAtTheRequestedX(bool tailOnTop, double tailX) => wpf.Run(() =>
    {
        const double width = 180, height = 44;
        var geometry = SpeechBubbleGeometry.Build(width, height, 12, tailX, tailOnTop);
        var bounds = geometry.Bounds;

        Assert.Equal(0, bounds.Left, 1);
        Assert.Equal(width, bounds.Right, 1);
        Assert.Equal(0, bounds.Top, 1);
        Assert.Equal(height + SpeechBubbleGeometry.TailHeight, bounds.Bottom, 1);

        // Just inside the tip the outline is filled at the tail's x and empty a little to either side.
        double nearTip = tailOnTop ? 1.5 : height + SpeechBubbleGeometry.TailHeight - 1.5;
        Assert.True(geometry.FillContains(new Point(tailX, nearTip)));
        Assert.False(geometry.FillContains(new Point(tailX - 6, nearTip)));
        Assert.False(geometry.FillContains(new Point(tailX + 6, nearTip)));

        // The body sits on the other side of the tail.
        double bodyMiddle = tailOnTop ? SpeechBubbleGeometry.TailHeight + height / 2 : height / 2;
        Assert.True(geometry.FillContains(new Point(width / 2, bodyMiddle)));
    });

    [Fact]
    public void ATailNearACornerIsKeptOnTheStraightEdge() => wpf.Run(() =>
    {
        var geometry = SpeechBubbleGeometry.Build(180, 44, 12, tailX: 0, tailOnTop: false);
        double nearTip = 44 + SpeechBubbleGeometry.TailHeight - 1.5;
        Assert.True(geometry.FillContains(new Point(12 + SpeechBubbleGeometry.TailWidth / 2, nearTip)));
    });
}
