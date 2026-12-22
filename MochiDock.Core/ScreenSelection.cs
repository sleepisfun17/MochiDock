namespace MochiDock.Core;

/// <summary>The box dragged over the picture of a display when copying text from the screen.</summary>
public static class ScreenSelection
{
    public const string DefaultHotkey = "Ctrl+Alt+C";
    /// <summary>A smaller box is a click or a slip, not a selection.</summary>
    public const int SmallestPixels = 8;

    /// <summary>
    /// The pixels of the picture under the box, or null when it is too small. The box is given by two opposite corners in the
    /// view's own units, which may lie outside the view (the pointer can leave the display while dragging).
    /// </summary>
    public static (int X, int Y, int Width, int Height)? ToPixels(double x1, double y1, double x2, double y2, double viewWidth, double viewHeight, int pixelWidth, int pixelHeight)
    {
        if (!(viewWidth > 0) || !(viewHeight > 0)) return null;
        var (left, right) = Range(x1, x2, viewWidth, pixelWidth);
        var (top, bottom) = Range(y1, y2, viewHeight, pixelHeight);
        return right - left < SmallestPixels || bottom - top < SmallestPixels ? null : (left, top, right - left, bottom - top);
    }

    private static (int From, int To) Range(double a, double b, double view, int pixels)
    {
        double scale = pixels / view;
        return ((int)Math.Clamp(Math.Floor(Math.Min(a, b) * scale), 0, pixels), (int)Math.Clamp(Math.Ceiling(Math.Max(a, b) * scale), 0, pixels));
    }
}
