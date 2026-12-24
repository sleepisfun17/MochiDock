using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Controls;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Makes the Phone Drop page look like the dock: its theme's colors, its font and its mascot. Call on the UI thread.</summary>
internal static class PhoneDropLook
{
    private const int MascotPixels = 256;
    private static readonly (string Name, MascotMood Mood)[] Moods =
        [("idle", MascotMood.Idle), ("waiting", MascotMood.Waiting), ("happy", MascotMood.Happy), ("sleeping", MascotMood.Sleeping)];
    private static readonly (string Variable, string Brush)[] Colors =
    [
        ("ground", "IslandGroundBrush"), ("surface", "IslandSubCardBackgroundBrush"), ("border", "IslandSubCardBorderBrush"), ("ink", "IslandInkBrush"),
        ("muted", "IslandSecondaryInkBrush"), ("accent", "IslandAccentFillBrush"), ("on-accent", "IslandAccentButtonInkBrush"), ("chip", "IslandTabActiveBrush"),
        ("track", "IslandTrackBrush"), ("ok", "IslandPositiveBrush"), ("bad", "IslandNegativeBrush")
    ];

    public static PhoneDropAssets Create(string theme)
    {
        var css = new StringBuilder(":root{");
        foreach (var (variable, brush) in Colors)
            if (Application.Current.TryFindResource(brush) is SolidColorBrush { Color: var c }) css.Append($"--{variable}:#{c.R:x2}{c.G:x2}{c.B:x2};");
        css.Append("color-scheme:").Append(ThemePolicy.IsDark(theme) ? "dark" : "light").Append('}');

        var files = new Dictionary<string, PhoneDropAsset>
        {
            ["theme.css"] = new("text/css; charset=utf-8", Encoding.UTF8.GetBytes(css.ToString())),
            ["font-medium.ttf"] = Font("Medium"),
            ["font-bold.ttf"] = Font("Bold")
        };
        foreach (var (name, mood) in Moods) files[$"mascot-{name}.png"] = new("image/png", Draw(mood));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files.OrderBy(f => f.Key, StringComparer.Ordinal)) hash.AppendData(file.Value.Bytes);
        return new PhoneDropAssets(Convert.ToHexString(hash.GetHashAndReset(), 0, 6), files);
    }

    private static PhoneDropAsset Font(string weight)
    {
        using var stream = Application.GetResourceStream(new Uri($"/MochiDock;component/Assets/Fonts/Quicksand-{weight}.ttf", UriKind.Relative))!.Stream;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return new("font/ttf", memory.ToArray());
    }

    // The control as it is in the capsule (30 x 26), with room for ears, tail and hair, in the middle of a square.
    private static byte[] Draw(MascotMood mood)
    {
        const double side = 44;
        var mascot = new MascotControl { Width = 30, Height = 26, ShowCornerBadge = false, DisableSpin = true, IsHitTestVisible = false, Mood = mood, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        // The body clips its own shadow to a square, which shows on a light page at this size.
        if (mascot.FindName("BodyShadow") is System.Windows.Media.Effects.DropShadowEffect { IsFrozen: false } shadow) shadow.Opacity = 0;
        var frame = new System.Windows.Controls.Border { Width = side, Height = side, Child = mascot, Padding = new Thickness(0, 6, 0, 0) };
        frame.Measure(new Size(side, side));
        frame.Arrange(new Rect(0, 0, side, side));
        frame.UpdateLayout();
        double dpi = 96 * MascotPixels / side;
        var bitmap = new RenderTargetBitmap(MascotPixels, MascotPixels, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(frame);
        frame.Child = null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return memory.ToArray();
    }
}
