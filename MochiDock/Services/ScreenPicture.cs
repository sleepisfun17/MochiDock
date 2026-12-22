using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace MochiDock.Services;

/// <summary>A picture of one display, taken from the screen and kept in memory only.</summary>
public static class ScreenPicture
{
    private const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, uint operation);

    /// <summary>The display at <paramref name="bounds"/> (real pixels), or null when Windows does not allow it.</summary>
    public static BitmapSource? Take(MonitorRect bounds)
    {
        IntPtr screen = GetDC(IntPtr.Zero), memory = IntPtr.Zero, bitmap = IntPtr.Zero;
        if (screen == IntPtr.Zero) return null;
        try
        {
            memory = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) return null;
            IntPtr before = SelectObject(memory, bitmap);
            bool copied = BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.Left, bounds.Top, SRCCOPY | CAPTUREBLT);
            SelectObject(memory, before);
            if (!copied) return null;
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return picture;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>The color of one pixel.</summary>
    public static System.Windows.Media.Color ColorAt(BitmapSource picture, int x, int y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(new CroppedBitmap(picture, new Int32Rect(x, y, 1, 1)), System.Windows.Media.PixelFormats.Bgr32, null, 0).CopyPixels(pixel, 4, 0);
        return System.Windows.Media.Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    /// <summary>One part of a picture as PNG. Safe on any thread, because the picture is frozen.</summary>
    public static byte[] Crop(BitmapSource picture, Int32Rect part)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(picture, part)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
