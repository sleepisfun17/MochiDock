using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;
using MochiDock.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace MochiDock.Views;

/// <summary>
/// Covers one display with its own still picture and lets the user drag a box over it, or click one pixel of it for its color
/// (<see cref="ScreenAreaPicker"/>).
/// </summary>
public partial class ScreenAreaWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const uint SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }

    private readonly MonitorRect _bounds;
    private readonly BitmapSource _picture;
    private readonly bool _color;
    private Point? _start;

    public event Action<Int32Rect>? Chosen;
    public event Action? Stopped;

    public ScreenAreaWindow(MonitorRect bounds, BitmapSource picture, string theme, bool color = false)
    {
        _bounds = bounds;
        _picture = picture;
        _color = color;
        InitializeComponent();
        ThemeService.ApplyTheme(this, theme);
        Picture.Source = picture;
        if (color)
        {
            // Nothing is dimmed: the colors are what the user is looking at.
            Shade.Visibility = Visibility.Collapsed;
            HintText.Text = "Click a color to copy it. The arrow keys move by one pixel. Esc cancels.";
            Root.MouseLeave += (_, _) => Loupe.Visibility = Visibility.Collapsed;
        }
        else Root.SizeChanged += (_, _) => ShowBox(null);
    }

    public bool IsUnderPointer =>
        GetCursorPos(out var p) && p.X >= _bounds.Left && p.X < _bounds.Right && p.Y >= _bounds.Top && p.Y < _bounds.Bottom;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW));
        Cover();
    }

    // Moving to a display with another scale makes WPF resize the window, so the real size is set again.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Cover();
    }

    private void Cover() =>
        SetWindowPos(new WindowInteropHelper(this).Handle, HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Stopped?.Invoke();
        else if (!_color) return;
        else if (e.Key is Key.Enter or Key.Space) PickColor(Mouse.GetPosition(Root));
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            if (GetCursorPos(out var at)) SetCursorPos(at.X + (e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0), at.Y + (e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0));
        }
        else return;
        e.Handled = true;
    }

    private void Root_MouseRightButtonUp(object sender, MouseButtonEventArgs e) => Stopped?.Invoke();

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_color) return;   // taken when the button goes up, so the click does not reach what is behind
        Root.CaptureMouse();
        Begin(e.GetPosition(Root));
    }

    private void Root_MouseMove(object sender, MouseEventArgs e)
    {
        if (_color) ShowColor(e.GetPosition(Root));
        else if (_start != null) ShowBox(e.GetPosition(Root));
    }
    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_color) PickColor(e.GetPosition(Root));
        else Finish(e.GetPosition(Root));
    }
    private void Root_LostMouseCapture(object sender, MouseEventArgs e) { if (_color) return; _start = null; ShowBox(null); }

    private (int X, int Y)? PixelAt(Point point) =>
        ScreenColor.PixelAt(point.X, point.Y, Root.ActualWidth, Root.ActualHeight, _picture.PixelWidth, _picture.PixelHeight);

    internal void PickColor(Point point)
    {
        if (PixelAt(point) is var (x, y)) Chosen?.Invoke(new Int32Rect(x, y, 1, 1));
    }

    internal void ShowColor(Point point)
    {
        if (PixelAt(point) is not var (x, y)) { Loupe.Visibility = Visibility.Collapsed; return; }
        double width = _picture.PixelWidth, height = _picture.PixelHeight;
        const int around = ScreenColor.Across / 2;
        Magnified.Fill = new ImageBrush(_picture)
        {
            Stretch = Stretch.Fill,
            Viewbox = new Rect((x - around) / width, (y - around) / height, ScreenColor.Across / width, ScreenColor.Across / height)
        };
        var color = ScreenPicture.ColorAt(_picture, x, y);
        Swatch.Background = new SolidColorBrush(color);
        ColorText.Text = ScreenColor.Hex(color.R, color.G, color.B);
        Hint.Visibility = Visibility.Collapsed;   // read by then, and it may cover the color
        Loupe.Visibility = Visibility.Visible;
        Loupe.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        Loupe.Margin = new Thickness(ScreenColor.Beside(point.X, Loupe.DesiredSize.Width - Loupe.Margin.Left, Root.ActualWidth),
            ScreenColor.Beside(point.Y, Loupe.DesiredSize.Height - Loupe.Margin.Top, Root.ActualHeight), 0, 0);
    }

    internal void Begin(Point point)
    {
        _start = point;
        Hint.Visibility = Visibility.Collapsed;   // it may cover the text
        ShowBox(point);
    }

    internal void Finish(Point point)
    {
        if (_start is not { } start) return;
        _start = null;
        Root.ReleaseMouseCapture();
        if (ScreenSelection.ToPixels(start.X, start.Y, point.X, point.Y, Root.ActualWidth, Root.ActualHeight, _picture.PixelWidth, _picture.PixelHeight) is var (x, y, width, height))
            Chosen?.Invoke(new Int32Rect(x, y, width, height));
        else ShowBox(null);   // a click: the user can try again
    }

    internal void ShowBox(Point? end)
    {
        var all = new Rect(0, 0, Root.ActualWidth, Root.ActualHeight);
        var box = _start is { } start && end is { } to ? Rect.Intersect(new Rect(start, to), all) : Rect.Empty;
        var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
        shade.Children.Add(new RectangleGeometry(all));
        if (!box.IsEmpty) shade.Children.Add(new RectangleGeometry(box));
        Shade.Data = shade;
        Box.Visibility = box.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (box.IsEmpty) return;
        Box.Margin = new Thickness(box.X, box.Y, 0, 0);
        Box.Width = box.Width;
        Box.Height = box.Height;
    }
}
