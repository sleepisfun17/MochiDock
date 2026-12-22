using System.IO;
using MochiDock.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace MochiDock.Services;

/// <summary>Reads text in an image with the reader built into Windows, on this PC. It knows only the languages installed in Windows.</summary>
public static class ImageTextReader
{
    /// <summary>The text found ("" when there is none), or null when Windows has no language it can read.</summary>
    public static async Task<string?> ReadAsync(byte[] png, CancellationToken cancellationToken = default)
    {
        var own = OcrEngine.TryCreateFromUserProfileLanguages();
        var engines = new List<OcrEngine>();
        if (own != null) engines.Add(own);
        foreach (var language in OcrEngine.AvailableRecognizerLanguages)
        {
            // Another East Asian language may be needed even when the user's first language is not one.
            string tag = language.LanguageTag;
            bool eastAsian = tag.StartsWith("ja", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
            if (own != null && (!eastAsian || own.RecognizerLanguage.LanguageTag == tag)) continue;
            if (OcrEngine.TryCreateFromLanguage(language) is { } engine) engines.Add(engine);
        }
        if (engines.Count == 0) return null;

        using var stream = new MemoryStream(png, writable: false);
        var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream()).AsTask(cancellationToken).ConfigureAwait(false);
        double longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        // Small text reads better enlarged; more than the reader takes has to be made smaller.
        double scale = Math.Min(longest < 1600 ? 2 : 1, OcrEngine.MaxImageDimension / longest);
        var transform = new BitmapTransform
        {
            ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)),
            ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken).ConfigureAwait(false);

        var texts = new List<string>();
        foreach (var engine in engines)
        {
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
            texts.Add(OcrText.Join(result.Lines.Select(line => (IReadOnlyList<string>)line.Words.Select(w => w.Text).ToList())));
        }
        return OcrText.Choose(texts[0], texts.Skip(1));
    }
}
