namespace MochiDock.Core;

/// <summary>The color picker: one pixel of the picture of a display, and where its magnifier stands.</summary>
public static class ScreenColor
{
    public const string DefaultHotkey = "Ctrl+Alt+P";
    /// <summary>The magnifier shows this many pixels each way; odd, so one is in the middle.</summary>
    public const int Across = 15;

    /// <summary>The pixel of the picture under a point of the view, or null outside it.</summary>
    public static (int X, int Y)? PixelAt(double x, double y, double viewWidth, double viewHeight, int pixelWidth, int pixelHeight)
    {
        if (!(viewWidth > 0) || !(viewHeight > 0) || x < 0 || y < 0 || x >= viewWidth || y >= viewHeight) return null;
        return (Math.Min(pixelWidth - 1, (int)(x * pixelWidth / viewWidth)), Math.Min(pixelHeight - 1, (int)(y * pixelHeight / viewHeight)));
    }

    public static string Hex(byte red, byte green, byte blue) => $"#{red:X2}{green:X2}{blue:X2}";

    /// <summary>Where a box of <paramref name="size"/> starts so it stands beside the pointer and stays inside the view: after it, or before it when there is no room.</summary>
    public static double Beside(double pointer, double size, double view, double gap = 20) =>
        pointer + gap + size <= view ? pointer + gap : Math.Max(0, pointer - gap - size);
}
