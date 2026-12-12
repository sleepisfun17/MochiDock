using MochiDock.Core;

public class MediaArtLayoutTests
{
    [Theory]
    [InlineData(300, 300, 80)]      // square cover
    [InlineData(1280, 720, 112)]    // 16:9 video frame is capped, so the audio chip keeps its device name
    [InlineData(640, 480, 107)]     // 4:3
    [InlineData(720, 1280, 45)]     // 9:16 Short
    [InlineData(4000, 500, 112)]    // panorama is capped
    [InlineData(0, 0, 80)]
    [InlineData(0, 720, 80)]
    [InlineData(1280, -1, 80)]
    public void TileWidthFollowsAspectWithinLimits(int pixelWidth, int pixelHeight, int expected) =>
        Assert.Equal(expected, MediaArtLayout.TileWidth(pixelWidth, pixelHeight));
}
