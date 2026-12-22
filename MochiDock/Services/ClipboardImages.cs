using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Models;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace MochiDock.Services;

/// <summary>Reads images from the clipboard, keeps them as PNG in memory and puts them back. Nothing is written to disk here.</summary>
public static class ClipboardImages
{
    private const string PngFormat = "PNG";
    private const int ThumbnailWidth = 480, ThumbnailHeight = 300;

    /// <summary>
    /// The image on the clipboard: PNG bytes when the app offers them (they keep transparency), else a frozen bitmap. Null when
    /// there is none. Call on the UI thread; <see cref="ToItem"/> does the slow part on any thread.
    /// </summary>
    public static object? Read(IDataObject data)
    {
        if (data.GetDataPresent(PngFormat, false) && data.GetData(PngFormat, false) is MemoryStream { Length: > 0 and <= ClipboardPolicy.MaxImageBytes } png)
            return png.ToArray();
        if (!data.GetDataPresent(DataFormats.Bitmap, true) || data.GetData(DataFormats.Bitmap, true) is not BitmapSource bitmap) return null;
        if (!ClipboardPolicy.IsUsableImage(bitmap.PixelWidth, bitmap.PixelHeight)) return null;
        // This format has no dependable transparency: some apps leave it all zero, which would show an empty picture.
        return Opaque(bitmap);
    }

    /// <summary>A history item for what <see cref="Read"/> returned, or null when it is not a usable image.</summary>
    public static ClipboardHistoryItem? ToItem(object raw)
    {
        BitmapSource bitmap;
        byte[] png;
        if (raw is byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            if (!ClipboardPolicy.IsUsableImage(frame.PixelWidth, frame.PixelHeight)) return null;
            bitmap = Decode(bytes);
            png = bytes;
        }
        else
        {
            bitmap = (BitmapSource)raw;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            png = stream.ToArray();
            if (png.Length > ClipboardPolicy.MaxImageBytes) return null;
        }
        return new ClipboardHistoryItem
        {
            ImagePng = png,
            ImageKey = Key(bitmap),
            ImageWidth = bitmap.PixelWidth,
            ImageHeight = bitmap.PixelHeight,
            Thumbnail = Thumbnail(bitmap),
        };
    }

    public static BitmapSource Decode(byte[] png)
    {
        using var stream = new MemoryStream(png, writable: false);
        var bitmap = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        bitmap.Freeze();
        return bitmap;
    }

    public static void Copy(byte[] png)
    {
        var data = new System.Windows.DataObject();
        data.SetImage(Decode(png));
        data.SetData(PngFormat, new MemoryStream(png), false);
        System.Windows.Clipboard.SetDataObject(data, true);
    }

    private static BitmapSource Opaque(BitmapSource bitmap)
    {
        var copy = new CachedBitmap(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr32, null, 0), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        copy.Freeze();
        return copy;
    }

    // From the pixels, so the same picture offered as PNG and as a bitmap is one item.
    private static string Key(BitmapSource bitmap)
    {
        var plain = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);
        int stride = (plain.PixelWidth * 3 + 3) & ~3;
        const int Rows = 64;
        var buffer = new byte[stride * Rows];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < plain.PixelHeight; y += Rows)
        {
            int rows = Math.Min(Rows, plain.PixelHeight - y);
            plain.CopyPixels(new System.Windows.Int32Rect(0, y, plain.PixelWidth, rows), buffer, stride, 0);
            hash.AppendData(buffer, 0, stride * rows);
        }
        return $"{bitmap.PixelWidth}x{bitmap.PixelHeight}:{Convert.ToHexString(hash.GetHashAndReset())}";
    }

    private static BitmapSource Thumbnail(BitmapSource bitmap)
    {
        double scale = Math.Min(1, Math.Min((double)ThumbnailWidth / bitmap.PixelWidth, (double)ThumbnailHeight / bitmap.PixelHeight));
        var small = new CachedBitmap(new TransformedBitmap(bitmap, new ScaleTransform(scale, scale)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        small.Freeze();
        return small;
    }
}
