using MochiDock.Core;

public class MediaArtLayoutTests
{
    [Theory]
    [InlineData(300, 300, 80)]      // square cover
    [InlineData(1280, 720, 142)]    // 16:9 video frame
    [InlineData(640, 480, 107)]     // 4:3
    [InlineData(720, 1280, 45)]     // 9:16 Short
    [InlineData(4000, 500, 142)]    // panorama is capped
    [InlineData(0, 0, 80)]
    [InlineData(0, 720, 80)]
    [InlineData(1280, -1, 80)]
    public void TileWidthFollowsAspectWithinLimits(int pixelWidth, int pixelHeight, int expected) =>
        Assert.Equal(expected, MediaArtLayout.TileWidth(pixelWidth, pixelHeight));

    [Theory]
    [InlineData(300, 300, true)]    // square cover keeps the name
    [InlineData(640, 480, true)]    // 4:3 (107 wide) keeps the name
    [InlineData(720, 1280, true)]   // narrow Short keeps the name
    [InlineData(1280, 720, false)]  // 16:9 video: icon only
    [InlineData(0, 0, true)]        // no art: square placeholder
    public void DeviceNameHidesOnlyBesideWideArt(int pixelWidth, int pixelHeight, bool expected) =>
        Assert.Equal(expected, MediaArtLayout.ShowsDeviceName(MediaArtLayout.TileWidth(pixelWidth, pixelHeight)));

    [Fact]
    public void DeviceNameThresholdSitsInsideTileRange()
    {
        Assert.True(MediaArtLayout.ShowsDeviceName(MediaArtLayout.DeviceNameMaxTileWidth));
        Assert.False(MediaArtLayout.ShowsDeviceName(MediaArtLayout.DeviceNameMaxTileWidth + 1));
        Assert.InRange(MediaArtLayout.DeviceNameMaxTileWidth, MediaArtLayout.Height, MediaArtLayout.MaxWidth - 1);
    }
}
