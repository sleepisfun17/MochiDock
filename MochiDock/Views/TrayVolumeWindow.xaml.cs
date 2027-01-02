using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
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
/// It only shows the level: clicks pass through it and it never takes the focus.
/// </summary>
public partial class TrayVolumeWindow : Window
{
    /// <summary>How long it stays after the last change.</summary>
    internal static readonly TimeSpan StaysFor = TimeSpan.FromMilliseconds(1500);
    private const double SlideFrom = 8, ShadowLeft = 14, ShadowTop = 10, ShadowRight = 14, ShadowBottom = 16, GapAboveTaskbar = 10;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x00000020;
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

    /// <summary>Raised when it is gone.</summary>
    public event Action? Dismissed;

    public TrayVolumeWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = StaysFor };
        _hideTimer.Tick += (_, _) => Dismiss();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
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
            SpeakerIcon.Content = FindResource(muted ? "NavSpeakerMuted" : "NavSpeaker");
            LevelSlider.Opacity = muted ? 0.45 : 1.0;
        }
        LevelText.Text = muted ? "Muted" : QuickControlsPolicy.BrightnessText((int)Math.Round(level));
        double from = LevelSlider.Value;
        LevelSlider.BeginAnimation(RangeBase.ValueProperty, null);
        LevelSlider.Value = level;
        if (animate && MotionTokens.AnimationsEnabled)
            LevelSlider.BeginAnimation(RangeBase.ValueProperty,
                new DoubleAnimation(from, level, MotionTokens.NudgeDuration) { EasingFunction = MotionTokens.EaseOut, FillBehavior = FillBehavior.Stop });
    }

    public void Dismiss()
    {
        _hideTimer.Stop();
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
