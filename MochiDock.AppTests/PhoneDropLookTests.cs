using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.AppTests;

/// <summary>The Phone Drop page follows the dock's theme and mascot.</summary>
[Collection(WpfCollection.Name)]
public sealed partial class PhoneDropLookTests(WpfFixture wpf)
{
    [Fact]
    public void EveryThemeHasReadableColorsAndItsOwnMascot() => wpf.Run(() =>
    {
        var versions = new HashSet<string>();
        foreach (string theme in new[] { ThemePolicy.Default, "Matcha", "Hojicha", "KuroNight", "Penguin" })
        {
            AppResources.Load();
            ThemeService.ApplyTheme(new Window(), theme);
            var look = PhoneDropLook.Create(theme);
            Assert.True(versions.Add(look.Version), theme);
            Assert.Equal(look.Version, PhoneDropLook.Create(theme).Version);   // the same look is not loaded again

            string css = Encoding.UTF8.GetString(look.Files["theme.css"].Bytes);
            var colors = Color().Matches(css).ToDictionary(m => m.Groups[1].Value, m => Convert.ToInt32(m.Groups[2].Value, 16));
            Assert.Equal(11, colors.Count);
            Assert.Contains(theme == "Matcha" ? "color-scheme:light" : "color-scheme:dark", css);
            foreach (var (ink, back) in new[] { ("ink", "ground"), ("ink", "surface"), ("ink", "chip"), ("muted", "ground"), ("muted", "surface"), ("on-accent", "accent"), ("ok", "surface"), ("bad", "surface") })
                Assert.True(Contrast(colors[ink], colors[back]) >= 4.5, $"{theme}: {ink} on {back} is {Contrast(colors[ink], colors[back]):F2}");

            foreach (string mood in new[] { "idle", "waiting", "happy", "sleeping" })
            {
                var asset = look.Files[$"mascot-{mood}.png"];
                var image = BitmapFrame.Create(new MemoryStream(asset.Bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
                image.CopyPixels(pixels, image.PixelWidth * 4, 0);
                int drawn = Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[i * 4 + 3] > 200);
                Assert.InRange(drawn, pixels.Length / 4 / 6, pixels.Length / 4 * 3 / 4);
                // Nothing is cut off at the edges.
                for (int i = 0; i < image.PixelWidth; i++)
                    foreach (int at in new[] { i, (image.PixelHeight - 1) * image.PixelWidth + i, i * image.PixelWidth, i * image.PixelWidth + image.PixelWidth - 1 })
                        Assert.True(pixels[at * 4 + 3] < 60, $"{theme} {mood} touches the edge");
                if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"phone-{theme}-{mood}.png"), asset.Bytes);
            }
            Assert.Equal(new byte[] { 0, 1, 0, 0 }, look.Files["font-bold.ttf"].Bytes[..4]);
        }
    });

    [GeneratedRegex("--([a-z-]+):#([0-9a-f]{6})")] private static partial Regex Color();

    private static double Contrast(int a, int b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
    private static double Luminance(int rgb)
    {
        double Part(int shift) { double v = ((rgb >> shift) & 255) / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        return 0.2126 * Part(16) + 0.7152 * Part(8) + 0.0722 * Part(0);
    }
}
