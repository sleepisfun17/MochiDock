using MochiDock.Core;
using MochiDock.Services;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class TaskbarReadoutOledTests(WpfFixture wpf)
{
    private static readonly TaskbarBlock[] Blocks =
    [
        new TaskbarBlock(TaskbarBlockKind.System, "CPU 12%", "GPU 4%", TopWarn: false, BottomWarn: false, "CPU 12%"),
        new TaskbarBlock(TaskbarBlockKind.Weather, "18°C", "", TopWarn: false, BottomWarn: false, "Clear"),
    ];

    private static TaskbarRender Render(double dpi, int heightPx, TaskbarOledFrame frame, bool background = false) =>
        TaskbarReadoutRenderer.Render(Blocks, dpi, darkTaskbar: true, heightPx, background, new TaskbarAppearance { Oled = frame })!;

    [Fact]
    public void OffFrameMatchesTheUnstyledRender() => wpf.Run(() =>
    {
        var plain = TaskbarReadoutRenderer.Render(Blocks, 96, true, 48)!;
        var off = Render(96, 48, TaskbarOledFrame.Off);
        Assert.Equal(plain.Width, off.Width);
        Assert.Equal(plain.Pixels, off.Pixels);
    });

    [Theory]
    [InlineData(96, 48)]
    [InlineData(120, 60)]
    [InlineData(144, 72)]
    [InlineData(192, 96)]
    public void EnabledWidthIsConstantAcrossEveryShiftStep(double dpi, int heightPx) => wpf.Run(() =>
    {
        int baseWidth = Render(dpi, heightPx, TaskbarOledFrame.Off).Width;
        for (int step = 0; step < 15; step++)
        {
            var (x, y) = OledCarePolicy.ShiftForStep(step, allowVertical: true);
            Assert.Equal(baseWidth + 2 * OledCarePolicy.MaxShiftX, Render(dpi, heightPx, new TaskbarOledFrame(true, x, y, false)).Width);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShiftedContentNeverTouchesTheEdges(bool plate) => wpf.Run(() =>
    {
        foreach (var (x, y) in new[] { (3, 2), (-3, -2), (3, -2), (-3, 2) })
        {
            var r = Render(96, 48, new TaskbarOledFrame(true, x, y, false), plate);
            // Pixels with real ink (alpha above the alpha-1 hit fill): the outer columns and rows must stay empty.
            bool Ink(int px, int py) => r.Pixels[(py * r.Width + px) * 4 + 3] > 8;
            // The plate may reach the bitmap edge at the largest shift (it fits exactly); text and pills never do.
            if (!plate) for (int py = 0; py < r.Height; py++) { Assert.False(Ink(0, py)); Assert.False(Ink(r.Width - 1, py)); }
            for (int px = 0; px < r.Width; px++) { Assert.False(Ink(px, 0)); Assert.False(Ink(px, r.Height - 1)); }
        }
    });

    [Fact]
    public void DimmedContentIsFainterButStillHitTestable() => wpf.Run(() =>
    {
        var bright = Render(96, 48, new TaskbarOledFrame(true, 0, 0, false));
        var dim = Render(96, 48, new TaskbarOledFrame(true, 0, 0, true));
        byte MaxAlpha(TaskbarRender r) { byte m = 0; for (int i = 3; i < r.Pixels.Length; i += 4) m = Math.Max(m, r.Pixels[i]); return m; }
        byte MinAlpha(TaskbarRender r) { byte m = 255; for (int i = 3; i < r.Pixels.Length; i += 4) m = Math.Min(m, r.Pixels[i]); return m; }
        Assert.True(MaxAlpha(dim) <= (byte)Math.Ceiling(OledCarePolicy.DimOpacity * 255) + 2);
        Assert.True(MaxAlpha(dim) < MaxAlpha(bright));
        Assert.True(MinAlpha(dim) >= 1);   // the alpha-1 fill keeps hover and clicks working
    });

    [Fact]
    public void HitRectsCoverTheWholeBitmapWhenShifted() => wpf.Run(() =>
    {
        var r = Render(96, 48, new TaskbarOledFrame(true, 2, 0, false));
        Assert.Equal(0, r.Blocks[0].Pixels.Left);
        Assert.Equal(r.Width, r.Blocks[^1].Pixels.Right, 3);
        Assert.Equal(r.Blocks[0].Pixels.Right, r.Blocks[1].Pixels.Left, 3);
    });
}
