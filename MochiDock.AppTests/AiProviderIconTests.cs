using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Helpers;

namespace MochiDock.AppTests;

/// <summary>The AI logos in the taskbar are drawn once and kept, except an empty picture from a time without a display.</summary>
[Collection(WpfCollection.Name)]
public sealed class AiProviderIconTests(WpfFixture wpf)
{
    [Fact]
    public void ALogoIsDrawnOnceAndKept() => wpf.Run(() =>
    {
        var logo = AiProviderIcons.CreateBitmap("claude", 40)!;
        var pixels = new byte[40 * 40 * 4];
        logo.CopyPixels(pixels, 40 * 4, 0);
        Assert.Contains(pixels, b => b != 0);
        Assert.Same(logo, AiProviderIcons.CreateBitmap("claude", 40));
        Assert.Null(AiProviderIcons.CreateBitmap("nobody", 40));
    });

    [Fact]
    public void AnEmptyPictureIsDrawnAgain() => wpf.Run(() =>
    {
        var key = ("test-empty", 2, 0u);
        BitmapSource Picture(byte value) => BitmapSource.Create(2, 2, 96, 96, PixelFormats.Pbgra32, null, Enumerable.Repeat(value, 16).ToArray(), 8);
        BitmapSource empty = Picture(0), drawn = Picture(255);

        Assert.Same(empty, AiProviderIcons.Keep(key, _ => empty));
        Assert.Same(drawn, AiProviderIcons.Keep(key, _ => drawn));
        Assert.Same(drawn, AiProviderIcons.Keep(key, _ => empty));   // kept now, so not drawn again
    });
}
