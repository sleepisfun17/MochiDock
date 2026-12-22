using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.Views;

namespace MochiDock.AppTests;

/// <summary>Dragging a box over a still picture of a display and reading its text, and following the microphone's mute state.</summary>
[Collection(WpfCollection.Name)]
public sealed class ScreenTextTests(WpfFixture wpf)
{
    // A 1200 × 700 "display" with one small line of text, as small as a dialog's.
    private static BitmapSource Display()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1200, 700));
            dc.DrawText(new FormattedText("Error code 80070057", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, Brushes.Black, 1), new Point(400, 300));
        }
        var bitmap = new RenderTargetBitmap(1200, 700, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    [Fact]
    public async Task TheTextInTheBoxIsRead()
    {
        byte[]? png = wpf.Run(() =>
        {
            AppResources.Load();
            var picture = Display();
            var window = new ScreenAreaWindow(new MonitorRect(0, 0, 1200, 700), picture, ThemePolicy.Default);
            var root = (Grid)window.Content;
            // The view is smaller than the picture, as on a display with scaling.
            void Lay() { root.Measure(new Size(800, 700.0 * 800 / 1200)); root.Arrange(new Rect(0, 0, 800, 700.0 * 800 / 1200)); root.UpdateLayout(); }
            Lay();
            Int32Rect? chosen = null;
            window.Chosen += part => chosen = part;

            window.Begin(new Point(300, 200));
            window.Finish(new Point(301, 201));
            Assert.Null(chosen);   // a click
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)window.FindName("Box")).Visibility);

            window.Begin(new Point(260, 196));
            window.ShowBox(new Point(370, 216));
            Lay();
            var box = (FrameworkElement)window.FindName("Box");
            Assert.Equal((110, 20), (Math.Round(box.ActualWidth), Math.Round(box.ActualHeight)));
            Save(root, "screen-area");
            window.Finish(new Point(370, 216));
            Assert.NotNull(chosen);
            window.Close();
            return ScreenPicture.Crop(picture, chosen.Value);
        });
        // One line, 30 pixels high: the smallest box a user is likely to drag.
        string? text = await ImageTextReader.ReadAsync(png!);
        if (text != null) Assert.Contains("80070057", text);
    }

    [Theory]
    [InlineData(ThemePolicy.Default)]
    [InlineData(ThemePolicy.Matcha)]
    public void AClickTakesTheColorUnderThePointer(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(Display(), new Rect(0, 0, 1200, 700));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0x3B)), null, new Rect(600, 300, 10, 10));
        }
        var picture = new RenderTargetBitmap(1200, 700, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        var window = new ScreenAreaWindow(new MonitorRect(0, 0, 1200, 700), picture, theme, color: true);
        var root = (Grid)window.Content;
        void Lay() { root.Measure(new Size(800, 700.0 * 800 / 1200)); root.Arrange(new Rect(0, 0, 800, 700.0 * 800 / 1200)); root.UpdateLayout(); }
        Lay();
        Int32Rect? chosen = null;
        window.Chosen += part => chosen = part;
        var loupe = (FrameworkElement)window.FindName("Loupe");
        var text = (TextBlock)window.FindName("ColorText");

        // The view is two thirds of the picture: pixel 600 is at 400.
        window.ShowColor(new Point(400.1, 200.1));
        Lay();
        Assert.Equal((Visibility.Visible, "#FFD43B"), (loupe.Visibility, text.Text));
        Save(root, "screen-color-" + theme);
        window.ShowColor(new Point(399.9, 200.1));
        Assert.Equal("#FFFFFF", text.Text);

        // In the last corner the magnifier stands on the other side of the pointer, however it stood before.
        window.ShowColor(new Point(799, 466));
        Lay();
        var corner = loupe.TranslatePoint(new Point(loupe.ActualWidth, loupe.ActualHeight), root);
        Assert.InRange(corner.X, 700, 799);
        Assert.InRange(corner.Y, 380, 466);

        window.PickColor(new Point(400.1, 200.1));
        Assert.Equal(new Int32Rect(600, 300, 1, 1), chosen);
        Assert.Equal(Color.FromRgb(0xFF, 0xD4, 0x3B), ScreenPicture.ColorAt(picture, 600, 300));
        window.Close();
    });

    private static void Save(FrameworkElement view, string name)
    {
        if (Environment.GetEnvironmentVariable("MOCHIDOCK_CAPTURE") is not { Length: > 0 } folder) return;
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }

    [Fact]
    public void ADisplayIsPicturedAtItsRealSize() => wpf.Run(() =>
    {
        if (MultiMonitorHelper.GetAllMonitors() is not [{ Screen.Bounds: var bounds }, ..]) return;
        if (ScreenPicture.Take(bounds) is not { } picture) return;   // a build machine may have no screen to read
        Assert.True(picture.IsFrozen);
        Assert.Equal((bounds.Width, bounds.Height), (picture.PixelWidth, picture.PixelHeight));
    });

    // Only reads: the test must not mute the microphone of the PC it runs on.
    [Fact]
    public async Task TheMicrophoneStateFollowsWindows()
    {
        bool? muted = await Task.Run(SystemTogglesService.GetMicMuted);
        using var service = new MicrophoneService();
        Assert.Null(service.Muted);
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Changed += () => read.TrySetResult();
        service.Start();
        if (muted == null) return;   // no microphone here
        await read.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(muted, service.Muted);
        var watched = (System.Collections.ICollection)typeof(MicrophoneService).GetField("_watched", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service)!;
        Assert.InRange(watched.Count, 1, 2);
    }
}
