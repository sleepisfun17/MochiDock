using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;
using MochiDock.Views.Cards;

namespace MochiDock.AppTests;

/// <summary>Copied images: reading them from clipboard data, the history's rules, the row in the card, and reading their text.</summary>
[Collection(WpfCollection.Name)]
public sealed class ClipboardImageTests(WpfFixture wpf)
{
    private static BitmapSource Picture(int width, int height, string text)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 40, Brushes.Black, 1), new Point(20, 20));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte[] Png(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static ClipboardHistoryItem Item(BitmapSource bitmap)
    {
        var data = new DataObject();
        data.SetImage(bitmap);
        return ClipboardImages.ToItem(ClipboardImages.Read(data)!)!;
    }

    [Fact]
    public void ThePngAndTheBitmapOfOnePictureAreTheSameItem() => wpf.Run(() =>
    {
        var picture = Picture(900, 500, "Hello");
        var fromBitmap = Item(picture);
        var data = new DataObject();
        data.SetData("PNG", new MemoryStream(Png(picture)), false);
        var fromPng = ClipboardImages.ToItem(ClipboardImages.Read(data)!)!;
        Assert.Equal(fromBitmap.ImageKey, fromPng.ImageKey);
        Assert.NotEqual(fromBitmap.ImageKey, Item(Picture(900, 500, "Other")).ImageKey);
        Assert.Equal((900, 500), (fromPng.ImageWidth, fromPng.ImageHeight));
        var thumbnail = Assert.IsAssignableFrom<BitmapSource>(fromPng.Thumbnail);
        Assert.True(thumbnail.IsFrozen && thumbnail.PixelWidth <= 480 && thumbnail.PixelHeight <= 300);
        Assert.Null(ClipboardImages.Read(new DataObject("just text")));
    });

    [Fact]
    public void ImagesAreListedOnlyWhenKeptAndAreNeverSaved() => wpf.Run(() =>
    {
        string file = Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "pinned.dat");
        var service = new ClipboardService(new PinnedClipboardStore(file));
        service.SetEnabled(true);
        service.SetPersistPinned(true);
        var image = Item(Picture(300, 200, "A"));
        service.AddCapturedImage(image);
        Assert.Empty(service.History);

        service.SetKeepImages(true);
        service.AddCapturedImage(image);
        service.AddCapturedImage(Item(Picture(300, 200, "A")));   // the same picture again
        Assert.Single(service.History);
        for (int i = 0; i < ClipboardPolicy.MaxImages; i++) service.AddCapturedImage(Item(Picture(300, 200, "n" + i)));
        Assert.Equal(ClipboardPolicy.MaxImages, service.History.Count);
        Assert.DoesNotContain(image, service.History);

        service.TogglePin(service.History[0]);
        Assert.False(File.Exists(file));
        service.SetKeepImages(false);
        Assert.Empty(service.History);
    });

    [Fact]
    public void TheRowShowsThePictureAndItsActions() => wpf.Run(() =>
    {
        AppResources.Load();
        var service = new ClipboardService(new PinnedClipboardStore(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"), "pinned.dat")));
        service.SetEnabled(true);
        service.SetKeepImages(true);
        service.History.Add(new ClipboardHistoryItem { Text = "A copied line of text" });
        service.AddCapturedImage(Item(Picture(900, 500, "Invoice")));
        service.AddCapturedImage(Item(Picture(120, 700, "Tall")));
        var model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel).GetField("_clipboardService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, service);
        typeof(MainViewModel).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, new AppSettings { ShowFileShelfTab = true });
        foreach (string theme in new[] { ThemePolicy.Default, ThemePolicy.Matcha })
        {
            ThemeService.ApplyTheme(new Window(), theme);
            var card = new ClipboardCardView { DataContext = model };
            typeof(ClipboardCardView).GetMethod("AttachHistory", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(card, null);
            CardPicture.Render(card, 360 - 36, "clipboard-images-" + theme);
            var pictures = CardPicture.Descendants(card).OfType<Image>().Where(i => i.Source is BitmapSource { PixelHeight: > 200 } && i.ActualWidth > 0).ToList();
            Assert.Equal(2, pictures.Count);
            var labels = CardPicture.Descendants(card).OfType<TextBlock>().Where(t => t.Text is "Copy text" or "Save as…").ToList();
            Assert.Equal(4, labels.Count);   // two images; the text row has none
            Assert.Single(CardPicture.Descendants(card).OfType<TextBlock>(), t => t.Text == "Send to phone");   // only text
        }
    });

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void APinnedItemIsTintedAndKeepsTheQuietBorder(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var card = new ClipboardCardView();
        ((ItemsControl)card.FindName("ItemsList")).ItemsSource = new[] { new ClipboardHistoryItem { Text = "Pinned text", IsPinned = true }, new ClipboardHistoryItem { Text = "Other text" } };
        CardPicture.Render(card, 360 - 36, "clipboard-pinned-" + theme);
        var rows = CardPicture.Descendants(card).OfType<Border>().Where(b => b.Name == "ItemBorder").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(rows[1].BorderBrush.ToString(), rows[0].BorderBrush.ToString());
        Assert.NotEqual(rows[1].Background.ToString(), rows[0].Background.ToString());
    });

    [Fact]
    public async Task WindowsReadsTheTextInAPicture()
    {
        byte[] png = wpf.Run(() => Png(Picture(900, 200, "Total amount 4250")));
        string? text = await ImageTextReader.ReadAsync(png);
        if (text != null) Assert.Contains("4250", text);   // null: this PC has no language with text recognition

        if (!Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Any(l => l.LanguageTag.StartsWith("ja", StringComparison.Ordinal))) return;
        byte[] japanese = wpf.Run(() => Png(Picture(900, 200, "今日は天気がいいです")));
        Assert.Contains("天気", await ImageTextReader.ReadAsync(japanese));
    }
}
