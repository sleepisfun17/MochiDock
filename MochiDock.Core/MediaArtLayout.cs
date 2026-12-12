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

    /// <summary>Tile width for art of this pixel size; square when there is no usable size.</summary>
    public static int TileWidth(int pixelWidth, int pixelHeight) =>
        pixelWidth <= 0 || pixelHeight <= 0
            ? Height
            : (int)Math.Clamp(Math.Round((double)Height * pixelWidth / pixelHeight), MinWidth, MaxWidth);
}
