using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using MochiDock.Services;
using MochiDock.Views;
using Xunit;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class TrayVolumeWindowTests(WpfFixture wpf)
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);

    [Theory]
    [InlineData("Default")]
    [InlineData("Matcha")]
    public void ItShowsTheLevelOrThatTheSpeakersAreMuted(string theme) => wpf.Run(() =>
    {
        AppResources.Load();
        ThemeService.ApplyTheme(new Window(), theme);
        var window = new TrayVolumeWindow();
        var root = (FrameworkElement)window.FindName("RootGrid");
        void Draw(string name)
        {
            root.Measure(new Size(240, 62));
            root.Arrange(new Rect(0, 0, 240, 62));
            root.UpdateLayout();
            CardPicture.Save(root, 240, 62, name);
        }
        Brush Speaker() => CardPicture.Descendants((DependencyObject)window.FindName("MuteButton")).OfType<System.Windows.Shapes.Path>().Single().Stroke;

        window.ShowLevel(35, muted: false, animate: false);
        Draw($"tray-volume-{theme}");
        Assert.Equal("35%", ((TextBlock)window.FindName("LevelText")).Text);
        Assert.Equal(35, ((Slider)window.FindName("LevelSlider")).Value);
        Assert.Same(window.FindResource("IslandInkBrush"), Speaker());

        window.ShowLevel(100, muted: true, animate: false);
        Draw($"tray-volume-muted-{theme}");
        Assert.Equal("Muted", ((TextBlock)window.FindName("LevelText")).Text);
        Assert.Same(window.FindResource("IslandRedBrush"), Speaker());
        window.Close();
    });

    [Fact]
    public void ItSitsAboveTheIconInsideTheScreenAndTakesTheMouseButNotTheFocus() => wpf.Run(() =>
    {
        AppResources.Load();
        var screen = MultiMonitorHelper.GetTargetScreen()!;
        var b = screen.Bounds;
        int top = screen.WorkingArea.Bottom - 30;   // an icon at the right edge of the screen
        var window = new TrayVolumeWindow();
        try
        {
            window.ShowAbove(b.Right - 30, top, b.Right - 6, top + 24, 40, false, 1.0, hideFromCapture: false);
            var hwnd = new WindowInteropHelper(window).Handle;
            Assert.True(GetWindowRect(hwnd, out var r));
            double scale = MultiMonitorHelper.GetDpiScale(screen, window).DpiX;
            Assert.True(r.Bottom - 10 * scale <= top, $"bottom {r.Bottom}, icon {top}");
            Assert.True(r.Right - 14 * scale <= b.Right + 1, $"right {r.Right}, screen {b.Right}");
            long style = GetWindowLongPtrW(hwnd, -20).ToInt64();
            Assert.Equal(0x08000000, style & 0x08000020);   // no activation, and not click-through
            Assert.False(window.IsActive);
        }
        finally { window.CloseForExit(); }
    });
}
