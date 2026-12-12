namespace MochiDock.Core;

/// <summary>
/// Size of the Media card's art tile. The height is fixed and the width follows the art's aspect, so a video frame
/// shows nearly whole instead of being cut down to a square.
/// </summary>
public static class MediaArtLayout
{
    public const int Height = 80;
    public const int MinWidth = 45;

    /// <summary>
    /// The widest tile. It leaves the audio output chip about 40 px for the device name at 11 pt; a 16:9 frame
    /// (142 px wide at this height) is centre-cropped by about 10% on each side.
    /// </summary>
    public const int MaxWidth = 112;

    /// <summary>Tile width for art of this pixel size; square when there is no usable size.</summary>
    public static int TileWidth(int pixelWidth, int pixelHeight) =>
        pixelWidth <= 0 || pixelHeight <= 0
            ? Height
            : (int)Math.Clamp(Math.Round((double)Height * pixelWidth / pixelHeight), MinWidth, MaxWidth);
}
