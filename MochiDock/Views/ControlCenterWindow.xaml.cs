using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views;

/// <summary>
/// Tray-anchored Control Center flyout: audio output rotation/picker, master volume, per-app volume mixer with
/// persistent locks (solving WhatsApp and other Store/Electron resets), quick toggles with vector icons,
/// display brightness presets &amp; live brightness sliders (WMI + DDC/CI), and desk scenes.
/// Owns radio/display services only while visible and hides cleanly on click-away or Escape.
/// </summary>
public partial class ControlCenterWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const uint WDA_NONE = 0x00000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
    private const double BaseWidth = 376;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private const string Wifi = "wifi", Bluetooth = "bluetooth", Mic = "mic", Theme = "theme", Awake = "awake", MusicOff = "musicoff";
    private sealed record QuickTile(Button Button, Path Icon, Ellipse Dot, TextBlock Label);

    private static readonly Geometry SunIconGeometry = CreateFrozenGeometry(
        "M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 M12,2 L12,4 M12,20 L12,22 M4.93,4.93 L6.34,6.34 M17.66,17.66 L19.07,19.07 M2,12 L4,12 M20,12 L22,12 M4.93,19.07 L6.34,17.66 M17.66,6.34 L19.07,4.93");

    private static Geometry CreateFrozenGeometry(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    private readonly MainViewModel _viewModel;
    private readonly Dictionary<string, QuickTile> _tiles = [];
    private readonly Dictionary<string, bool> _tileStates = [];
    private readonly HashSet<string> _busyTiles = [];
    private readonly Dictionary<string, Slider> _displaySliders = [];
    private readonly Dictionary<string, TextBlock> _displayTexts = [];
    private readonly Dictionary<string, string> _displayNames = [];
    private readonly Dictionary<string, int> _displayContrasts = [];   // only displays with an adjustable contrast; it has no slider here, presets set it
    private readonly Dictionary<(string Id, bool IsContrast), int> _pendingDisplays = [];
    private readonly DisplayWriteQueue _displayWrites = new("ControlCenter");
    private readonly DispatcherTimer _displayWriteTimer;
    private readonly FlyoutDismissHook _dismissHook;
    private QuickControlsService? _radioService;
    private ExternalMonitorService? _monitors;
    private CancellationTokenSource? _cts;
    private int _displayVersion;
    private bool _updating;
    private bool _writingDisplays;
    private bool _masterMuted;
    private ContextMenu? _openMenu;
    private bool _keyboardMode;
    private IntPtr _usedBefore;
    private bool _allowClose;
    private DateTime _lastDismissUtc = DateTime.MinValue;
    private (int X, int Y)? _anchorPhysical;

    /// <summary>Raised when the user clicks the top-right pop-out button to open Controls in the main top dock.</summary>
    public event Action? OpenInDockRequested;

    public ControlCenterWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        BuildQuickTiles();
        _displayWriteTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _displayWriteTimer.Tick += (_, _) => { _displayWriteTimer.Stop(); UiAsync.Fire(FlushDisplaysAsync, "ControlCenter"); };
        _dismissHook = new FlyoutDismissHook(Dispatcher);
        _dismissHook.OutsideClicked += OnOutsideClicked;
        _dismissHook.EscapePressed += OnEscapePressed;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        ApplyInterfaceScale();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        ApplyActivationStyle(hwnd);
        ApplyScreenCaptureExclusion();
    }

    private void ApplyActivationStyle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW;
        exStyle = _keyboardMode ? exStyle & ~WS_EX_NOACTIVATE : exStyle | WS_EX_NOACTIVATE;
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    private void ApplyScreenCaptureExclusion()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        uint affinity = _viewModel.ExcludeFromScreenCapture ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE;
        if (!SetWindowDisplayAffinity(hwnd, affinity))
            AppLog.Warn("ControlCenter", $"SetWindowDisplayAffinity({affinity}) failed: {Marshal.GetLastWin32Error()}");
    }

    private void ApplyInterfaceScale()
    {
        double scale = Math.Clamp(_viewModel.EffectiveInterfaceScalePercent / 100.0, 0.8, 2.0);
        InterfaceScaleTransform.ScaleX = scale;
        InterfaceScaleTransform.ScaleY = scale;
        Width = Math.Round(BaseWidth * scale);
        MasterVolumeSlider.SmallChange = _viewModel.VolumeScrollStep;
        // A menu does not follow the zoom of the tile it opens from.
        foreach (var tile in _tiles.Values)
            if (tile.Button.ContextMenu is { } menu) menu.LayoutTransform = new ScaleTransform(scale, scale);
        if (IsVisible) PositionWindow();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ExcludeFromScreenCapture))
            Dispatcher.BeginInvoke(ApplyScreenCaptureExclusion);
        else if (e.PropertyName is nameof(MainViewModel.EffectiveInterfaceScalePercent) or nameof(MainViewModel.VolumeScrollStep))
            Dispatcher.BeginInvoke(ApplyInterfaceScale);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideFlyout(giveKeyboardBack: true);
            return;
        }
        StopSession();
        base.OnClosing(e);
    }

    public void CloseForExit()
    {
        _allowClose = true;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        bool levelsWaiting = _pendingDisplays.Count > 0;
        StopSession();
        if (levelsWaiting) _displayWrites.Idle.Wait(1000);   // the process ends soon; give the last level time to reach the monitor
        _dismissHook.Dispose();
        Close();
    }

    /// <summary>Toggles the flyout open or closed, debouncing clicks on the tray icon that just dismissed the flyout.</summary>
    public void Toggle((int X, int Y)? anchorPhysical = null, bool takeKeyboard = false)
    {
        if (IsVisible)
        {
            HideFlyout(giveKeyboardBack: true);
            return;
        }
        // Clicking the tray icon while open triggers WM_LBUTTONDOWN (outside dismiss) right before WM_LBUTTONUP arrives.
        if (anchorPhysical != null && (DateTime.UtcNow - _lastDismissUtc).TotalMilliseconds < 350)
            return;

        ShowFlyout(anchorPhysical, takeKeyboard);
    }

    /// <summary>Opened from the tray it never takes the focus, so the next taskbar click works. Opened by the shortcut it takes the keyboard.</summary>
    public void ShowFlyout((int X, int Y)? anchorPhysical = null, bool takeKeyboard = false)
    {
        _anchorPhysical = anchorPhysical;
        _keyboardMode = takeKeyboard;
        _usedBefore = takeKeyboard ? ForegroundApp.Current : IntPtr.Zero;
        ApplyActivationStyle(new WindowInteropHelper(this).EnsureHandle());
        StartSession();
        PositionWindow();
        Show();
        UpdateLayout();
        PositionWindow();
        SyncDismissBounds();
        _dismissHook.Start();
        if (!takeKeyboard) return;
        Activate();
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible && _keyboardMode) MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }, DispatcherPriority.Input);
    }

    /// <param name="giveKeyboardBack">True when the user closed it from the keyboard: the app used before gets the focus again.</param>
    public void HideFlyout(bool giveKeyboardBack = false)
    {
        _dismissHook.Stop();
        if (!IsVisible) return;
        if (_openMenu is { } menu) menu.IsOpen = false;
        bool giveBack = giveKeyboardBack && _keyboardMode && HasKeyboard;
        _keyboardMode = false;
        StopSession();
        Hide();
        if (giveBack) ForegroundApp.Return(_usedBefore);
    }

    // With the keyboard the window is a normal active one, so switching to another app (Alt+Tab) closes it. Not inside the event:
    // hiding during the switch disturbs the click that caused it.
    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!_keyboardMode) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!_keyboardMode || !IsVisible || HasKeyboard) return;
            _lastDismissUtc = DateTime.UtcNow;   // the click may be on the tray icon, which must not open it again
            HideFlyout();
        });
    }

    private void OnOutsideClicked(int x, int y)
    {
        if (!IsVisible) return;
        // An open menu can reach outside the flyout. A click on it is not a click outside, but a click on any other app closes both:
        // without the focus, Windows never tells the menu about that click.
        if (_openMenu != null && IsOwnWindowAt(x, y)) return;
        _lastDismissUtc = DateTime.UtcNow;
        HideFlyout();
    }

    /// <summary>True when this is the window Windows sends keys to. <see cref="Window.IsActive"/> can be true without that.</summary>
    private bool HasKeyboard => ForegroundApp.Current == new WindowInteropHelper(this).Handle;

    private static bool IsOwnWindowAt(int x, int y)
    {
        GetWindowThreadProcessId(WindowFromPoint(new POINT { X = x, Y = y }), out uint pid);
        return pid == (uint)Environment.ProcessId;
    }

    private void OnEscapePressed()
    {
        // With the keyboard, the open menu or Window_PreviewKeyDown gets the key itself; acting here too would close both at once.
        if (!IsVisible || HasKeyboard) return;
        if (_openMenu is { } menu) menu.IsOpen = false;   // Esc closes the menu first, then the flyout
        else HideFlyout();
    }

    private void SyncDismissBounds()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rc))
            _dismissHook.UpdateBounds(rc.Left, rc.Top, rc.Right, rc.Bottom);
    }

    private void StartSession()
    {
        StopSession();
        _cts = new CancellationTokenSource();
        _radioService = new QuickControlsService();
        _monitors = new ExternalMonitorService();
        _radioService.RadioStateChanged += OnRadioStateChanged;
        _viewModel.AudioService.MasterVolumeChanged += OnMasterVolumeChanged;
        _viewModel.AudioService.DefaultPlaybackDeviceChanged += OnDefaultDeviceChanged;
        _viewModel.MicMuteChanged += OnMicMuteChanged;
        _viewModel.SleepTimersChanged += RefreshSleepTiles;

        _viewModel.RefreshAudioDeviceName();
        RefreshMasterVolume();
        AppVolumeMixer.RefreshRows();
        RefreshSleepTiles();
        BuildPresets();
        UiAsync.Fire(RefreshRadiosAsync, "ControlCenter");
        UiAsync.Fire(RefreshTogglesAsync, "ControlCenter");
        UiAsync.Fire(RefreshDisplaysAsync, "ControlCenter");
    }

    private void StopSession()
    {
        _displayWriteTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        if (_radioService != null)
        {
            _radioService.RadioStateChanged -= OnRadioStateChanged;
            _radioService.Dispose();
            _radioService = null;
        }
        var monitors = _monitors;
        _monitors = null;
        if (monitors != null)
        {
            // Levels changed just before closing are still written; the monitor handles close after that.
            var last = _pendingDisplays.ToList();
            _ = _displayWrites.Enqueue(() =>
            {
                try { WriteLevels(monitors, last); }
                finally { monitors.Dispose(); }
            });
        }

        _viewModel.AudioService.MasterVolumeChanged -= OnMasterVolumeChanged;
        _viewModel.AudioService.DefaultPlaybackDeviceChanged -= OnDefaultDeviceChanged;
        _viewModel.MicMuteChanged -= OnMicMuteChanged;
        _viewModel.SleepTimersChanged -= RefreshSleepTiles;
        _busyTiles.Clear();
        _pendingDisplays.Clear();
        _displayVersion++;
    }

    private void PositionWindow()
    {
        MonitorScreen? screen = _anchorPhysical is { } pt
            ? MultiMonitorHelper.FromPoint(pt.X, pt.Y)
            : MultiMonitorHelper.GetTargetScreen(_viewModel.Settings.TargetMonitor);
        screen ??= MultiMonitorHelper.GetTargetScreen();
        if (screen == null) return;

        var (dpiX, dpiY) = MultiMonitorHelper.GetDpiScale(screen, this);
        var wa = screen.WorkingArea;
        double workLeft = wa.Left / dpiX;
        double workTop = wa.Top / dpiY;
        double workRight = wa.Right / dpiX;
        double workBottom = wa.Bottom / dpiY;

        MaxHeight = AppVolumePolicy.ClampFlyoutMaxHeight(workBottom - workTop, preferredMax: 760, margin: 16);

        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = Math.Min(MaxHeight, ActualHeight > 0 ? ActualHeight : 480);
        double? ax = _anchorPhysical is { } a ? a.X / dpiX : null;
        double? ay = _anchorPhysical is { } b ? b.Y / dpiY : null;

        var (left, top) = AppVolumePolicy.ComputeFlyoutPosition(workLeft, workTop, workRight, workBottom, w, h, ax, ay, margin: 8);
        Left = MultiMonitorHelper.RoundToDevicePixel(left, dpiX);
        Top = MultiMonitorHelper.RoundToDevicePixel(top, dpiY);
        SyncDismissBounds();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible) PositionWindow();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _openMenu == null)
        {
            HideFlyout(giveKeyboardBack: true);
            e.Handled = true;
        }
    }

    // ---- Audio output & master volume ----------------------------------------------------------------------------------

    private void OnDefaultDeviceChanged(float _, bool __) => Dispatcher.BeginInvoke(() =>
    {
        if (!IsVisible) return;
        _viewModel.RefreshAudioDeviceName();
        RefreshMasterVolume();
        AppVolumeMixer.RefreshRows();
    });

    private void AudioSwitch_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SwitchNextAudioDevice();
        RefreshMasterVolume();
        AppVolumeMixer.RefreshRows();
    }

    private void AudioPicker_Requested(object? sender, FrameworkElement anchor) => OpenDevicePicker(anchor);

    private void OpenDevicePicker(FrameworkElement anchor)
    {
        try
        {
            _openMenu = Controls.AudioDevicePickerMenu.Show(
                anchor,
                _viewModel,
                System.Windows.Controls.Primitives.PlacementMode.Bottom,
                onSelected: () =>
                {
                    RefreshMasterVolume();
                    AppVolumeMixer.RefreshRows();
                },
                onChooseSettings: () => HideFlyout(),
                onClosed: () => _openMenu = null);
        }
        catch (Exception ex)
        {
            _openMenu = null;
            AppLog.Warn("ControlCenter", ex);
        }
    }

    private void OpenInDock_Click(object sender, RoutedEventArgs e)
    {
        HideFlyout();
        OpenInDockRequested?.Invoke();
    }

    private void OnMasterVolumeChanged(float percent, bool muted) => Dispatcher.BeginInvoke(() =>
    {
        if (IsVisible && !MasterVolumeSlider.IsMouseCaptureWithin) ShowMasterVolume(percent, muted);
    });

    private void RefreshMasterVolume()
    {
        float vol = _viewModel.AudioService.GetMasterVolume();
        bool muted = _viewModel.AudioService.IsMuted();
        ShowMasterVolume(vol, muted);
    }

    private void ShowMasterVolume(float percent, bool muted)
    {
        _masterMuted = muted;
        _updating = true;
        try { MasterVolumeSlider.Value = percent; }
        finally { _updating = false; }
        MasterVolumeValue.Text = muted ? "Muted" : QuickControlsPolicy.BrightnessText((int)Math.Round(percent));
        MasterVolumeSlider.Opacity = muted ? 0.45 : 1.0;
    }

    private void MasterVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        int val = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _viewModel.AudioService.SetMasterVolume(val);
        MasterVolumeValue.Text = _masterMuted ? "Muted" : QuickControlsPolicy.BrightnessText(val);
    }

    private void MasterVolume_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        double step = _viewModel.VolumeScrollStep;
        double delta = e.Delta > 0 ? step : -step;
        MasterVolumeSlider.Value = Math.Clamp(MasterVolumeSlider.Value + delta, 0, 100);
        e.Handled = true;
    }

    private void MasterMute_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        bool muted = await Task.Run(_viewModel.AudioService.ToggleMute);
        if (IsVisible) ShowMasterVolume((float)MasterVolumeSlider.Value, muted);
    }, "ControlCenter");

    // ---- Quick Controls (with monochrome vector icons) -----------------------------------------------------------------

    private void QuickDrawerToggle_Click(object sender, RoutedEventArgs e)
    {
        bool collapsing = QuickDrawerBody.Visibility == Visibility.Visible;
        QuickDrawerBody.Visibility = collapsing ? Visibility.Collapsed : Visibility.Visible;
        QuickDrawerChevronRotate.Angle = collapsing ? -90 : 0;
    }

    private void BuildQuickTiles()
    {
        QuickTilesGrid.Children.Clear();
        _tiles.Clear();
        AddQuickTile(Wifi, "Wi-Fi", "M12 20h.01 M2 8.8a15 15 0 0 1 20 0 M5 12.9a10 10 0 0 1 14 0 M8.5 16.4a5 5 0 0 1 7 0", "Toggle Wi-Fi");
        AddQuickTile(Bluetooth, "Bluetooth", "M7 7l10 10-5 5V2l5 5L7 17", "Toggle Bluetooth");
        AddQuickTile(Mic, "Mic mute", "M12 2a3 3 0 0 0-3 3v7a3 3 0 0 0 6 0V5a3 3 0 0 0-3-3z M19 10v2a7 7 0 0 1-14 0v-2 M12 19v3", "Mute or unmute microphone");
        AddQuickTile(Theme, "Dark", "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z", "Switch Windows Dark / Light mode");
        AddQuickTile(Awake, "Awake", "M4 4h16a1 1 0 0 1 1 1v11a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1Z M12 17v4 M8 21h8",
            $"Keeps the PC and its display on for {SleepTimers.LengthText((int)SleepTimers.DefaultAwake.TotalMinutes)}. Right-click for another length.");
        AddQuickTile(MusicOff, "Music off", "M14 15.5V4c2.6.6 4.5 2.3 4.5 5 M8 16.5a3 2.6 0 1 0 6 0a3 2.6 0 1 0 -6 0",
            $"Pauses what is playing in {SleepTimers.LengthText((int)SleepTimers.DefaultMusic.TotalMinutes)}. Right-click for another length.");
        AttachSleepLengthMenu(Awake, SleepTimers.AwakeChoices, d => { _viewModel.KeepAwake(d); RefreshSleepTiles(); });
        AttachSleepLengthMenu(MusicOff, SleepTimers.MusicChoices, d => { _viewModel.PauseMusicIn(d); RefreshSleepTiles(); });
    }

    private void AttachSleepLengthMenu(string key, IReadOnlyList<int> minutes, Action<TimeSpan> start)
    {
        if (!_tiles.TryGetValue(key, out var tile)) return;
        var menu = new ContextMenu();
        if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
        var itemStyle = TryFindResource("ModernTrayMenuItemStyle") as Style;
        foreach (int length in minutes)
        {
            var item = new MenuItem { Header = SleepTimers.LengthText(length) };
            if (itemStyle != null) item.Style = itemStyle;
            int mins = length;
            item.Click += (_, _) => start(TimeSpan.FromMinutes(mins));
            menu.Items.Add(item);
        }
        menu.Opened += (_, _) => _openMenu = menu;
        menu.Closed += (_, _) => { if (ReferenceEquals(_openMenu, menu)) _openMenu = null; };
        tile.Button.ContextMenu = menu;
    }

    private void AddQuickTile(string key, string label, string iconPathData, string tooltip)
    {
        var iconPath = new Path
        {
            Data = CreateFrozenGeometry(iconPathData),
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        iconPath.SetResourceReference(Shape.StrokeProperty, "IslandSecondaryInkBrush");

        var iconCanvas = new Canvas { Width = 24, Height = 24 };
        iconCanvas.Children.Add(iconPath);
        var iconBox = new Viewbox
        {
            Width = 13,
            Height = 13,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = iconCanvas,
        };

        var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        dot.SetResourceReference(Shape.FillProperty, "IslandMutedInkBrush");

        var text = new TextBlock
        {
            Text = label,
            Style = (Style)FindResource("CardCaptionText"),
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "IslandInkBrush");

        var row = new DockPanel();
        DockPanel.SetDock(iconBox, Dock.Left);
        DockPanel.SetDock(dot, Dock.Right);
        row.Children.Add(iconBox);
        row.Children.Add(dot);
        row.Children.Add(text);

        var btn = new Button
        {
            Style = (Style)FindResource("IslandSubCardActionButton"),
            Content = row,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
            Padding = new Thickness(7, 6, 7, 6),
            Margin = new Thickness(2),
            Tag = key,
            ToolTip = tooltip,
            IsEnabled = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(btn, label);
        btn.Click += QuickTile_Click;
        QuickTilesGrid.Children.Add(btn);
        _tiles[key] = new QuickTile(btn, iconPath, dot, text);
        _tileStates[key] = false;
    }

    private void SetTileState(string key, bool isOn, bool enabled, string? labelOverride = null, string? tooltipOverride = null)
    {
        if (!_tiles.TryGetValue(key, out var tile)) return;
        _tileStates[key] = isOn;
        tile.Button.IsEnabled = enabled;
        tile.Icon.SetResourceReference(Shape.StrokeProperty, isOn ? "IslandGreenBrush" : "IslandSecondaryInkBrush");
        tile.Dot.SetResourceReference(Shape.FillProperty, isOn ? "IslandGreenBrush" : "IslandMutedInkBrush");
        tile.Button.SetResourceReference(Button.BorderBrushProperty, isOn ? "IslandSelectionBorderBrush" : "IslandSubCardBorderBrush");
        if (labelOverride != null)
        {
            tile.Label.Text = labelOverride;
            System.Windows.Automation.AutomationProperties.SetName(tile.Button, labelOverride);
        }
        if (tooltipOverride != null)
            tile.Button.ToolTip = tooltipOverride;
    }

    private void OnRadioStateChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (IsVisible && _radioService != null) UiAsync.Fire(RefreshRadiosAsync, "ControlCenter");
    });

    private async Task RefreshRadiosAsync()
    {
        var service = _radioService;
        var cts = _cts;
        if (service == null || cts == null) return;
        try
        {
            var radios = await service.ReadRadiosAsync(cts.Token);
            if (_radioService != service) return;
            SetTileState(Wifi, radios[QuickRadioKind.WiFi] == QuickRadioStatus.On, QuickControlsPolicy.CanToggle(radios[QuickRadioKind.WiFi]));
            SetTileState(Bluetooth, radios[QuickRadioKind.Bluetooth] == QuickRadioStatus.On, QuickControlsPolicy.CanToggle(radios[QuickRadioKind.Bluetooth]));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
    }

    private void OnMicMuteChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (IsVisible) UiAsync.Fire(RefreshTogglesAsync, "ControlCenter");
    });

    private async Task RefreshTogglesAsync()
    {
        var cts = _cts;
        if (cts == null) return;
        try
        {
            var (mic, light) = await Task.Run(() => (SystemTogglesService.GetMicMuted(), SystemTogglesService.GetLightTheme()), cts.Token);
            if (_cts != cts) return;
            if (!_busyTiles.Contains(Theme))
                SetTileState(Theme, isOn: !light, enabled: true,
                    labelOverride: light ? "Light" : "Dark",
                    tooltipOverride: light ? "Windows theme: Light (click for Dark)" : "Windows theme: Dark (click for Light)");
            if (!_busyTiles.Contains(Mic))
            {
                if (mic is { } muted)
                    SetTileState(Mic, isOn: muted, enabled: true,
                        tooltipOverride: muted ? "Microphone is muted (click to unmute)" : "Microphone is live (click to mute)");
                else
                    SetTileState(Mic, isOn: false, enabled: false, tooltipOverride: "No microphone found");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
    }

    private void RefreshSleepTiles()
    {
        if (_viewModel.AwakeLeft is { } awake && awake > TimeSpan.Zero)
        {
            SetTileState(Awake, true, enabled: true,
                labelOverride: $"Awake · {SleepTimers.LeftText(awake)}",
                tooltipOverride: $"Keeping PC awake ({SleepTimers.LeftText(awake)}). Click to cancel or right-click to change length.");
        }
        else
        {
            SetTileState(Awake, false, enabled: true,
                labelOverride: "Awake",
                tooltipOverride: $"Keeps the PC and its display on for {SleepTimers.LengthText((int)SleepTimers.DefaultAwake.TotalMinutes)}. Right-click for another length.");
        }

        if (_viewModel.MusicLeft is { } music && music > TimeSpan.Zero)
        {
            SetTileState(MusicOff, true, enabled: true,
                labelOverride: $"Off · {SleepTimers.LeftText(music)}",
                tooltipOverride: $"Pausing music ({SleepTimers.LeftText(music)}). Click to cancel or right-click to change length.");
        }
        else
        {
            SetTileState(MusicOff, false, enabled: true,
                labelOverride: "Music off",
                tooltipOverride: $"Pauses what is playing in {SleepTimers.LengthText((int)SleepTimers.DefaultMusic.TotalMinutes)}. Right-click for another length.");
        }
    }

    private void QuickTile_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (sender is not Button { Tag: string key }) return;
        bool next = !_tileStates.GetValueOrDefault(key);

        if (key == Awake) { _viewModel.KeepAwake(next ? SleepTimers.DefaultAwake : TimeSpan.Zero); RefreshSleepTiles(); return; }
        if (key == MusicOff) { _viewModel.PauseMusicIn(next ? SleepTimers.DefaultMusic : TimeSpan.Zero); RefreshSleepTiles(); return; }

        var cts = _cts;
        var service = _radioService;
        if (cts == null || service == null) return;
        _busyTiles.Add(key);
        _tiles[key].Button.IsEnabled = false;
        try
        {
            switch (key)
            {
                case Wifi: await service.SetRadioAsync(QuickRadioKind.WiFi, next, cts.Token); break;
                case Bluetooth: await service.SetRadioAsync(QuickRadioKind.Bluetooth, next, cts.Token); break;
                case Mic: await Task.Run(() => SystemTogglesService.SetMicMuted(next)); break;
                case Theme: await Task.Run(() => SystemTogglesService.SetLightTheme(!next)); break;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
        finally { _busyTiles.Remove(key); }

        if (_cts != cts) return;
        if (key is Wifi or Bluetooth) await RefreshRadiosAsync();
        else await RefreshTogglesAsync();
    }, "ControlCenter");

    // ---- Displays: presets + live brightness sliders -------------------------------------------------------------------

    private async Task RefreshDisplaysAsync()
    {
        var monitors = _monitors;
        var cts = _cts;
        if (monitors == null || cts == null) return;
        int version = ++_displayVersion;
        if (_displaySliders.Count == 0)
        {
            DisplaysLoadingText.Visibility = Visibility.Visible;
            UpdateDisplaysCardVisibility();
        }
        try
        {
            await _displayWrites.Idle;   // a level from just before this opened is on the monitor before it is read
            if (version != _displayVersion || _monitors != monitors) return;
            var list = await Task.Run(() =>
            {
                var found = new List<DisplayControlInfo>();
                if (QuickControlsService.ReadBrightness() is { } builtIn)
                    found.Add(new DisplayControlInfo(DisplayControlInfo.BuiltInId, BrightnessPresetWriter.BuiltInName, true, builtIn, null));
                found.AddRange(monitors.Scan());
                return found;
            }, cts.Token);
            if (version != _displayVersion || _monitors != monitors) return;
            DisplaysLoadingText.Visibility = Visibility.Collapsed;
            ShowDisplays(list);
            BuildPresets();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DisplaysLoadingText.Visibility = Visibility.Collapsed;
            AppLog.Warn("ControlCenter", ex);
        }
    }

    private void ShowDisplays(IReadOnlyList<DisplayControlInfo> displays)
    {
        _updating = true;
        try
        {
            DisplaysPanel.Children.Clear();
            _displaySliders.Clear();
            _displayTexts.Clear();
            _displayNames.Clear();
            _displayContrasts.Clear();

            var adjustable = displays.Where(d => d.Brightness.HasValue).ToList();
            for (int i = 0; i < adjustable.Count; i++)
            {
                var d = adjustable[i];
                int pct = d.Brightness!.Value;
                _displayNames[d.Id] = d.Name;
                if (d.Contrast is { } contrast) _displayContrasts[d.Id] = contrast;

                var sunPath = new Path
                {
                    Data = SunIconGeometry,
                    StrokeThickness = 1.9,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                };
                sunPath.SetResourceReference(Shape.StrokeProperty, "IslandOrangeBrush");
                var sunCanvas = new Canvas { Width = 24, Height = 24 };
                sunCanvas.Children.Add(sunPath);
                var sunIcon = new Viewbox
                {
                    Width = 12,
                    Height = 12,
                    Stretch = Stretch.Uniform,
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = sunCanvas,
                };

                var pctText = new TextBlock
                {
                    Text = QuickControlsPolicy.BrightnessText(pct),
                    Style = (Style)FindResource("CardCaptionText"),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    MinWidth = 32,
                    TextAlignment = TextAlignment.Right,
                };
                pctText.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
                System.Windows.Documents.Typography.SetNumeralAlignment(pctText, FontNumeralAlignment.Tabular);

                var nameText = new TextBlock
                {
                    Text = d.Name,
                    Style = (Style)FindResource("CardCaptionText"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                nameText.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");

                var header = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
                DockPanel.SetDock(sunIcon, Dock.Left);
                DockPanel.SetDock(pctText, Dock.Right);
                header.Children.Add(sunIcon);
                header.Children.Add(pctText);
                header.Children.Add(nameText);

                var slider = new Slider
                {
                    Minimum = 0,
                    Maximum = 100,
                    SmallChange = 5,
                    LargeChange = 10,
                    Value = pct,
                    IsMoveToPointEnabled = true,
                    Style = (Style)FindResource("ModernDarkSlider"),
                    Tag = d.Id,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                System.Windows.Automation.AutomationProperties.SetName(slider, $"{d.Name} brightness");
                slider.ValueChanged += DisplaySlider_Changed;
                slider.PreviewMouseWheel += DisplaySlider_PreviewMouseWheel;

                _displaySliders[d.Id] = slider;
                _displayTexts[d.Id] = pctText;

                var block = new StackPanel { Margin = i < adjustable.Count - 1 ? new Thickness(0, 0, 2, 6) : new Thickness(0, 0, 2, 0) };
                block.Children.Add(header);
                block.Children.Add(slider);
                DisplaysPanel.Children.Add(block);
            }

            UpdateDisplaysCardVisibility();
        }
        finally { _updating = false; }
    }

    private void DisplaySlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || sender is not Slider { Tag: string displayId }) return;
        int value = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _pendingDisplays[(displayId, false)] = value;
        if (_displayTexts.TryGetValue(displayId, out var text))
            text.Text = QuickControlsPolicy.BrightnessText(value);
        _displayWriteTimer.Stop();
        _displayWriteTimer.Start();
        BuildPresets();
    }

    private void DisplaySlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // When the displays list overflows and scrolls, let the wheel scroll the list unless Shift is held.
        if (DisplaysScroll.ScrollableHeight > 0.5 && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            return;

        if (sender is not Slider slider) return;
        double delta = e.Delta > 0 ? 5 : -5;
        slider.Value = Math.Clamp(slider.Value + delta, 0, 100);
        e.Handled = true;
    }

    private async Task FlushDisplaysAsync()
    {
        if (_writingDisplays) { _displayWriteTimer.Start(); return; }
        var monitors = _monitors;
        if (monitors == null || _pendingDisplays.Count == 0) return;

        var batch = _pendingDisplays.ToList();
        _pendingDisplays.Clear();
        _writingDisplays = true;
        try
        {
            await _displayWrites.Enqueue(() => WriteLevels(monitors, batch));
        }
        finally { _writingDisplays = false; }

        if (_pendingDisplays.Count > 0 && _monitors != null) _displayWriteTimer.Start();
    }

    private static void WriteLevels(ExternalMonitorService monitors, List<KeyValuePair<(string Id, bool IsContrast), int>> levels)
    {
        foreach (var (key, value) in levels)
        {
            if (key.Id == DisplayControlInfo.BuiltInId) QuickControlsService.SetBrightness(value);
            else if (key.IsContrast) monitors.SetContrast(key.Id, value);
            else monitors.SetBrightness(key.Id, value);
        }
    }

    private List<(string Name, int Brightness, int? Contrast)> CurrentDisplayLevels()
    {
        var levels = new List<(string, int, int?)>();
        foreach (var (id, slider) in _displaySliders)
        {
            if (_displayNames.TryGetValue(id, out var name))
                levels.Add((name, QuickControlsPolicy.ClampBrightness(slider.Value),
                    _displayContrasts.TryGetValue(id, out int contrast) ? contrast : null));
        }
        return levels;
    }

    private void BuildPresets()
    {
        PresetsPanel.Children.Clear();
        var presets = BrightnessPresets.Normalize(_viewModel.Settings?.BrightnessPresets);
        var levels = CurrentDisplayLevels();
        foreach (var preset in presets)
        {
            bool active = levels.Count > 0 && BrightnessPresets.Matches(preset, levels);
            var btn = new Button
            {
                Content = preset.Name,
                Style = (Style)FindResource(active ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle"),
                Margin = new Thickness(4, 0, 0, 2),
                Padding = new Thickness(8, 2, 8, 2),
                Tag = preset.Name,
                ToolTip = BrightnessPresets.Summary(preset),
            };
            btn.Click += Preset_Click;
            PresetsPanel.Children.Add(btn);
        }
        UpdateDisplaysCardVisibility();
    }

    private void UpdateDisplaysCardVisibility()
    {
        bool anyContent = _displaySliders.Count > 0 || PresetsPanel.Children.Count > 0 || DisplaysLoadingText.Visibility == Visibility.Visible;
        DisplaysCard.Visibility = anyContent ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name }) return;
        var preset = BrightnessPresets.Normalize(_viewModel.Settings?.BrightnessPresets).FirstOrDefault(p => p.Name == name);
        if (preset == null) return;

        if (_displaySliders.Count > 0)
        {
            _updating = true;
            try
            {
                foreach (var (id, slider) in _displaySliders)
                {
                    if (!_displayNames.TryGetValue(id, out var dispName)) continue;
                    var (brightness, contrast) = BrightnessPresets.LevelsToWrite(preset, dispName, _displayContrasts.ContainsKey(id));
                    slider.Value = brightness;
                    _pendingDisplays[(id, false)] = brightness;
                    if (contrast is { } level) _displayContrasts[id] = _pendingDisplays[(id, true)] = level;
                    if (_displayTexts.TryGetValue(id, out var text))
                        text.Text = QuickControlsPolicy.BrightnessText(brightness);
                }
            }
            finally { _updating = false; }
            _displayWriteTimer.Stop();
            _displayWriteTimer.Start();
            BuildPresets();
            return;
        }

        // Fallback if display scan has not finished yet.
        UiAsync.Fire(async () =>
        {
            var monitors = _monitors;
            if (monitors == null) return;
            await Task.Run(() =>
            {
                try
                {
                    var (builtInB, _) = BrightnessPresets.LevelFor(preset, BrightnessPresetWriter.BuiltInName);
                    if (QuickControlsService.ReadBrightness() != null)
                        QuickControlsService.SetBrightness(builtInB);
                    foreach (var d in monitors.Scan())
                    {
                        var (br, co) = BrightnessPresets.LevelFor(preset, d.Name);
                        monitors.SetBrightness(d.Id, br);
                        if (co is { } cv) monitors.SetContrast(d.Id, cv);
                    }
                }
                catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
            });
        }, "ControlCenter");
    }
}
