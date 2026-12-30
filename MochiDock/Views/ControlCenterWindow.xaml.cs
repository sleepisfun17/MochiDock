using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace MochiDock.Views;

/// <summary>
/// Tray-anchored Control Center flyout: audio output rotation/picker, master volume, per-app volume mixer with
/// persistent locks (solving WhatsApp and other Store/Electron resets), quick toggles, display brightness presets, and desk scenes.
/// Owns radio/display services only while visible and hides cleanly on click-away or Escape.
/// </summary>
public partial class ControlCenterWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW(IntPtr hwnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const string Wifi = "wifi", Bluetooth = "bluetooth", Mic = "mic", Theme = "theme", Awake = "awake", MusicOff = "musicoff";
    private sealed record QuickTile(Button Button, Ellipse Dot);

    private readonly MainViewModel _viewModel;
    private readonly Dictionary<string, QuickTile> _tiles = [];
    private readonly Dictionary<string, bool> _tileStates = [];
    private readonly HashSet<string> _busyTiles = [];
    private QuickControlsService? _radioService;
    private CancellationTokenSource? _cts;
    private bool _updating;
    private bool _masterMuted;
    private bool _menuOpen;
    private bool _allowClose;
    private DateTime _lastDeactivatedUtc = DateTime.MinValue;
    private (int X, int Y)? _anchorPhysical;

    /// <summary>Raised when the user clicks the top-right pop-out button to open Controls in the main top dock.</summary>
    public event Action? OpenInDockRequested;

    public ControlCenterWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        BuildQuickTiles();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        long exStyle = GetWindowLongPtrW(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtrW(hwnd, GWL_EXSTYLE, new IntPtr(exStyle | WS_EX_TOOLWINDOW));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideFlyout();
            return;
        }
        StopSession();
        base.OnClosing(e);
    }

    public void CloseForExit()
    {
        _allowClose = true;
        StopSession();
        Close();
    }

    /// <summary>Toggles the flyout open or closed, debouncing clicks on the tray icon that just deactivated the window.</summary>
    public void Toggle((int X, int Y)? anchorPhysical = null)
    {
        if (IsVisible)
        {
            HideFlyout();
            return;
        }
        // Clicking the tray icon while the flyout is open triggers Deactivated right before WM_LBUTTONUP arrives.
        if (anchorPhysical != null && (DateTime.UtcNow - _lastDeactivatedUtc).TotalMilliseconds < 280)
            return;

        ShowFlyout(anchorPhysical);
    }

    public void ShowFlyout((int X, int Y)? anchorPhysical = null)
    {
        _anchorPhysical = anchorPhysical;
        StartSession();
        PositionWindow();
        Show();
        UpdateLayout();
        PositionWindow();
        Activate();
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
    }

    public void HideFlyout()
    {
        if (!IsVisible) return;
        StopSession();
        Hide();
    }

    private void StartSession()
    {
        StopSession();
        _cts = new CancellationTokenSource();
        _radioService = new QuickControlsService();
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
    }

    private void StopSession()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        if (_radioService != null)
        {
            _radioService.RadioStateChanged -= OnRadioStateChanged;
            _radioService.Dispose();
            _radioService = null;
        }
        _viewModel.AudioService.MasterVolumeChanged -= OnMasterVolumeChanged;
        _viewModel.AudioService.DefaultPlaybackDeviceChanged -= OnDefaultDeviceChanged;
        _viewModel.MicMuteChanged -= OnMicMuteChanged;
        _viewModel.SleepTimersChanged -= RefreshSleepTiles;
        _busyTiles.Clear();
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

        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : 440;
        double? ax = _anchorPhysical is { } a ? a.X / dpiX : null;
        double? ay = _anchorPhysical is { } b ? b.Y / dpiY : null;

        var (left, top) = AppVolumePolicy.ComputeFlyoutPosition(workLeft, workTop, workRight, workBottom, w, h, ax, ay, margin: 4);
        Left = MultiMonitorHelper.RoundToDevicePixel(left, dpiX);
        Top = MultiMonitorHelper.RoundToDevicePixel(top, dpiY);
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsVisible) PositionWindow();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_menuOpen) return;
        _lastDeactivatedUtc = DateTime.UtcNow;
        HideFlyout();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideFlyout();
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

    private void AudioSwitch_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenDevicePicker(OutputDeviceButton);
    }

    private void AudioPicker_Click(object sender, RoutedEventArgs e) => OpenDevicePicker(OutputPickerButton);

    private void OpenDevicePicker(FrameworkElement anchor)
    {
        _menuOpen = true;
        try
        {
            var devices = _viewModel.GetAudioDevices();
            if (devices.Count == 0) { _menuOpen = false; return; }

            var menu = new ContextMenu
            {
                PlacementTarget = anchor,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            };
            if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
            var itemStyle = TryFindResource("ModernTrayMenuItemStyle") as Style;
            var sepStyle = TryFindResource("ModernTraySeparatorStyle") as Style;

            foreach (var device in devices)
            {
                var check = new TextBlock { Text = device.IsDefault ? "✓" : "", FontWeight = FontWeights.Bold, FontSize = 12 };
                check.SetResourceReference(TextBlock.ForegroundProperty, "IslandGreenBrush");
                var item = new MenuItem { Header = device.Name, Icon = check };
                if (itemStyle != null) item.Style = itemStyle;
                string id = device.Id;
                item.Click += (_, _) =>
                {
                    _viewModel.SelectAudioDevice(id);
                    RefreshMasterVolume();
                    AppVolumeMixer.RefreshRows();
                };
                menu.Items.Add(item);
            }
            var sep = new Separator();
            if (sepStyle != null) sep.Style = sepStyle;
            menu.Items.Add(sep);
            var choose = new MenuItem { Header = "Choose cycle devices…" };
            if (itemStyle != null) choose.Style = itemStyle;
            choose.Click += (_, _) => { HideFlyout(); App.OpenSettings(SettingsSections.Music); };
            menu.Items.Add(choose);

            menu.Closed += (_, _) =>
            {
                _menuOpen = false;
                if (IsVisible) Activate();
            };
            menu.IsOpen = true;
        }
        catch (Exception ex)
        {
            _menuOpen = false;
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
        double step = e.Delta > 0 ? 4 : -4;
        MasterVolumeSlider.Value = Math.Clamp(MasterVolumeSlider.Value + step, 0, 100);
        e.Handled = true;
    }

    private void MasterMute_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        bool muted = await Task.Run(_viewModel.AudioService.ToggleMute);
        if (IsVisible) ShowMasterVolume((float)MasterVolumeSlider.Value, muted);
    }, "ControlCenter");

    // ---- Quick Controls & Displays drawer ------------------------------------------------------------------------------

    private void QuickDrawerToggle_Click(object sender, RoutedEventArgs e)
    {
        bool collapsing = QuickDrawerBody.Visibility == Visibility.Visible;
        QuickDrawerBody.Visibility = collapsing ? Visibility.Collapsed : Visibility.Visible;
        QuickDrawerChevron.Text = collapsing ? "▸" : "▾";
    }

    private void BuildQuickTiles()
    {
        QuickTilesGrid.Children.Clear();
        _tiles.Clear();
        AddQuickTile(Wifi, "Wi-Fi");
        AddQuickTile(Bluetooth, "Bluetooth");
        AddQuickTile(Mic, "Mic mute");
        AddQuickTile(Theme, "Dark");
        AddQuickTile(Awake, "Awake");
        AddQuickTile(MusicOff, "Music off");
    }

    private void AddQuickTile(string key, string label)
    {
        var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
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
        DockPanel.SetDock(dot, Dock.Right);
        row.Children.Add(dot);
        row.Children.Add(text);

        var btn = new Button
        {
            Style = (Style)FindResource("IslandSubCardActionButton"),
            Content = row,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(2),
            Tag = key,
            IsEnabled = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(btn, label);
        btn.Click += QuickTile_Click;
        QuickTilesGrid.Children.Add(btn);
        _tiles[key] = new QuickTile(btn, dot);
        _tileStates[key] = false;
    }

    private void SetTileState(string key, bool isOn, bool enabled)
    {
        if (!_tiles.TryGetValue(key, out var tile)) return;
        _tileStates[key] = isOn;
        tile.Button.IsEnabled = enabled;
        tile.Dot.SetResourceReference(Shape.FillProperty, isOn ? "IslandGreenBrush" : "IslandMutedInkBrush");
        tile.Button.SetResourceReference(Button.BorderBrushProperty, isOn ? "IslandSelectionBorderBrush" : "IslandSubCardBorderBrush");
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
            if (!_busyTiles.Contains(Theme)) SetTileState(Theme, isOn: !light, enabled: true);
            if (!_busyTiles.Contains(Mic))
            {
                if (mic is { } muted) SetTileState(Mic, isOn: muted, enabled: true);
                else SetTileState(Mic, isOn: false, enabled: false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
    }

    private void RefreshSleepTiles()
    {
        SetTileState(Awake, _viewModel.AwakeLeft > TimeSpan.Zero, enabled: true);
        SetTileState(MusicOff, _viewModel.MusicLeft > TimeSpan.Zero, enabled: true);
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

    private void BuildPresets()
    {
        PresetsPanel.Children.Clear();
        var presets = BrightnessPresets.Normalize(_viewModel.Settings?.BrightnessPresets);
        if (presets.Count == 0)
        {
            PresetsRow.Visibility = Visibility.Collapsed;
            return;
        }
        PresetsRow.Visibility = Visibility.Visible;
        foreach (var preset in presets)
        {
            var btn = new Button
            {
                Content = preset.Name,
                Style = (Style)FindResource("IslandChipButtonStyle"),
                Margin = new Thickness(0, 0, 5, 4),
                Tag = preset.Name,
                ToolTip = BrightnessPresets.Summary(preset),
            };
            btn.Click += Preset_Click;
            PresetsPanel.Children.Add(btn);
        }
    }

    private void Preset_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        if (sender is not Button { Tag: string name }) return;
        var preset = BrightnessPresets.Normalize(_viewModel.Settings?.BrightnessPresets).FirstOrDefault(p => p.Name == name);
        if (preset == null) return;

        foreach (var b in PresetsPanel.Children.OfType<Button>())
            b.Style = (Style)FindResource(b.Tag as string == name ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle");

        await Task.Run(() =>
        {
            try
            {
                var (builtInB, _) = BrightnessPresets.LevelFor(preset, BrightnessPresetWriter.BuiltInName);
                if (builtInB is { } b && QuickControlsService.ReadBrightness() != null)
                    QuickControlsService.SetBrightness(b);

                using var monitors = new ExternalMonitorService();
                foreach (var d in monitors.Scan())
                {
                    var (br, co) = BrightnessPresets.LevelFor(preset, d.Name);
                    if (br is { } bv) monitors.SetBrightness(d.Id, bv);
                    if (co is { } cv) monitors.SetContrast(d.Id, cv);
                }
            }
            catch (Exception ex) { AppLog.Warn("ControlCenter", ex); }
        });
    }, "ControlCenter");
}
