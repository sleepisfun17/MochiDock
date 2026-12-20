using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Views;

public sealed record PrivacyScreenSnapshot(
    MochiDock.Models.WeatherInfo? WeatherInfo,
    string WeatherText,
    string PrayerText,
    string MeetingText,
    string MediaText,
    PrivacyScreenNotificationProjection Notifications,
    PrivacyScreenNotificationDetail Detail);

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
    private readonly Func<PrivacyScreenSnapshot>? _snapshotProvider;
    private readonly PrivacyScreenScaleMetrics _metrics;
    private readonly DispatcherTimer? _clockTimer;
    private readonly DispatcherTimer _pinTimer;
    private DateTimeOffset _lastPinActivityUtc;
    private int _pinTickCount;
    private int _pinDriftStep;
    private string? _lastSnapshotFingerprint;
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
        Action onUnlocked,
        PrivacyScreenSize size = PrivacyScreenSize.Medium,
        Func<PrivacyScreenSnapshot>? snapshotProvider = null)
    {
        _bounds = bounds;
        _hasPin = hasPin;
        _onWakeRequested = onWakeRequested;
        _verifyPin = verifyPin;
        _onUnlocked = onUnlocked;
        _snapshotProvider = snapshotProvider;
        _metrics = PrivacyScreenPolicy.MetricsFor(size);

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
            if (++_pinTickCount % 45 == 0)
            {
                ApplyPinDrift();
            }
        };

        if (isPrimary && !pureBlack)
        {
            ScreensaverStack.Visibility = Visibility.Visible;
            SleepingMascot.ApplyTheme(MascotControl.ToMascotTheme(theme), MascotChoice.Resolve(mascotChoice, theme));
            ApplyScaleMetrics();
            HintText.Text = hasPin ? "Click or press any key to enter PIN" : "Click or press Esc to wake";
            UpdateClock();
            RefreshSnapshot();

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (_, _) =>
            {
                UpdateClock();
                RefreshSnapshot();
                if (++_tickCount % 45 == 0)
                {
                    var (dx, dy) = PrivacyScreenPolicy.NextDriftOffset(++_driftStep, 90, 55);
                    DriftTransform.X = dx;
                    DriftTransform.Y = dy;
                }
            };
            _clockTimer.Start();
        }

        Closed += (_, _) =>
        {
            _clockTimer?.Stop();
            _pinTimer.Stop();
        };
    }

    private void ApplyScaleMetrics()
    {
        SleepingMascot.Width = _metrics.MascotWidth;
        SleepingMascot.Height = _metrics.MascotHeight;
        ClockText.FontSize = _metrics.ClockFontSize;
        DateText.FontSize = _metrics.DateFontSize;
        WeatherSummaryText.FontSize = _metrics.InfoFontSize;
        PrayerSummaryText.FontSize = _metrics.InfoFontSize;
        MeetingSummaryText.FontSize = _metrics.InfoFontSize;
        SummarySep1.FontSize = _metrics.InfoFontSize;
        SummarySep2.FontSize = _metrics.InfoFontSize;
        SummaryRow.MaxWidth = _metrics.CardWidth + 60;
        double iconSm = _metrics.InfoFontSize + 1;
        WeatherIconHost.Width = iconSm + 3;
        WeatherIconHost.Height = iconSm + 3;
        PrayerIconHost.Width = iconSm;
        PrayerIconHost.Height = iconSm;
        MeetingIconHost.Width = iconSm;
        MeetingIconHost.Height = iconSm;
        MediaIconHost.Width = iconSm;
        MediaIconHost.Height = iconSm;
        MediaTextBlock.FontSize = _metrics.InfoFontSize;
        MediaTextBlock.MaxWidth = _metrics.CardWidth - 28;
        OverflowCountText.FontSize = _metrics.CardMetaFontSize;
        HintText.FontSize = _metrics.CardMetaFontSize;
    }

    private void RefreshSnapshot()
    {
        if (_snapshotProvider == null) return;
        var snap = _snapshotProvider();
        string fp = BuildFingerprint(snap);
        if (string.Equals(fp, _lastSnapshotFingerprint, StringComparison.Ordinal)) return;
        _lastSnapshotFingerprint = fp;

        bool hasWeather = !string.IsNullOrWhiteSpace(snap.WeatherText);
        bool hasPrayer = !string.IsNullOrWhiteSpace(snap.PrayerText);
        bool hasMeeting = !string.IsNullOrWhiteSpace(snap.MeetingText);

        WeatherIconHost.Content = snap.WeatherInfo;
        WeatherIconHost.Visibility = snap.WeatherInfo != null ? Visibility.Visible : Visibility.Collapsed;
        WeatherSummaryText.Text = snap.WeatherText;
        WeatherSummaryItem.Visibility = hasWeather ? Visibility.Visible : Visibility.Collapsed;

        PrayerSummaryText.Text = snap.PrayerText;
        PrayerSummaryItem.Visibility = hasPrayer ? Visibility.Visible : Visibility.Collapsed;

        MeetingSummaryText.Text = snap.MeetingText;
        MeetingSummaryItem.Visibility = hasMeeting ? Visibility.Visible : Visibility.Collapsed;

        SummarySep1.Visibility = hasWeather && (hasPrayer || hasMeeting) ? Visibility.Visible : Visibility.Collapsed;
        SummarySep2.Visibility = hasPrayer && hasMeeting ? Visibility.Visible : Visibility.Collapsed;
        SummaryRow.Visibility = hasWeather || hasPrayer || hasMeeting ? Visibility.Visible : Visibility.Collapsed;

        MediaTextBlock.Text = snap.MediaText;
        MediaPill.Visibility = string.IsNullOrWhiteSpace(snap.MediaText) ? Visibility.Collapsed : Visibility.Visible;

        var notifs = snap.Notifications;
        if (!notifs.HasAny)
        {
            NotificationsPanel.Visibility = Visibility.Collapsed;
            NotificationBadgesList.ItemsSource = null;
            NotificationCardsList.ItemsSource = null;
            OverflowCountText.Visibility = Visibility.Collapsed;
            return;
        }

        NotificationsPanel.Visibility = Visibility.Visible;
        if (snap.Detail == PrivacyScreenNotificationDetail.CountsOnly)
        {
            double badgeIconSize = _metrics.BadgeFontSize + 1.5;
            NotificationBadgesList.ItemsSource = notifs.Badges
                .Select(b => new PrivacyBadgeVm(b.DisplayText, CreateTintedNavIcon(b.Source, b.AccentHex), badgeIconSize, _metrics.BadgeFontSize))
                .ToList();
            NotificationBadgesList.Visibility = Visibility.Visible;
            NotificationCardsList.ItemsSource = null;
            NotificationCardsList.Visibility = Visibility.Collapsed;
            OverflowCountText.Visibility = Visibility.Collapsed;
        }
        else
        {
            double cardIconSize = _metrics.CardMetaFontSize + 1.5;
            NotificationBadgesList.ItemsSource = null;
            NotificationBadgesList.Visibility = Visibility.Collapsed;
            NotificationCardsList.ItemsSource = notifs.Cards
                .Select(c => new PrivacyCardVm(
                    c.AppLabel,
                    c.SenderOrTitle,
                    c.Preview,
                    c.TimeText,
                    CreateTintedNavIcon(c.Source, c.AccentHex),
                    cardIconSize,
                    _metrics.CardWidth,
                    _metrics.CardFontSize,
                    _metrics.CardMetaFontSize,
                    c.HasPreview ? Visibility.Visible : Visibility.Collapsed))
                .ToList();
            NotificationCardsList.Visibility = notifs.Cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            OverflowCountText.Text = notifs.OverflowText;
            OverflowCountText.Visibility = notifs.OverflowCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private UIElement? CreateTintedNavIcon(string source, string accentHex)
    {
        string key = source switch
        {
            "WhatsApp" or "Discord" => "NavMessage",
            "Email" => "NavMail",
            _ => "NavBell",
        };
        if (TryFindResource(key) is not System.Windows.Controls.Viewbox vb) return null;

        var brush = BrushFor(accentHex);
        if (vb.Child is System.Windows.Controls.Canvas canvas)
        {
            foreach (var path in canvas.Children.OfType<System.Windows.Shapes.Path>())
            {
                if (path.Stroke != null) path.Stroke = brush;
                if (path.Fill != null) path.Fill = brush;
            }
        }
        return vb;
    }

    private static string BuildFingerprint(PrivacyScreenSnapshot snap)
    {
        var sb = new StringBuilder();
        sb.Append(snap.WeatherInfo?.IconKind).Append('|')
          .Append(snap.WeatherText).Append('|')
          .Append(snap.PrayerText).Append('|')
          .Append(snap.MeetingText).Append('|')
          .Append(snap.MediaText).Append('|')
          .Append((int)snap.Detail).Append('|')
          .Append(snap.Notifications.OverflowCount);
        foreach (var b in snap.Notifications.Badges)
            sb.Append('|').Append(b.Source).Append(':').Append(b.Count);
        foreach (var c in snap.Notifications.Cards)
            sb.Append('|').Append(c.Source).Append(':').Append(c.SenderOrTitle).Append(':').Append(c.Preview).Append(':').Append(c.TimeText);
        return sb.ToString();
    }

    private static SolidColorBrush BrushFor(string hex)
    {
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return System.Windows.Media.Brushes.LightGray;
        }
    }

    private sealed record PrivacyBadgeVm(string DisplayText, UIElement? Icon, double IconSize, double FontSize);

    private sealed record PrivacyCardVm(
        string AppLabel,
        string SenderOrTitle,
        string Preview,
        string TimeText,
        UIElement? Icon,
        double IconSize,
        double CardWidth,
        double FontSize,
        double MetaFontSize,
        Visibility PreviewVisibility);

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
