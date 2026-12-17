using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

/// <summary>
/// The Controls tab. While the card is loaded it owns a <see cref="QuickControlsService"/> (radio subscriptions), an
/// <see cref="ExternalMonitorService"/> (DDC/CI handles), a poll timer for the switches Windows gives no event for, and a cancellation
/// source; all end when the card unloads, and results that arrive after that, or after a newer refresh, are dropped.
/// Display sliders are written after a short pause, newest value only.
/// </summary>
public partial class QuickControlsCardView : UserControl
{
    private enum Channel { Brightness, Contrast }
    private sealed record SliderKey(string DisplayId, Channel Channel);
    private sealed record Tile(CheckBox Box, TextBlock Status);

    private const string Wifi = "wifi", Bluetooth = "bluetooth", Hotspot = "hotspot", Mic = "mic", Theme = "theme";

    private QuickControlsService? _service;
    private ExternalMonitorService? _monitors;
    private AudioEndpointService? _audio;
    private CancellationTokenSource? _cts;
    private int _radioVersion, _toggleVersion, _displayVersion;
    private bool _updating;
    private bool _writing;
    private readonly HashSet<string> _busy = [];
    private readonly Dictionary<string, Tile> _tiles = [];
    private readonly Dictionary<SliderKey, int> _pending = [];
    private readonly Dictionary<SliderKey, TextBlock> _valueTexts = [];
    private readonly Dictionary<SliderKey, Slider> _sliders = [];
    private readonly DispatcherTimer _writeTimer;
    private readonly DispatcherTimer _pollTimer;
    private bool _muted;

    public QuickControlsCardView()
    {
        InitializeComponent();
        AddTile(Wifi, "Wi-Fi", "NavWifi");
        AddTile(Bluetooth, "Bluetooth", "NavBluetooth");
        AddTile(Hotspot, "Hotspot", "NavHotspot");
        AddTile(Mic, "Mic mute", "NavMic");
        AddTile(Theme, "Dark mode", "NavTheme");
        // Dragging a slider sends the last value once it pauses, not one DDC/CI or WMI call per pixel.
        _writeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _writeTimer.Tick += (_, _) => { _writeTimer.Stop(); _ = FlushAsync(); };
        // Mic mute, the theme and the hotspot have no change event here, so they are re-read while the card is open.
        _pollTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _pollTimer.Tick += (_, _) => { if (_busy.Count == 0) _ = RefreshTogglesAsync(); };
        ShowPresets();
    }

