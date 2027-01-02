using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>
/// The volume slider that shows above the Control Center tray icon while the wheel or the middle button is used on it.
/// It works like the one in Control Center (drag, wheel, mute) and stays while the pointer is on it, but never takes the focus.
/// </summary>
public partial class TrayVolumeWindow : Window
{
    /// <summary>How long it stays after the last change.</summary>
    internal static readonly TimeSpan StaysFor = TimeSpan.FromMilliseconds(1500);
    private const double SlideFrom = 8, ShadowLeft = 14, ShadowTop = 10, ShadowRight = 14, ShadowBottom = 10, GapAboveTaskbar = 10;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;
    private const uint WDA_NONE = 0x0, WDA_EXCLUDEFROMCAPTURE = 0x11;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    private readonly DispatcherTimer _hideTimer;
    private bool? _muted;
    private int _run;   // a fade-out that was replaced by a new change must not hide the window
    private bool _leaving;
    private bool _pressed;   // the level also changes while it glides to a new one, which is not the user's doing

    /// <summary>Raised when it is gone.</summary>
    public event Action? Dismissed;
    /// <summary>Raised with the percentage the slider was moved to.</summary>
    public event Action<int>? LevelChosen;
    public event Action? MuteClicked;
    public event Action<int>? WheelScrolled;

    public TrayVolumeWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = StaysFor };
        _hideTimer.Tick += (_, _) => { if (!_pressed && !Bubble.IsMouseOver) Dismiss(); };   // in use: look again later
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(style));
    }

    /// <summary>Shows the level above the tray icon, whose rectangle is in physical pixels.</summary>
    public void ShowAbove(int iconLeft, int iconTop, int iconRight, int iconBottom, float level, bool muted, double interfaceScale, bool hideFromCapture)
    {
        int centerX = (iconLeft + iconRight) / 2;
        var screen = MultiMonitorHelper.FromPoint(centerX, (iconTop + iconBottom) / 2) ?? MultiMonitorHelper.GetTargetScreen();
        if (screen == null) return;

        bool entering = !IsVisible || _leaving;
        ShowLevel(level, muted, animate: !entering);
        double zoom = Math.Clamp(interfaceScale, 0.8, 2.0);
        RootGrid.LayoutTransform = zoom == 1 ? Transform.Identity : new ScaleTransform(zoom, zoom);

        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        SetWindowDisplayAffinity(hwnd, hideFromCapture ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
        if (!IsVisible)
        {
            Bubble.BeginAnimation(OpacityProperty, null);
            Bubble.Opacity = 0;
            Slide.Y = SlideFrom;
            Show();
        }
        UpdateLayout();

        // The taskbar's edge, or the icon's own one: an automatically hidden taskbar takes no space, and the icon can be in the overflow popup.
        int barTop = Math.Min(iconTop, screen.WorkingArea.Bottom), barBottom = Math.Max(iconBottom, screen.WorkingArea.Top);
        double scale = MultiMonitorHelper.GetDpiScale(screen, this).DpiX;
        for (int pass = 0; pass < 2; pass++)   // moving to a monitor with another scale changes the size, so it is placed once more
        {
            if (!GetWindowRect(hwnd, out var size)) break;
            int padLeft = (int)Math.Round(ShadowLeft * zoom * scale), padTop = (int)Math.Round(ShadowTop * zoom * scale);
            int width = size.Right - size.Left - padLeft - (int)Math.Round(ShadowRight * zoom * scale);
            int height = size.Bottom - size.Top - padTop - (int)Math.Round(ShadowBottom * zoom * scale);
            var b = screen.Bounds;
            var (x, y) = TaskbarLayout.ComputeTooltipPosition(centerX, Math.Max(1, width), Math.Max(1, height), barTop, barBottom,
                b.Left, b.Top, b.Right, b.Bottom, (int)Math.Round(GapAboveTaskbar * scale));
            SetWindowPos(hwnd, HWND_TOPMOST, x - padLeft, y - padTop, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }

        if (entering)
        {
            _leaving = false;
            _run++;
            Fade(1, 0, MotionTokens.PopoverInDuration, MotionTokens.EaseOut, null);
        }
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Follows a change made elsewhere while it shows; it does not show for one.</summary>
    public void Follow(float level, bool muted)
    {
        if (IsVisible && !_leaving) ShowLevel(level, muted, animate: true);
    }

    internal void ShowLevel(float level, bool muted, bool animate)
    {
        if (_muted != muted)
        {
            _muted = muted;
            SpeakerMuteButton.Show(MuteButton, muted);
            LevelSlider.Opacity = muted ? 0.45 : 1.0;
        }
        if (_pressed) return;   // the hand on the slider decides
        LevelText.Text = Describe((int)Math.Round(level));
        double from = LevelSlider.Value;
        LevelSlider.BeginAnimation(RangeBase.ValueProperty, null);
        LevelSlider.Value = level;
        if (animate && MotionTokens.AnimationsEnabled)
            LevelSlider.BeginAnimation(RangeBase.ValueProperty,
                new DoubleAnimation(from, level, MotionTokens.NudgeDuration) { EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop });
    }

    private string Describe(int level) => _muted == true ? "Muted" : QuickControlsPolicy.BrightnessText(level);

    private void Bubble_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!LevelSlider.IsMouseOver) return;
        double shown = LevelSlider.Value;
        LevelSlider.BeginAnimation(RangeBase.ValueProperty, null);   // a running glide would win over the drag
        LevelSlider.Value = shown;
        _pressed = true;
    }

    private void Bubble_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndPress();
    private void Level_DragCompleted(object sender, DragCompletedEventArgs e) => EndPress();

    private void EndPress()
    {
        _pressed = false;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void Level_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_pressed) return;
        int level = QuickControlsPolicy.ClampBrightness(e.NewValue);
        LevelText.Text = Describe(level);
        LevelChosen?.Invoke(level);
    }

    private void Bubble_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (!_pressed) WheelScrolled?.Invoke(e.Delta);
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => MuteClicked?.Invoke();

    public void Dismiss()
    {
        _hideTimer.Stop();
        _pressed = false;
        if (!IsVisible || _leaving) return;
        _leaving = true;
        int run = ++_run;
        Fade(0, SlideFrom, MotionTokens.PopoverOutDuration, MotionTokens.EaseExit, () =>
        {
            if (run != _run) return;
            _leaving = false;
            Hide();
            Dismissed?.Invoke();
        });
    }

    private void Fade(double opacity, double slide, TimeSpan duration, IEasingFunction ease, Action? done)
    {
        if (!MotionTokens.AnimationsEnabled)
        {
            Bubble.BeginAnimation(OpacityProperty, null);
            Slide.BeginAnimation(TranslateTransform.YProperty, null);
            Bubble.Opacity = opacity;
            Slide.Y = 0;
            done?.Invoke();
            return;
        }
        var fade = new DoubleAnimation(opacity, duration) { EasingFunction = ease };
        if (done != null) fade.Completed += (_, _) => done();
        Bubble.BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slide, duration) { EasingFunction = ease });
    }

    public void CloseForExit()
    {
        _hideTimer.Stop();
        _run++;
        Close();
    }
}
