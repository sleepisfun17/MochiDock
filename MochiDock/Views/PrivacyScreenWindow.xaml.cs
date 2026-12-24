using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Views;

/// <summary>
/// Full-screen black privacy overlay for a single monitor. Covers the screen without triggering
/// Windows <c>Win+L</c> session lock so multi-monitor layouts and window sizes never reset.
/// </summary>
public partial class PrivacyScreenWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPos { public IntPtr Hwnd, After; public int X, Y, Width, Height; public uint Flags; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
    private const int WM_GETMINMAXINFO = 0x0024, MaxTrackSizeOffset = 32;   // MINMAXINFO: ptMaxTrackSize comes after four POINTs
    private const int WM_WINDOWPOSCHANGING = 0x0046, SW_SHOWNOACTIVATE = 4;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002;

    private MonitorRect _bounds;
    private readonly bool _hasPin;
    private readonly Action _onWakeRequested;
    private readonly Func<string, bool> _verifyPin;
    private readonly Action _onUnlocked;
    private readonly PinAttempts _pinAttempts;
    private readonly DispatcherTimer _pinTimer;
    private DateTimeOffset _lastPinActivityUtc;
    private int _pinTickCount;
    private int _pinDriftStep;

    public PrivacyScreenWindow(
        MonitorRect bounds,
        bool isPrimary,
        bool pureBlack,
        bool hasPin,
        string theme,
        string mascotChoice,
        Action onWakeRequested,
        Func<string, bool> verifyPin,
        Action onUnlocked,
        PrivacyScreenSize size = PrivacyScreenSize.Medium,
        Func<PrivacyScreenSnapshot>? snapshotProvider = null,
        PinAttempts? pinAttempts = null)
    {
        _bounds = bounds;
        _hasPin = hasPin;
        _onWakeRequested = onWakeRequested;
        _verifyPin = verifyPin;
        _onUnlocked = onUnlocked;
        _pinAttempts = pinAttempts ?? new PinAttempts();

        InitializeComponent();

        _pinTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pinTimer.Tick += (_, _) =>
        {
            if (PinPanel.Visibility != Visibility.Visible)
            {
                _pinTimer.Stop();
                return;
            }
            if (PrivacyScreenPolicy.ShouldAutoHidePinPrompt(DateTimeOffset.UtcNow - _lastPinActivityUtc))
            {
                HidePinPrompt();
                return;
            }
            ShowPinWait();
            if (++_pinTickCount % 45 == 0)
            {
                ApplyPinDrift();
            }
        };

        if (isPrimary && !pureBlack)
        {
            Overlay.Visibility = Visibility.Visible;
            Overlay.Start(theme, mascotChoice, size,
                hasPin ? "Click or press any key to enter PIN" : "Click or press Esc to wake", snapshotProvider);
        }

        Closed += (_, _) =>
        {
            Overlay.Stop();
            _pinTimer.Stop();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        HwndSource.FromHwnd(hwnd)?.AddHook(KeepPlace);
        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle | WS_EX_TOOLWINDOW));
        SetWindowPos(hwnd, HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, SWP_SHOWWINDOW);
    }

    /// <summary>Nothing but <see cref="Cover"/> moves or resizes this window: Windows shrinks windows to fit a small stand-in display while monitors sleep.</summary>
    private IntPtr KeepPlace(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_GETMINMAXINFO)
        {
            // Windows would keep it no larger than the desktop, which is small for a moment while monitors sleep or come back.
            Marshal.WriteInt32(lParam, MaxTrackSizeOffset, Math.Max(_bounds.Width, Marshal.ReadInt32(lParam, MaxTrackSizeOffset)));
            Marshal.WriteInt32(lParam, MaxTrackSizeOffset + 4, Math.Max(_bounds.Height, Marshal.ReadInt32(lParam, MaxTrackSizeOffset + 4)));
            return IntPtr.Zero;
        }
        if (message != WM_WINDOWPOSCHANGING) return IntPtr.Zero;
        var pos = Marshal.PtrToStructure<WindowPos>(lParam);
        if ((pos.Flags & (SWP_NOMOVE | SWP_NOSIZE)) == (SWP_NOMOVE | SWP_NOSIZE)) return IntPtr.Zero;
        (pos.X, pos.Y, pos.Width, pos.Height) = (_bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height);
        pos.Flags &= ~(SWP_NOMOVE | SWP_NOSIZE);
        Marshal.StructureToPtr(pos, lParam, false);
        return IntPtr.Zero;
    }

    public MonitorRect Bounds => _bounds;

    /// <summary>Whether the window is really on all of its display, as Windows sees it.</summary>
    public bool IsCovering
    {
        get
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            return hwnd != IntPtr.Zero && IsWindowVisible(hwnd) && !IsIconic(hwnd) && GetWindowRect(hwnd, out var r) &&
                   new MonitorRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) == _bounds;
        }
    }

    /// <summary>Covers <paramref name="bounds"/>, also when Windows has moved the window because a display went away or came back.</summary>
    public void Cover(MonitorRect bounds)
    {
        _bounds = bounds;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(hwnd, HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Cover(_bounds);
    }

    private void ApplyPinDrift()
    {
        var (dx, dy) = PrivacyScreenPolicy.NextDriftOffset(
            ++_pinDriftStep,
            PrivacyScreenPolicy.PinPromptDriftMaxX,
            PrivacyScreenPolicy.PinPromptDriftMaxY);
        PinDriftTransform.X = dx;
        PinDriftTransform.Y = dy;
    }

    private void TouchPinActivity()
    {
        _lastPinActivityUtc = DateTimeOffset.UtcNow;
    }

    public void ShowPinPrompt()
    {
        if (!_hasPin) return;
        Cursor = System.Windows.Input.Cursors.Arrow;
        ApplyPinDrift();
        _pinTickCount = 0;
        TouchPinActivity();
        PinPanel.Visibility = Visibility.Visible;
        PinErrorText.Visibility = Visibility.Collapsed;
        PinBox.Clear();
        ShowPinWait();
        _pinTimer.Start();

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        Activate();
        PinBox.Focus();
    }

    public void HidePinPrompt()
    {
        _pinTimer.Stop();
        PinPanel.Visibility = Visibility.Collapsed;
        PinErrorText.Visibility = Visibility.Collapsed;
        PinBox.Clear();
        Cursor = System.Windows.Input.Cursors.None;
    }

    private void PinPanel_Interact(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (PinPanel.Visibility == Visibility.Visible)
            TouchPinActivity();
    }

    private void Root_Interact(object sender, MouseButtonEventArgs e)
    {
        if (PinPanel.Visibility == Visibility.Visible) return;
        e.Handled = true;
        _onWakeRequested();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (PinPanel.Visibility == Visibility.Visible)
        {
            TouchPinActivity();
            if (e.Key == Key.Escape)
            {
                HidePinPrompt();
                e.Handled = true;
            }
            return;
        }

        if (!_hasPin)
        {
            if (e.Key is Key.Escape or Key.Space or Key.Enter)
            {
                e.Handled = true;
                _onWakeRequested();
            }
            return;
        }

        e.Handled = true;
        _onWakeRequested();
    }

    private void PinBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        TouchPinActivity();
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryUnlock();
        }
    }

    private void PinBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        TouchPinActivity();
        if (PinErrorText.Visibility == Visibility.Visible && PinBox.Password.Length > 0)
            PinErrorText.Visibility = Visibility.Collapsed;
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void CancelPin_Click(object sender, RoutedEventArgs e) => HidePinPrompt();

    private void TryUnlock()
    {
        if (_pinAttempts.Wait(SinceStart) > TimeSpan.Zero) return;
        if (_verifyPin(PinBox.Password))
        {
            _onUnlocked();
            return;
        }

        _pinAttempts.Wrong(SinceStart);
        PinErrorText.Text = "Incorrect PIN";
        PinErrorText.Visibility = Visibility.Visible;
        PinBox.Clear();
        ShowPinWait();
        if (PinBox.IsEnabled) PinBox.Focus();
    }

    /// <summary>Only runs forward, so a changed date does not end a wait.</summary>
    private static TimeSpan SinceStart => TimeSpan.FromMilliseconds(Environment.TickCount64);

    /// <summary>After too many wrong PINs the box is off and a line counts down until the next try.</summary>
    private void ShowPinWait()
    {
        string wait = _pinAttempts.WaitText(SinceStart);
        bool waited = !PinBox.IsEnabled;
        PinBox.IsEnabled = UnlockButton.IsEnabled = wait.Length == 0;
        if (wait.Length > 0)
        {
            PinErrorText.Text = wait;
            PinErrorText.Visibility = Visibility.Visible;
            if (!waited) Focus();
        }
        else if (waited)
        {
            PinErrorText.Visibility = Visibility.Collapsed;
            PinBox.Focus();
        }
    }
}