    private void AddTile(string key, string label, string iconKey)
    {
        var box = new CheckBox
        {
            Style = (Style)FindResource("ModernToggleSwitch"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Tag = key,
            IsEnabled = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        box.Checked += Tile_Changed;
        box.Unchecked += Tile_Changed;
        var status = new TextBlock { Style = (Style)FindResource("CardCaptionText"), Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush") };
        var icon = new ContentControl { Content = FindResource(iconKey), Focusable = false, IsTabStop = false, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        text.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("CardHeadingText") });
        text.Children.Add(status);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(text, 1);
        grid.Children.Add(icon);
        grid.Children.Add(box);
        grid.Children.Add(text);

        TilesGrid.Children.Add(new Border
        {
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(10, 8, 10, 8),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Background = (System.Windows.Media.Brush)FindResource("IslandSubCardBackgroundBrush"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush"),
            Child = grid,
        });
        _tiles[key] = new Tile(box, status);
    }

    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (_service != null) return;
        _cts = new CancellationTokenSource();
        _service = new QuickControlsService();
        _monitors = new ExternalMonitorService();
        _service.RadioStateChanged += OnRadioStateChanged;
        _audio = (DataContext as MainViewModel)?.AudioService;
        if (_audio != null) _audio.MasterVolumeChanged += OnVolumeChanged;
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = _audio != null;
        _ = RefreshRadiosAsync();
        _ = RefreshTogglesAsync();
        _ = RefreshVolumeAsync();
        _ = RefreshDisplaysAsync();
        _pollTimer.Start();
    }

    private void Card_Unloaded(object sender, RoutedEventArgs e)
    {
        _writeTimer.Stop();
        _pollTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _service?.Dispose();
        _service = null;
        if (_audio != null) _audio.MasterVolumeChanged -= OnVolumeChanged;
        _audio = null;
        // The monitor handles close after any write still running (Scan, Set and Dispose share one lock).
        var monitors = _monitors;
        _monitors = null;
        if (monitors != null) _ = Task.Run(monitors.Dispose);
        _pending.Clear();
        _busy.Clear();
        _radioVersion++;
        _toggleVersion++;
        _displayVersion++;
    }

    // ---- Tiles (radios and the other switches) ----------------------------------------------------------------------------------------
    // Raised on a worker thread (also when Windows or a hardware key changes a radio).
    private void OnRadioStateChanged() => Dispatcher.BeginInvoke(new Action(() => { if (_service != null) _ = RefreshRadiosAsync(); }));

    private async Task RefreshRadiosAsync()
    {
        var service = _service;
        var cts = _cts;
        if (service == null || cts == null) return;
        int version = ++_radioVersion;
        try
        {
            var radios = await service.ReadRadiosAsync(cts.Token);
            if (version != _radioVersion || _service != service) return; // a newer refresh or the card closed
            ShowTile(Wifi, radios[QuickRadioKind.WiFi]);
            ShowTile(Bluetooth, radios[QuickRadioKind.Bluetooth]);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private async Task RefreshTogglesAsync()
    {
        var cts = _cts;
        if (cts == null) return;
        int version = ++_toggleVersion;
        try
        {
            var (mic, light, hotspot) = await Task.Run(() => (SystemTogglesService.GetMicMuted(), SystemTogglesService.GetLightTheme(), SystemTogglesService.GetHotspot()), cts.Token);
            if (version != _toggleVersion || _cts != cts) return;
            if (_busy.Contains(Mic) || _busy.Contains(Theme) || _busy.Contains(Hotspot)) return; // a change is in flight; its own refresh follows
            ShowTile(Hotspot, hotspot);
            ShowTile(Theme, isOn: !light, enabled: true, text: QuickToggleText.Theme(light));
            if (mic is { } muted) ShowTile(Mic, isOn: muted, enabled: true, text: QuickToggleText.Microphone(muted));
            else ShowTile(Mic, isOn: false, enabled: false, text: QuickControlsPolicy.RadioStatusText(QuickRadioStatus.Unavailable));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private void ShowTile(string key, QuickRadioStatus status) =>
        ShowTile(key, status == QuickRadioStatus.On, QuickControlsPolicy.CanToggle(status), QuickControlsPolicy.RadioStatusText(status));

    private void ShowTile(string key, bool isOn, bool enabled, string text)
    {
        var tile = _tiles[key];
        _updating = true;
        try
        {
            tile.Box.IsChecked = isOn;
            tile.Box.IsEnabled = enabled;
            tile.Status.Text = text;
        }
        finally { _updating = false; }
    }

    private async void Tile_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox { Tag: string key } box) return;
        var cts = _cts;
        var service = _service;
        if (cts == null || service == null) return;
        bool on = box.IsChecked == true;
        box.IsEnabled = false; // until Windows answers; the refresh below puts the real state back
        _busy.Add(key);
        try
        {
            switch (key)
            {
                case Wifi: await service.SetRadioAsync(QuickRadioKind.WiFi, on, cts.Token); break;
                case Bluetooth: await service.SetRadioAsync(QuickRadioKind.Bluetooth, on, cts.Token); break;
                case Hotspot: await SystemTogglesService.SetHotspotAsync(on); break;
                case Mic: await Task.Run(() => SystemTogglesService.SetMicMuted(on)); break;
                case Theme: await Task.Run(() => SystemTogglesService.SetLightTheme(!on)); break;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        finally { _busy.Remove(key); }
        if (_cts != cts) return;
        if (key is Wifi or Bluetooth) _ = RefreshRadiosAsync(); else _ = RefreshTogglesAsync();
    }

    // ---- Output volume ----------------------------------------------------------------------------------------------------------------
    // Raised on an audio thread, also for the change this card makes; the slider is left alone while it is being dragged.
    private void OnVolumeChanged(float percent, bool muted) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_audio != null && !VolumeSlider.IsMouseCaptureWithin) ShowVolume(percent, muted);
    }));

    private async Task RefreshVolumeAsync()
    {
        var audio = _audio;
        if (audio == null) return;
        var (level, muted) = await Task.Run(() => (audio.GetMasterVolume(), audio.IsMuted()));
        if (_audio == audio) ShowVolume(level, muted);
    }

    private void ShowVolume(float percent, bool muted)
    {
        _muted = muted;
        _updating = true;
        try { VolumeSlider.Value = percent; }
        finally { _updating = false; }
        VolumeValue.Text = muted ? "Muted" : QuickControlsPolicy.BrightnessText((int)Math.Round(percent));
        VolumeSlider.Opacity = muted ? 0.5 : 1;
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _audio == null) return;
        int value = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _audio.SetMasterVolume(value);
        VolumeValue.Text = _muted ? "Muted" : QuickControlsPolicy.BrightnessText(value);
    }

    private async void Mute_Click(object sender, RoutedEventArgs e)
    {
        var audio = _audio;
        if (audio == null) return;
        bool muted = await Task.Run(audio.ToggleMute);
        if (_audio == audio) ShowVolume((float)VolumeSlider.Value, muted);
    }

    // ---- Presets ----------------------------------------------------------------------------------------------------------------------
    private MainViewModel? Vm => DataContext as MainViewModel;

    private List<BrightnessPreset> CurrentPresets() => BrightnessPresets.Normalize(Vm?.Settings?.BrightnessPresets);

    private void ShowPresets()
    {
        PresetsPanel.Children.Clear();
        var presets = CurrentPresets();
        foreach (var preset in presets)
        {
            // The menu styles live in the dock window, which the card tests and harnesses do not have.
            var menu = new ContextMenu();
            if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
            foreach (var (header, handler) in new (string, RoutedEventHandler)[] { ("Save current levels here", PresetSave_Click), ("Rename…", PresetRename_Click), ("Delete", PresetDelete_Click) })
            {
                var item = new MenuItem { Header = header, Tag = preset.Name };
                if (TryFindResource("ModernTrayMenuItemStyle") is Style itemStyle) item.Style = itemStyle;
                item.Click += handler;
                menu.Items.Add(item);
            }
            var button = new Button
            {
                Content = preset.Name,
                Style = (Style)FindResource("IslandSubCardActionButton"),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Tag = preset.Name,
                ToolTip = $"{BrightnessPresets.Summary(preset)} on every display. Right-click to save the current levels here, rename or delete.",
                ContextMenu = menu,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{preset.Name} brightness preset");
            button.Click += Preset_Click;
            PresetsPanel.Children.Add(button);
        }
        if (presets.Count < BrightnessPresets.MaxCount)
        {
            var add = new Button
            {
                Content = "+",
                Style = (Style)FindResource("IslandSubCardActionButton"),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 6, 4),
                ToolTip = "Save the current levels as a new preset",
            };
            System.Windows.Automation.AutomationProperties.SetName(add, "Add brightness preset");
            add.Click += PresetAdd_Click;
            PresetsPanel.Children.Add(add);
        }
    }

    /// <summary>Asks for a short name in a small popup under <paramref name="anchor"/>; Enter accepts, Escape or a click elsewhere cancels.</summary>
    private void PromptName(FrameworkElement anchor, string initial, Action<string> accept)
    {
        var box = new System.Windows.Controls.TextBox { Text = initial, MaxLength = BrightnessPresets.MaxNameLength, MinWidth = 120, Margin = new Thickness(6) };
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = anchor,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("IslandSubCardBackgroundBrush"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("IslandSubCardBorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = box,
            },
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Preset name");
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                popup.IsOpen = false;
                if (!string.IsNullOrWhiteSpace(box.Text)) accept(box.Text.Trim());
            }
            else if (e.Key == System.Windows.Input.Key.Escape) popup.IsOpen = false;
        };
        popup.IsOpen = true;
        box.Focus();
        box.SelectAll();
    }

