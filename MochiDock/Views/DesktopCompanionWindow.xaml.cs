using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private readonly MainViewModel _viewModel;
    private readonly Action _openDockAction;
    private readonly DispatcherTimer _speechTimer = new();

    private bool _pointerDown;
    private bool _dragging;
    private POINT _dragStartCursor;
    private RECT _dragStartRect;
    private int _petSpeechIndex;
    private bool _policyVisible = true;
    private bool _speechOpensDock;
    private bool _closed;

    public DesktopCompanionWindow(MainViewModel viewModel, Action openDockAction)
    {
        _viewModel = viewModel;
        _openDockAction = openDockAction;
        InitializeComponent();

        DataContext = _viewModel;
        CompanionMascot.SetBinding(MascotControl.MoodProperty,
            new System.Windows.Data.Binding(nameof(MainViewModel.MascotMood)) { Source = _viewModel });

        _speechTimer.Tick += (_, _) => HideSpeech();
        _viewModel.CompanionSpeechRequested += OnSpeechRequested;
        Closed += (_, _) =>
        {
            _closed = true;
            _speechTimer.Stop();
            _viewModel.CompanionSpeechRequested -= OnSpeechRequested;
        };

        ApplySettings();
        ApplyTheme(_viewModel.CapsuleTheme);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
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
        }

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, 0x0002 | SWP_NOSIZE | SWP_NOACTIVATE);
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
        SetWindowPos(hwnd, HWND_TOPMOST, cx, cy, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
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
        SetWindowPos(hwnd, HWND_TOPMOST, dx, dy, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public void ShowSpeech(string text, int durationMs = 6000, bool opensDock = false)
    {
        if (_closed || !_policyVisible || !IsVisible || _dragging) return;
        if (!_viewModel.Settings.EnableDesktopCompanion || !_viewModel.Settings.CompanionSpeechBubbles) return;

        string clean = CompanionSpeech.Truncate(text);
        if (string.IsNullOrEmpty(clean)) return;

        _speechOpensDock = opensDock;
        SpeechText.Text = clean;

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        bool placeBelow = false;
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect))
        {
            var screen = MultiMonitorHelper.FromHandle(hwnd);
            int workTop = screen?.WorkingArea.Top ?? 0;
            placeBelow = DesktopCompanion.ShouldPlaceBubbleBelow(rect.Top, 64, workTop);
        }

        if (placeBelow)
        {
            SpeechPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            SpeechPopup.VerticalOffset = 6;
            TopTail.Visibility = Visibility.Visible;
            BottomTail.Visibility = Visibility.Collapsed;
        }
        else
        {
            SpeechPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            SpeechPopup.VerticalOffset = -14;
            TopTail.Visibility = Visibility.Collapsed;
            BottomTail.Visibility = Visibility.Visible;
        }

        SpeechPopup.IsOpen = true;
        _speechTimer.Stop();
        _speechTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(durationMs, 1500, 15000));
        _speechTimer.Start();
    }

    private void HideSpeech()
    {
        _speechTimer.Stop();
        _speechOpensDock = false;
        SpeechPopup.IsOpen = false;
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

        SetWindowPos(hwnd, HWND_TOPMOST, targetX, targetY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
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
            SetWindowPos(hwnd, HWND_TOPMOST, newX, newY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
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
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect))
            {
                int winW = Math.Max(1, rect.Right - rect.Left);
                int winH = Math.Max(1, rect.Bottom - rect.Top);
                var (workAreas, primary) = GetMonitorWorkAreas();
                var (cx, cy) = DesktopCompanion.ClampToMonitors(rect.Left, rect.Top, winW, winH, workAreas, primary, marginPx: 0);
                SetWindowPos(hwnd, HWND_TOPMOST, cx, cy, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                _viewModel.UpdateSettings(x =>
                {
                    x.CompanionLeft = cx;
                    x.CompanionTop = cy;
                }, SettingsApply.None);
            }
        }
        else
        {
            PetCompanion();
        }

        e.Handled = true;
    }

    private void MascotHost_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _pointerDown = false;
        _dragging = false;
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
        bool openDock = _speechOpensDock;
        HideSpeech();
        if (openDock)
            _openDockAction();
        e.Handled = true;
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

            menu.Items.Add(MakeItem("Pet Mochi", PetCompanion));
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
