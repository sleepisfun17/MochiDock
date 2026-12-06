using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using MochiDock.Controls;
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

    private readonly MonitorRect _bounds;
    private readonly bool _hasPin;
    private readonly Action _onWakeRequested;
    private readonly Func<string, bool> _verifyPin;
    private readonly Action _onUnlocked;
    private readonly DispatcherTimer? _clockTimer;
    private int _tickCount;
    private int _driftStep;

    public PrivacyScreenWindow(
        MonitorRect bounds,
        bool isPrimary,
        bool pureBlack,
        bool hasPin,
        string theme,
        string mascotChoice,
        Action onWakeRequested,
        Func<string, bool> verifyPin,
        Action onUnlocked)
    {
        _bounds = bounds;
        _hasPin = hasPin;
        _onWakeRequested = onWakeRequested;
        _verifyPin = verifyPin;
        _onUnlocked = onUnlocked;

        InitializeComponent();

        if (isPrimary && !pureBlack)
        {
            ScreensaverStack.Visibility = Visibility.Visible;
            SleepingMascot.ApplyTheme(MascotControl.ToMascotTheme(theme), MascotChoice.Resolve(mascotChoice, theme));
            HintText.Text = hasPin ? "Click or press any key to enter PIN" : "Click or press Esc to wake";
            UpdateClock();

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) =>
            {
                UpdateClock();
                if (++_tickCount % 45 == 0)
                {
                    var (dx, dy) = PrivacyScreenPolicy.NextDriftOffset(++_driftStep, 90, 55);
                    DriftTransform.X = dx;
                    DriftTransform.Y = dy;
                }
            };
            _clockTimer.Start();
        }

        Closed += (_, _) => _clockTimer?.Stop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle | WS_EX_TOOLWINDOW));
        SetWindowPos(hwnd, HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, SWP_SHOWWINDOW);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        DateText.Text = DateDisplay.Full(now);
    }

    public void ShowPinPrompt()
    {
        if (!_hasPin) return;
        Cursor = System.Windows.Input.Cursors.Arrow;
        PinPanel.Visibility = Visibility.Visible;
        PinErrorText.Visibility = Visibility.Collapsed;
        PinBox.Clear();

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        Activate();
        PinBox.Focus();
    }

    public void HidePinPrompt()
    {
        PinPanel.Visibility = Visibility.Collapsed;
        PinErrorText.Visibility = Visibility.Collapsed;
        PinBox.Clear();
        Cursor = System.Windows.Input.Cursors.None;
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
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryUnlock();
        }
    }

    private void PinBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (PinErrorText.Visibility == Visibility.Visible)
            PinErrorText.Visibility = Visibility.Collapsed;
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void CancelPin_Click(object sender, RoutedEventArgs e) => HidePinPrompt();

    private void TryUnlock()
    {
        if (_verifyPin(PinBox.Password))
        {
            _onUnlocked();
            return;
        }

        PinErrorText.Visibility = Visibility.Visible;
        PinBox.Clear();
        PinBox.Focus();
    }
}