    private void SavePresets(List<BrightnessPreset> list)
    {
        Vm?.UpdateSettings(s => s.BrightnessPresets = list);
        ShowPresets();
    }

    private (int Brightness, int? Contrast)? CurrentLevels()
    {
        // The first display stands for all of them.
        var first = _sliders.Keys.FirstOrDefault(k => k.Channel == Channel.Brightness);
        if (first == null) return null;
        int? contrast = _sliders.TryGetValue(new SliderKey(first.DisplayId, Channel.Contrast), out var c) ? QuickControlsPolicy.ClampBrightness(c.Value) : null;
        return (QuickControlsPolicy.ClampBrightness(_sliders[first].Value), contrast);
    }

    private void PresetAdd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement anchor || CurrentLevels() is not { } levels) return;
        PromptName(anchor, "", name =>
        {
            var list = CurrentPresets();
            if (list.Count >= BrightnessPresets.MaxCount || list.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return;
            list.Add(new BrightnessPreset { Name = name, Brightness = levels.Brightness, Contrast = levels.Contrast });
            SavePresets(list);
        });
    }

    private FrameworkElement? PresetButton(string name) =>
        PresetsPanel.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == name);

    private void PresetRename_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name } || PresetButton(name) is not { } anchor) return;
        PromptName(anchor, name, newName =>
        {
            var list = CurrentPresets();
            var target = list.FirstOrDefault(p => p.Name == name);
            if (target == null || list.Any(p => p != target && string.Equals(p.Name, newName, StringComparison.OrdinalIgnoreCase))) return;
            target.Name = newName;
            SavePresets(list);
        });
    }

    private void PresetDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name }) return;
        var list = CurrentPresets();
        list.RemoveAll(p => p.Name == name);
        SavePresets(list); // an empty list loads as the defaults again
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name }) return;
        var preset = CurrentPresets().FirstOrDefault(p => p.Name == name);
        if (preset == null) return;
        // The sliders carry the change; their handler queues the writes like a drag would.
        foreach (var (key, slider) in _sliders)
        {
            if (key.Channel == Channel.Brightness) slider.Value = preset.Brightness;
            else if (preset.Contrast is { } contrast) slider.Value = contrast;
        }
    }

    private void PresetSave_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name } || CurrentLevels() is not { } levels) return;
        var list = CurrentPresets();
        var target = list.FirstOrDefault(p => p.Name == name);
        if (target == null) return;
        target.Brightness = levels.Brightness;
        target.Contrast = levels.Contrast;
        SavePresets(list);
    }
    // ---- Displays ---------------------------------------------------------------------------------------------------------------------
    private async Task RefreshDisplaysAsync()
    {
        var monitors = _monitors;
        var cts = _cts;
        if (monitors == null || cts == null) return;
        int version = ++_displayVersion;
        try
        {
            var displays = await Task.Run(() =>
            {
                var list = new List<DisplayControlInfo>();
                if (QuickControlsService.ReadBrightness() is { } builtIn)
                    list.Add(new DisplayControlInfo(DisplayControlInfo.BuiltInId, "Built-in display", true, builtIn, null));
                list.AddRange(monitors.Scan());
                return list;
            }, cts.Token);
            if (version != _displayVersion || _monitors != monitors) return;
            var inputBoxes = ShowDisplays(displays);
            // The input lists come from each monitor's capabilities string, which is slow: the sliders are usable meanwhile.
            foreach (var (display, combo) in inputBoxes)
                _ = LoadInputOptionsAsync(monitors, version, display, combo);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private async Task LoadInputOptionsAsync(ExternalMonitorService monitors, int version, DisplayControlInfo display, ComboBox combo)
    {
        try
        {
            var options = await Task.Run(() => monitors.GetInputOptions(display.Id, display.InputSource));
            if (version != _displayVersion || _monitors != monitors) return;
            _updating = true;
            try
            {
                combo.ItemsSource = options;
                combo.SelectedItem = options.FirstOrDefault(o => o.Value == display.InputSource);
                combo.IsEnabled = true;
            }
            finally { _updating = false; }
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private List<(DisplayControlInfo Display, ComboBox Combo)> ShowDisplays(IReadOnlyList<DisplayControlInfo> displays)
    {
        var inputBoxes = new List<(DisplayControlInfo, ComboBox)>();
        _updating = true;
        try
        {
            DisplaysPanel.Children.Clear();
            _valueTexts.Clear();
            _sliders.Clear();
            foreach (var d in displays)
            {
                var block = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                block.Children.Add(new TextBlock
                {
                    Text = d.Name,
                    Style = (Style)FindResource("CardCaptionText"),
                    Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                if (d.Brightness is { } b) block.Children.Add(MakeRow(d, Channel.Brightness, "Brightness", b));
                if (d.Contrast is { } c) block.Children.Add(MakeRow(d, Channel.Contrast, "Contrast", c));
                if (d.InputSource is { } input)
                {
                    var combo = MakeInputRow(block, d, input);
                    inputBoxes.Add((d, combo));
                }
                DisplaysPanel.Children.Add(block);
            }
            DisplaysHint.Text = QuickControlsPolicy.DisplaysHint(displays.Count);
        }
        finally { _updating = false; }
        return inputBoxes;
    }

    private ComboBox MakeInputRow(StackPanel block, DisplayControlInfo display, uint current)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = new TextBlock
        {
            Text = "Input",
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
        };
        var combo = new ComboBox
        {
            Style = (Style)FindResource("ModernDarkComboBox"),
            DisplayMemberPath = nameof(DdcInputOption.Name),
            Tag = display.Id,
            IsEnabled = false, // until the monitor's list arrives
            // The current input shows at once; the full list replaces it when it arrives.
            ItemsSource = new[] { new DdcInputOption(current, DdcInputs.Name(current)) },
            SelectedIndex = 0,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            MinWidth = 130,
        };
        System.Windows.Automation.AutomationProperties.SetName(combo, $"{display.Name} input");
        combo.SelectionChanged += Input_Changed;
        Grid.SetColumn(combo, 1);
        row.Children.Add(label);
        row.Children.Add(combo);
        block.Children.Add(row);
        return combo;
    }

    private async void Input_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || sender is not ComboBox { Tag: string id, SelectedItem: DdcInputOption option } combo) return;
        var monitors = _monitors;
        if (monitors == null) return;
        // The monitor may go dark when the new input has no signal; the change is the user's own choice.
        bool ok = await Task.Run(() => monitors.SetInput(id, option.Value));
        if (!ok && _monitors == monitors) combo.ToolTip = "The monitor did not accept this input.";
    }

    private Grid MakeRow(DisplayControlInfo display, Channel channel, string label, int percent)
    {
        var key = new SliderKey(display.Id, channel);
        var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

        var name = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (System.Windows.Media.Brush)FindResource("IslandMutedInkBrush"),
        };
        var slider = new Slider
        {
            Minimum = 0, Maximum = 100, SmallChange = 5, LargeChange = 10, Value = percent,
            Style = (Style)FindResource("ModernDarkSlider"),
            Tag = key,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, $"{display.Name} {label}");
        var value = new TextBlock
        {
            Text = QuickControlsPolicy.BrightnessText(percent),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)FindResource("CardCaptionText"),
            Foreground = (System.Windows.Media.Brush)FindResource("IslandSecondaryInkBrush"),
        };
        slider.ValueChanged += Display_Changed;
        _valueTexts[key] = value;
        _sliders[key] = slider;
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(name);
        row.Children.Add(slider);
        row.Children.Add(value);
        return row;
    }

    private void Display_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _service == null || sender is not Slider { Tag: SliderKey key }) return;
        int value = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _pending[key] = value;
        if (_valueTexts.TryGetValue(key, out var text)) text.Text = QuickControlsPolicy.BrightnessText(value);
        _writeTimer.Stop();
        _writeTimer.Start();
    }

    private async Task FlushAsync()
    {
        if (_writing) { _writeTimer.Start(); return; } // one write batch at a time; the newest values go next
        var monitors = _monitors;
        if (monitors == null || _pending.Count == 0) return;
        var batch = _pending.ToList();
        _pending.Clear();
        _writing = true;
        try
        {
            await Task.Run(() =>
            {
                foreach (var (key, value) in batch)
                {
                    if (key.DisplayId == DisplayControlInfo.BuiltInId) QuickControlsService.SetBrightness(value);
                    else if (key.Channel == Channel.Brightness) monitors.SetBrightness(key.DisplayId, value);
                    else monitors.SetContrast(key.DisplayId, value);
                }
            });
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        finally { _writing = false; }
        if (_pending.Count > 0 && _monitors != null) _writeTimer.Start();
    }
}
