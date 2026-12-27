using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.Views;

/// <summary>
/// Draggable, always-on-top floating desktop mascot companion with themed speech bubbles.
/// Uses <c>WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE</c> so it stays out of Alt+Tab and never steals focus.
/// </summary>
public partial class DesktopCompanionWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly MainViewModel _viewModel;
    private readonly Action _openDockAction;
    private readonly DispatcherTimer _speechTimer = new();

    private bool _pointerDown;
    private bool _dragging;
    private POINT _dragStartCursor;
    private int _lastDragCursorX;
    private RECT _dragStartRect;
    private int _petSpeechIndex;
    private bool _policyVisible = true;
    private bool _speechOpensDock;
    private bool _closed;

    // Speech bubble layout. BubbleRoot's margin in the XAML leaves room for the shadow; keep ShadowMargin in step with it.
    private static readonly Thickness ShadowMargin = new(14, 10, 14, 18);
    private const double BubbleEdgeMarginDip = 8;
    private const double BubbleGapDip = 4;      // tail tip to mascot
    private const double PopInMs = 160;
    private bool _bubbleBelow;
    private double _bubbleLeftPx;               // bubble body's left edge, screen pixels
    private MonitorRect? _bubbleWorkArea;
    private long _speechAnimGen;
    // The Agents Bubble in the speech bubble; it has no end of its own, and gives way to anything Mochi says.
    private AgentsBubbleState _agentsShown = AgentsBubbleState.Idle;

    public DesktopCompanionWindow(MainViewModel viewModel, Action openDockAction)
    {
        _viewModel = viewModel;
        _openDockAction = openDockAction;
        InitializeComponent();
        SpeechPopup.Opened += (_, _) => RaiseSpeechBubble();

        DataContext = _viewModel;
        CompanionMascot.SetBinding(MascotControl.MoodProperty,
            new System.Windows.Data.Binding(nameof(MainViewModel.MascotMood)) { Source = _viewModel });

        _speechTimer.Tick += (_, _) => { HideSpeech(); ShowAgentsBubble(); };
        SpeechPopup.CustomPopupPlacementCallback = PlaceSpeechBubble;
        _viewModel.CompanionSpeechRequested += OnSpeechRequested;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            _speechTimer.Stop();
            _viewModel.CompanionSpeechRequested -= OnSpeechRequested;
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        };

        ApplySettings();
        ApplyTheme(_viewModel.CapsuleTheme);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        Marshal.SetLastPInvokeError(0);
        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        if (exStyle != 0 || Marshal.GetLastPInvokeError() == 0)
            SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        ApplyScreenCaptureAffinity(_viewModel.ExcludeFromScreenCapture);
        ApplySavedOrDefaultPosition();
    }

    public void ApplySettings()
    {
        var size = DesktopCompanion.ParseSize(_viewModel.Settings.CompanionSize);
        var (w, h) = DesktopCompanion.MascotDimensions(size);
        CompanionMascot.Width = w;
        CompanionMascot.Height = h;

        var pad = DesktopCompanion.OverflowPadding(size);
        MascotHost.Margin = new Thickness(pad.Left, pad.Top, pad.Right, pad.Bottom);

        if (!_viewModel.Settings.CompanionSpeechBubbles)
            HideSpeech();

        ApplyTheme(_viewModel.CapsuleTheme);

        if (IsLoaded)
        {
            UpdateLayout();
            ApplySavedOrDefaultPosition();
        }
        ShowAgentsBubble();
    }

    public void ApplyTheme(string theme)
    {
        var mascotTheme = MascotControl.ToMascotTheme(theme);
        var kind = MascotChoice.Resolve(_viewModel.Settings.Mascot, theme);
        CompanionMascot.ApplyTheme(mascotTheme, kind);
    }

    public bool ApplyScreenCaptureAffinity(bool exclude)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return true;
        if (!SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE))
        {
            MochiDock.Services.AppLog.Warn("Companion", $"SetWindowDisplayAffinity({exclude}) failed with Win32 error {Marshal.GetLastWin32Error()}.");
            return false;
        }
        return true;
    }

    public void SetPolicyVisible(bool visible)
    {
        _policyVisible = visible;
        if (_closed) return;

        if (!visible)
        {
            HideSpeech();
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
            ApplySavedOrDefaultPosition();
            ShowAgentsBubble();
        }

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            PlaceCompanion(hwnd, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public string? GetCurrentMonitorDeviceName()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        return hwnd == IntPtr.Zero ? null : MultiMonitorHelper.FromHandle(hwnd)?.DeviceName;
    }

    public void ReclampToMonitors()
    {
        if (_closed) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return;

        int winW = Math.Max(1, rect.Right - rect.Left);
        int winH = Math.Max(1, rect.Bottom - rect.Top);
        var (workAreas, primary) = GetMonitorWorkAreas();
        var (cx, cy) = DesktopCompanion.ClampToMonitors(rect.Left, rect.Top, winW, winH, workAreas, primary, marginPx: 0);
        PlaceCompanion(hwnd, cx, cy, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void ResetPosition()
    {
        if (_closed) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return;

        int winW = Math.Max(1, rect.Right - rect.Left);
        int winH = Math.Max(1, rect.Bottom - rect.Top);
        var (_, primary) = GetMonitorWorkAreas();
        var (dx, dy) = DesktopCompanion.DefaultPosition(primary, winW, winH, marginPx: 0);
        PlaceCompanion(hwnd, dx, dy, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void ShowSpeech(string text, int durationMs = 6000, bool opensDock = false)
    {
        if (_closed || !_policyVisible || !IsVisible || _dragging) return;
        if (!_viewModel.Settings.EnableDesktopCompanion || !_viewModel.Settings.CompanionSpeechBubbles) return;

        string clean = CompanionSpeech.Truncate(text);
        if (string.IsNullOrEmpty(clean)) return;

        _agentsShown = AgentsBubbleState.Idle;
        _speechOpensDock = opensDock;
        ShowBubble(clean, []);
        _speechTimer.Stop();
        _speechTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(durationMs, 1500, 15000));
        _speechTimer.Start();
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsAgentsBubbleVisible)) ShowAgentsBubble();
    }

    /// <summary>Shows, updates or ends the Agents Bubble, unless Mochi is just saying something: then it comes after that.</summary>
    private void ShowAgentsBubble()
    {
        if (_closed || _speechTimer.IsEnabled) return;
        bool shown = _agentsShown.Mode != AgentsBubbleMode.Idle;
        if (!_viewModel.IsAgentsBubbleOnCompanionVisible)
        {
            if (shown) HideSpeech();
            return;
        }
        if (!_policyVisible || !IsVisible || _dragging) return;
        var state = _viewModel.AgentsBubbleState;
        if (shown && state.Label == _agentsShown.Label && state.ProviderIds.SequenceEqual(_agentsShown.ProviderIds)) return;
        bool pop = !shown || AgentsBubble.ShouldPop(_agentsShown, state);
        _agentsShown = state;
        _speechOpensDock = false;
        ShowBubble(state.Label, state.ProviderIds, state, pop);
    }

    private void ShowBubble(string text, IReadOnlyList<string> providers, AgentsBubbleState? agents = null, bool popIn = true)
    {
        SpeechText.Text = text;
        SpeechIcons.ProviderIds = providers;
        SpeechIcons.Visibility = providers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SpeechIcons.IsPulsing = agents?.Mode == AgentsBubbleMode.Working;
        BubbleShape.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, agents?.Tone == NoticeTone.Attention ? "IslandWarningBrush" : "IslandSubCardBorderBrush");

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _bubbleWorkArea = hwnd != IntPtr.Zero ? MultiMonitorHelper.FromHandle(hwnd)?.WorkingArea : null;

        // Measure the text first so the flip test and the outline use the real bubble size.
        SpeechContent.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Thickness reserved = SpeechContent.Margin;
        Size body = new(
            Math.Max(0, SpeechContent.DesiredSize.Width - reserved.Left - reserved.Right),
            Math.Max(0, SpeechContent.DesiredSize.Height - reserved.Top - reserved.Bottom));
        double dpiY = VisualTreeHelper.GetDpi(this).DpiScaleY;
        _bubbleBelow = false;
        if (_bubbleWorkArea is { } work && MascotHost.IsVisible)
        {
            int mascotTopPx = (int)Math.Round(MascotHost.PointToScreen(new Point(0, 0)).Y);
            int bubbleHeightPx = (int)Math.Ceiling((body.Height + SpeechBubbleGeometry.TailHeight + BubbleGapDip) * dpiY);
            _bubbleBelow = DesktopCompanion.ShouldPlaceBubbleBelow(mascotTopPx, bubbleHeightPx, work.Top);
        }

        SpeechContent.Margin = _bubbleBelow
            ? new Thickness(0, SpeechBubbleGeometry.TailHeight, 0, 0)
            : new Thickness(0, 0, 0, SpeechBubbleGeometry.TailHeight);
        UpdateBubbleShape(body.Width, body.Height);

        bool wasOpen = SpeechPopup.IsOpen;
        if (wasOpen)
        {
            // New text in an open bubble: re-run placement for the new size and side.
            SpeechPopup.HorizontalOffset += 0.01;
            SpeechPopup.HorizontalOffset = 0;
        }
        if (popIn) PlayBubblePopIn();

        SpeechPopup.IsOpen = true;
        RaiseSpeechBubble();
    }

    /// <summary>Lays the bubble out over the mascot (clamped to the monitor work area) and rebuilds its outline.</summary>
    private void UpdateBubbleShape(double width, double height)
    {
        if (width <= 0 || height <= 0) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double tailX = width / 2;
        if (MascotHost.IsVisible && PresentationSource.FromVisual(MascotHost) != null)
        {
            double centerPx = MascotHost.PointToScreen(new Point(MascotHost.ActualWidth / 2, 0)).X;
            double workLeft = _bubbleWorkArea?.Left ?? double.NegativeInfinity;
            double workRight = _bubbleWorkArea?.Right ?? double.PositiveInfinity;
            var (leftPx, tailPx) = DesktopCompanion.BubbleLayout(
                centerPx, width * dpi.DpiScaleX, workLeft, workRight,
                BubbleEdgeMarginDip * dpi.DpiScaleX,
                SpeechBubbleGeometry.DefaultRadius * dpi.DpiScaleX,
                SpeechBubbleGeometry.TailWidth / 2 * dpi.DpiScaleX);
            _bubbleLeftPx = leftPx;
            tailX = tailPx / dpi.DpiScaleX;
        }

        BubbleShape.Data = SpeechBubbleGeometry.Build(width, height, SpeechBubbleGeometry.DefaultRadius, tailX, _bubbleBelow);
        // Pop in from the tail tip.
        BubbleRoot.RenderTransformOrigin = new Point(tailX / width, _bubbleBelow ? 0 : 1);
    }

    private void SpeechContent_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SpeechPopup.IsOpen)
            UpdateBubbleShape(e.NewSize.Width, e.NewSize.Height);
    }

    /// <summary>
    /// Places the popup so the bubble body starts at <see cref="_bubbleLeftPx"/> and the tail tip sits a few DIPs from the
    /// mascot. WPF passes sizes and expects the offset in device pixels, relative to the target's top-left.
    /// </summary>
    private CustomPopupPlacement[] PlaceSpeechBubble(Size popupSize, Size targetSize, Point offset)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double x, y;
        if (PresentationSource.FromVisual(MascotHost) != null)
        {
            double targetLeftPx = MascotHost.PointToScreen(new Point(0, 0)).X;
            x = _bubbleLeftPx - targetLeftPx - ShadowMargin.Left * dpi.DpiScaleX;
        }
        else
        {
            x = (targetSize.Width - popupSize.Width) / 2;
        }

        y = _bubbleBelow
            ? targetSize.Height + (BubbleGapDip - ShadowMargin.Top) * dpi.DpiScaleY
            : -popupSize.Height + (ShadowMargin.Bottom - BubbleGapDip) * dpi.DpiScaleY;
        return new[] { new CustomPopupPlacement(new Point(Math.Round(x), Math.Round(y)), PopupPrimaryAxis.None) };
    }

    /// <summary>A short fade and scale from the tail tip; skipped when Windows animations are off.</summary>
    private void PlayBubblePopIn()
    {
        ++_speechAnimGen;
        BubbleRoot.BeginAnimation(OpacityProperty, null);
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        BubbleRoot.Opacity = 1;
        BubbleScale.ScaleX = BubbleScale.ScaleY = 1;
        if (!MotionTokens.AnimationsEnabled) return;

        var duration = MotionTokens.PopoverInDuration;
        var ease = MotionTokens.EaseOut;
        BubbleRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        var scale = new DoubleAnimation(0.92, 1, duration) { EasingFunction = ease };
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    // The companion and its speech bubble are two top-most windows (the bubble is a Popup), and Windows draws whichever was raised last on
    // top. The companion re-raises itself (HWND_TOPMOST) when it is shown, dragged, re-clamped or put back, which used to bury the bubble
    // behind the mascot. Every such move goes through PlaceCompanion, which puts the open bubble back on top.
    private void PlaceCompanion(IntPtr hwnd, int x, int y, uint flags)
    {
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, flags);
        RaiseSpeechBubble();
        // The Agents Bubble stays, so it has to move along.
        if ((flags & SWP_NOMOVE) == 0 && !_dragging && !_speechTimer.IsEnabled && _agentsShown.Mode != AgentsBubbleMode.Idle)
        {
            _agentsShown = AgentsBubbleState.Idle;
            ShowAgentsBubble();
        }
    }

    private void RaiseSpeechBubble()
    {
        if (!SpeechPopup.IsOpen || SpeechPopup.Child == null) return;
        if (PresentationSource.FromVisual(SpeechPopup.Child) is HwndSource { Handle: var bubble } && bubble != IntPtr.Zero)
            SetWindowPos(bubble, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void HideSpeech()
    {
        _speechTimer.Stop();
        _speechOpensDock = false;
        _agentsShown = AgentsBubbleState.Idle;
        if (!SpeechPopup.IsOpen) return;
        long gen = ++_speechAnimGen;
        if (!MotionTokens.AnimationsEnabled)
        {
            BubbleRoot.BeginAnimation(OpacityProperty, null);
            BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SpeechPopup.IsOpen = false;
            return;
        }
        var duration = MotionTokens.PopoverOutDuration;
        var ease = MotionTokens.EaseExit;
        var fade = new DoubleAnimation(0, duration) { EasingFunction = ease };
        var scale = new DoubleAnimation(0.94, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (gen != _speechAnimGen || _closed) return;
            SpeechPopup.IsOpen = false;
        };
        BubbleRoot.BeginAnimation(OpacityProperty, fade);
        BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
    }

    private void OnSpeechRequested(string text, int durationMs, bool opensDock)
    {
        if (_closed) return;
        Dispatcher.BeginInvoke(() => ShowSpeech(text, durationMs, opensDock));
    }

    private void ApplySavedOrDefaultPosition()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return;

        int winW = Math.Max(1, rect.Right - rect.Left);
        int winH = Math.Max(1, rect.Bottom - rect.Top);
        var (workAreas, primary) = GetMonitorWorkAreas();

        int targetX, targetY;
        if (_viewModel.Settings.CompanionLeft is { } savedX && _viewModel.Settings.CompanionTop is { } savedY)
        {
            (targetX, targetY) = DesktopCompanion.ClampToMonitors(
                (int)Math.Round(savedX), (int)Math.Round(savedY), winW, winH, workAreas, primary, marginPx: 0);
        }
        else
        {
            (targetX, targetY) = DesktopCompanion.DefaultPosition(primary, winW, winH, marginPx: 0);
        }

        PlaceCompanion(hwnd, targetX, targetY, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static (List<CompanionRect> WorkAreas, CompanionRect Primary) GetMonitorWorkAreas()
    {
        var monitors = MultiMonitorHelper.GetAllMonitors();
        var workAreas = new List<CompanionRect>(monitors.Count);
        CompanionRect? primary = null;

        foreach (var m in monitors)
        {
            var wa = m.Screen.WorkingArea;
            var rect = new CompanionRect(wa.Left, wa.Top, wa.Width, wa.Height);
            workAreas.Add(rect);
            if (m.IsPrimary) primary = rect;
        }

        var fallback = primary ?? (workAreas.Count > 0 ? workAreas[0] : new CompanionRect(0, 0, 1920, 1040));
        return (workAreas, fallback);
    }

    private void MascotHost_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!GetCursorPos(out _dragStartCursor) || !GetWindowRect(hwnd, out _dragStartRect)) return;

        _pointerDown = true;
        _dragging = false;
        _lastDragCursorX = _dragStartCursor.X;
        MascotHost.CaptureMouse();
        e.Handled = true;
    }

    private void MascotHost_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_pointerDown || _viewModel.Settings.CompanionLockPosition) return;
        if (!GetCursorPos(out var cur)) return;

        if (!_dragging && DesktopCompanion.IsDragGesture(_dragStartCursor.X, _dragStartCursor.Y, cur.X, cur.Y))
        {
            _dragging = true;
            HideSpeech();
        }

        if (_dragging)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int newX = _dragStartRect.Left + (cur.X - _dragStartCursor.X);
            int newY = _dragStartRect.Top + (cur.Y - _dragStartCursor.Y);
            PlaceCompanion(hwnd, newX, newY, SWP_NOSIZE | SWP_NOACTIVATE);
            CompanionMascot.SetDragTilt(DesktopCompanion.DragTiltAngle(cur.X - _lastDragCursorX));
            _lastDragCursorX = cur.X;
        }
    }

    private void MascotHost_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_pointerDown) return;
        bool wasDragging = _dragging;
        _pointerDown = false;
        _dragging = false;
        if (MascotHost.IsMouseCaptured) MascotHost.ReleaseMouseCapture();

        if (wasDragging)
        {
            CompanionMascot.SetDragTilt(0);
            CompanionMascot.PlayDropSquish();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect))
            {
                int winW = Math.Max(1, rect.Right - rect.Left);
                int winH = Math.Max(1, rect.Bottom - rect.Top);
                var (workAreas, primary) = GetMonitorWorkAreas();
                var (cx, cy) = DesktopCompanion.ClampToMonitors(rect.Left, rect.Top, winW, winH, workAreas, primary, marginPx: 0);
                PlaceCompanion(hwnd, cx, cy, SWP_NOSIZE | SWP_NOACTIVATE);
                _viewModel.UpdateSettings(x =>
                {
                    x.CompanionLeft = cx;
                    x.CompanionTop = cy;
                }, SettingsApply.None);
            }
            ShowAgentsBubble();
        }
        else
        {
            PetCompanion();
        }

        e.Handled = true;
    }

    private void MascotHost_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        bool interrupted = _dragging;   // a normal end of a drag clears it first
        _pointerDown = false;
        _dragging = false;
        CompanionMascot.SetDragTilt(0);
        if (interrupted) ShowAgentsBubble();
    }

    private void PetCompanion()
    {
        CompanionMascot.PetMochi();
        if (_viewModel.Settings.CompanionSpeechBubbles)
        {
            var kind = MascotChoice.Resolve(_viewModel.Settings.Mascot, _viewModel.Settings.CapsuleTheme);
            bool dizzy = _viewModel.MascotMood == MascotMood.Dizzy;
            string line = CompanionSpeech.PettingLine(kind, dizzy, _petSpeechIndex++);
            ShowSpeech(line, 2600);
        }
    }

    private void SpeechBubble_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_agentsShown.Mode != AgentsBubbleMode.Idle)
        {
            _viewModel.ShowAiUsage(rememberSelection: false);   // its card starts with the live sessions
            return;
        }
        bool openDock = _speechOpensDock;
        HideSpeech();
        ShowAgentsBubble();
        if (openDock)
            _openDockAction();
    }

    private void MascotHost_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenContextMenu();
    }

    private void OpenContextMenu()
    {
        try
        {
            static Style? FindStyle(string key) =>
                (System.Windows.Application.Current.MainWindow?.TryFindResource(key)
                 ?? System.Windows.Application.Current.TryFindResource(key)) as Style;

            var menuStyle = FindStyle("ModernTrayMenuStyle");
            var itemStyle = FindStyle("ModernTrayMenuItemStyle");
            var sepStyle = FindStyle("ModernTraySeparatorStyle");

            var menu = new ContextMenu();
            if (menuStyle != null) menu.Style = menuStyle;

            MenuItem MakeItem(string header, Action click)
            {
                var mi = new MenuItem { Header = header };
                if (itemStyle != null) mi.Style = itemStyle;
                mi.Click += (_, _) => click();
                return mi;
            }

            MenuItem MakeCheck(string header, bool isChecked, Action click)
            {
                var tb = new TextBlock
                {
                    Text = isChecked ? "✓" : "",
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                };
                tb.SetResourceReference(TextBlock.ForegroundProperty, "IslandAccentBrush");
                var mi = new MenuItem { Header = header, Icon = tb };
                if (itemStyle != null) mi.Style = itemStyle;
                mi.Click += (_, _) => click();
                return mi;
            }

            void AddSep()
            {
                var sep = new Separator();
                if (sepStyle != null) sep.Style = sepStyle;
                menu.Items.Add(sep);
            }

            menu.Items.Add(MakeItem($"Pet {MascotChoice.DisplayName(MascotChoice.Resolve(_viewModel.Settings.Mascot, _viewModel.Settings.CapsuleTheme))}", PetCompanion));
            menu.Items.Add(MakeItem("Open MochiDock", _openDockAction));
            AddSep();

            var sizeMenu = new MenuItem { Header = "Size" };
            if (itemStyle != null) sizeMenu.Style = itemStyle;
            var currentSize = DesktopCompanion.ParseSize(_viewModel.Settings.CompanionSize);
            sizeMenu.Items.Add(MakeCheck("Small", currentSize == CompanionSize.Small, () =>
                _viewModel.UpdateSettings(x => x.CompanionSize = "Small", SettingsApply.Companion)));
            sizeMenu.Items.Add(MakeCheck("Medium", currentSize == CompanionSize.Medium, () =>
                _viewModel.UpdateSettings(x => x.CompanionSize = "Medium", SettingsApply.Companion)));
            sizeMenu.Items.Add(MakeCheck("Large", currentSize == CompanionSize.Large, () =>
                _viewModel.UpdateSettings(x => x.CompanionSize = "Large", SettingsApply.Companion)));
            menu.Items.Add(sizeMenu);

            menu.Items.Add(MakeCheck("Speech bubbles", _viewModel.Settings.CompanionSpeechBubbles, () =>
                _viewModel.UpdateSettings(x => x.CompanionSpeechBubbles = !x.CompanionSpeechBubbles, SettingsApply.Companion)));
            menu.Items.Add(MakeCheck("Lock position", _viewModel.Settings.CompanionLockPosition, () =>
                _viewModel.UpdateSettings(x => x.CompanionLockPosition = !x.CompanionLockPosition, SettingsApply.Companion)));
            menu.Items.Add(MakeItem("Reset position", () =>
            {
                _viewModel.UpdateSettings(x => { x.CompanionLeft = null; x.CompanionTop = null; }, SettingsApply.Companion);
                ResetPosition();
            }));
            AddSep();

            menu.Items.Add(MakeItem("Mascot settings…", () => App.OpenSettings(SettingsSections.Mascot)));
            menu.Items.Add(MakeItem("Hide desktop companion", () =>
                _viewModel.UpdateSettings(x => x.EnableDesktopCompanion = false, SettingsApply.Companion)));

            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.PlacementTarget = MascotHost;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
            menu.IsOpen = true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Companion", ex);
        }
    }
}
