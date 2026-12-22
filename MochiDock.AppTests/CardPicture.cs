using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MochiDock.AppTests;

/// <summary>Lays a card out in a 14-pixel frame (the dock itself uses 64 of its height, so pass 36 less than the dock height), and saves a picture of it when MOCHIDOCK_CAPTURE names a folder.</summary>
internal static class CardPicture
{
    public static void Render(UserControl card, double height, string name)
    {
        // A card that was drawn before keeps its frame.
        var frame = card.Parent as Border ?? new Border { Child = card, Padding = new Thickness(14), Width = 620, Height = height };
        frame.SetResourceReference(Border.BackgroundProperty, "IslandGroundBrush");
        frame.Measure(new Size(620, height));
        frame.Arrange(new Rect(0, 0, 620, height));
        card.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        frame.UpdateLayout();
        Save(frame, 620, height, name);
    }

    /// <summary>Saves a picture of an element that is already laid out, when MOCHIDOCK_CAPTURE names a folder.</summary>
    public static void Save(FrameworkElement frame, double width, double height, string name)
    {
        if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap((int)(width * 1.5), (int)(height * 1.5), 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(frame);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }

    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var next in Descendants(child)) yield return next;
        }
    }
}
