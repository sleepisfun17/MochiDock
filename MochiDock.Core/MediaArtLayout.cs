namespace MochiDock.Core;

/// <summary>
/// Size of the Media card's art tile. The height is fixed and the width follows the art's aspect, so a 16:9 video
/// frame is shown whole instead of being cut down to a square.
/// </summary>
public static class MediaArtLayout
{
    public const int Height = 80;
    public const int MinWidth = 45;
    public const int MaxWidth = 142;

    /// <summary>
    /// The widest tile that still leaves the audio output chip room for a readable device name (about 40 px of text
    /// at 11 pt). Above it the chip shows only its icon and the name moves to the tooltip.
    /// </summary>
    public const int DeviceNameMaxTileWidth = 112;

    /// <summary>Whether the audio output chip beside a tile of this width shows the device name.</summary>
    public static bool ShowsDeviceName(int tileWidth) => tileWidth <= DeviceNameMaxTileWidth;

    /// <summary>Tile width for art of this pixel size; square when there is no usable size.</summary>
    public static int TileWidth(int pixelWidth, int pixelHeight) =>
        pixelWidth <= 0 || pixelHeight <= 0
            ? Height
            : (int)Math.Clamp(Math.Round((double)Height * pixelWidth / pixelHeight), MinWidth, MaxWidth);
}
