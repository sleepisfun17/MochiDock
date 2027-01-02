using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;
using CheckBox = System.Windows.Controls.CheckBox;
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
    private sealed record Tile(CheckBox Box, TextBlock Status, Border Card);

    private const string Wifi = "wifi", Bluetooth = "bluetooth", Hotspot = "hotspot", Mic = "mic", Theme = "theme", Awake = "awake", MusicOff = "musicoff";

    private QuickControlsService? _service;
    private ExternalMonitorService? _monitors;
    private AudioEndpointService? _audio;
    private CancellationTokenSource? _cts;
    private int _radioVersion, _toggleVersion, _displayVersion;
    private bool _updating;
    private bool _writing;
    private readonly DisplayWriteQueue _writes = new("QuickControls");
    private readonly HashSet<string> _busy = [];
    private readonly Dictionary<string, Tile> _tiles = [];
    private readonly Dictionary<SliderKey, int> _pending = [];
    private readonly Dictionary<SliderKey, TextBlock> _valueTexts = [];
    private readonly Dictionary<SliderKey, Slider> _sliders = [];
    private readonly Dictionary<string, string> _displayNames = [];
    private readonly List<string> _displayOrder = [];
    private readonly DispatcherTimer _savedMarkTimer;
    private string? _justSaved;
    private int _pollTicks;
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
        AddTile(Awake, "Keep awake", "NavMonitor");
        AddTile(MusicOff, "Music off", "NavMusic");
        ShowSleepTimers();
        // Dragging a slider sends the last value once it pauses, not one DDC/CI or WMI call per pixel.
        _writeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _writeTimer.Tick += (_, _) => { _writeTimer.Stop(); _ = FlushAsync(); ShowPresets(); };
        // Mic mute, the theme and the hotspot have no change event here, so they are re-read while the card is open.
        _pollTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        _pollTimer.Tick += (_, _) => { ShowSleepTimers(); if (_busy.Count == 0) _ = RefreshTogglesAsync(); if (++_pollTicks % 3 == 0) _ = RefreshLevelsAsync(); };
        _savedMarkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _savedMarkTimer.Tick += (_, _) => { _savedMarkTimer.Stop(); _justSaved = null; ShowPresets(); };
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
        var status = new TextBlock { Style = (Style)FindResource("CardCaptionText"), TextTrimming = TextTrimming.CharacterEllipsis };
        status.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
        var icon = new ContentControl { Content = FindResource(iconKey), Focusable = false, IsTabStop = false, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var title = new TextBlock { Text = label, Style = (Style)FindResource("CardBodyText"), TextTrimming = TextTrimming.CharacterEllipsis };
        title.SetResourceReference(TextBlock.FontWeightProperty, "IslandPrimaryReadingWeight");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 2, 0, 0) };
        text.Children.Add(title);
        text.Children.Add(status);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(text, 1);
        grid.Children.Add(icon);
        grid.Children.Add(box);
        grid.Children.Add(text);

        var card = new Border
        {
            Margin = new Thickness(0, 0, 6, 5),
            Padding = new Thickness(9, 6, 9, 6),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
        card.SetResourceReference(Border.BackgroundProperty, "IslandSubCardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "IslandSubCardBorderBrush");
        TilesGrid.Children.Add(card);
        _tiles[key] = new Tile(box, status, card);
    }

    private MainViewModel? _model;

    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (_service != null) return;
        ShowPresets(); // here, not in the constructor: the dock's menu styles and the settings are only reachable once the card is in the window
        _cts = new CancellationTokenSource();
        _service = new QuickControlsService();
        _monitors = new ExternalMonitorService();
        _service.RadioStateChanged += OnRadioStateChanged;
        _audio = (DataContext as MainViewModel)?.AudioService;
        if (_audio != null)
        {
            _audio.MasterVolumeChanged += OnVolumeChanged;
            _audio.DefaultPlaybackDeviceChanged += OnDefaultAudioDeviceChanged;
        }
        _model = DataContext as MainViewModel;
        if (_model != null)
        {
            _model.MicMuteChanged += OnMicMuteChanged;
            _model.SleepTimersChanged += ShowSleepTimers;
            _model.Scenes.Applied += OnSceneApplied;
            _model.RefreshAudioDeviceName();
        }
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = AudioOutputButton.IsEnabled = _audio != null;
        // Here, not in the constructor, for the dock's menu styles.
        SetLengths(Awake, SleepTimers.AwakeChoices, length => _model?.KeepAwake(length));
        SetLengths(MusicOff, SleepTimers.MusicChoices, length => _model?.PauseMusicIn(length));
        ShowSleepTimers();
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
        _savedMarkTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _service?.Dispose();
        _service = null;
        if (_audio != null)
        {
            _audio.MasterVolumeChanged -= OnVolumeChanged;
            _audio.DefaultPlaybackDeviceChanged -= OnDefaultAudioDeviceChanged;
        }
        _audio = null;
        if (_model != null) { _model.MicMuteChanged -= OnMicMuteChanged; _model.SleepTimersChanged -= ShowSleepTimers; _model.Scenes.Applied -= OnSceneApplied; }
        _model = null;
        // Levels changed just before closing are still written; the monitor handles close after that.
        var monitors = _monitors;
        _monitors = null;
        if (monitors != null)
        {
            var last = _pending.ToList();
            _ = _writes.Enqueue(() =>
            {
                try { WriteLevels(monitors, last); }
                finally { monitors.Dispose(); }
            });
        }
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

    private void OnMicMuteChanged() => _ = RefreshTogglesAsync();

    // A scene can have set the displays without this card.
    private void OnSceneApplied(DeskSceneResult _) => UiAsync.Fire(RefreshLevelsAsync, "QuickControls");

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
            tile.Status.ToolTip = text.Length > 15 ? text : null;   // "Blocked by Windows" is cut
        }
        finally { _updating = false; }
    }

    private void Tile_Changed(object sender, RoutedEventArgs e) => MochiDock.Services.UiAsync.Fire(async () =>
    {
        if (_updating || sender is not CheckBox { Tag: string key } box) return;
        if (key is Awake or MusicOff) { SwitchSleepTimer(key, box.IsChecked == true); return; }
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
    }, "QuickControls");

    // ---- Keep awake and music off (the view model keeps the time) --------------------------------------------------------------------
    private void SwitchSleepTimer(string key, bool on)
    {
        if (key == Awake) Vm?.KeepAwake(on ? SleepTimers.DefaultAwake : TimeSpan.Zero);
        else Vm?.PauseMusicIn(on ? SleepTimers.DefaultMusic : TimeSpan.Zero);
        ShowSleepTimers();
    }

    private void ShowSleepTimers()
    {
        Show(Awake, Vm?.AwakeLeft);
        Show(MusicOff, Vm?.MusicLeft);
        void Show(string key, TimeSpan? left) => ShowTile(key, left > TimeSpan.Zero, enabled: Vm != null, left > TimeSpan.Zero ? SleepTimers.LeftText(left.Value) : "Off");
    }

    private void SetLengths(string key, IReadOnlyList<int> minutes, Action<TimeSpan> start)
    {
        var menu = new ContextMenu();
        if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
        foreach (int length in minutes)
        {
            var item = new MenuItem { Header = SleepTimers.LengthText(length) };
            if (TryFindResource("ModernTrayMenuItemStyle") is Style itemStyle) item.Style = itemStyle;
            item.Click += (_, _) => start(TimeSpan.FromMinutes(length));
            menu.Items.Add(item);
        }
        _tiles[key].Card.ContextMenu = menu;
        _tiles[key].Card.ToolTip = key == Awake
            ? $"Keeps the PC and its display on for {SleepTimers.LengthText((int)SleepTimers.DefaultAwake.TotalMinutes)}. Right-click for another length."
            : $"Pauses what is playing in {SleepTimers.LengthText((int)SleepTimers.DefaultMusic.TotalMinutes)}. Right-click for another length.";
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
        MochiDock.Controls.SpeakerMuteButton.Show(MuteButton, muted);
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _audio == null) return;
        int value = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _audio.SetMasterVolume(value);
        VolumeValue.Text = _muted ? "Muted" : QuickControlsPolicy.BrightnessText(value);
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => UiAsync.Fire(async () =>
    {
        var audio = _audio;
        if (audio == null) return;
        bool muted = await Task.Run(audio.ToggleMute);
        if (_audio == audio) ShowVolume((float)VolumeSlider.Value, muted);
    }, "QuickControls");

    private void VolumeSlider_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (_audio == null) return;
        double step = Vm?.VolumeScrollStep ?? AudioMixer.DefaultVolumeScrollStep;
        double delta = e.Delta > 0 ? step : -step;
        VolumeSlider.Value = Math.Clamp(VolumeSlider.Value + delta, 0, 100);
        e.Handled = true;
    }

    private void OnDefaultAudioDeviceChanged(float _, bool __) => Dispatcher.BeginInvoke(new Action(() =>
    {
        _model?.RefreshAudioDeviceName();
        if (AppVolumeMixer.Visibility == Visibility.Visible) AppVolumeMixer.RefreshRows();
    }));

    private void AudioSwitch_Click(object sender, RoutedEventArgs e)
    {
        Vm?.SwitchNextAudioDevice();
        if (AppVolumeMixer.Visibility == Visibility.Visible) AppVolumeMixer.RefreshRows();
    }

    private void AudioPicker_Requested(object? sender, FrameworkElement anchor)
    {
        if (Vm is not { } vm) return;
        Controls.AudioDevicePickerMenu.Show(anchor, vm, System.Windows.Controls.Primitives.PlacementMode.Top,
            () => { if (AppVolumeMixer.Visibility == Visibility.Visible) AppVolumeMixer.RefreshRows(); });
    }

    private void RightPaneTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string tab }) return;
        bool showMixer = string.Equals(tab, "mixer", StringComparison.Ordinal);
        DisplaysContainer.Visibility = showMixer ? Visibility.Collapsed : Visibility.Visible;
        AppVolumeMixer.Visibility = showMixer ? Visibility.Visible : Visibility.Collapsed;
        DisplaysTabButton.Style = (Style)FindResource(showMixer ? "IslandChipButtonStyle" : "IslandChipDoneButtonStyle");
        AppVolumeTabButton.Style = (Style)FindResource(showMixer ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle");
        if (showMixer) AppVolumeMixer.RefreshRows();
    }

    // ---- Presets ----------------------------------------------------------------------------------------------------------------------
    private MainViewModel? Vm => DataContext as MainViewModel;

    private List<BrightnessPreset> CurrentPresets() => BrightnessPresets.Normalize(Vm?.Settings?.BrightnessPresets);

    /// <summary>The levels now on the sliders, one entry per display in screen order.</summary>
    private List<(string Name, int Brightness, int? Contrast)> CurrentLevels()
    {
        var levels = new List<(string, int, int?)>();
        foreach (var id in _displayOrder)
        {
            if (!_sliders.TryGetValue(new SliderKey(id, Channel.Brightness), out var brightness)) continue;
            int? contrast = _sliders.TryGetValue(new SliderKey(id, Channel.Contrast), out var c) ? QuickControlsPolicy.ClampBrightness(c.Value) : null;
            levels.Add((_displayNames[id], QuickControlsPolicy.ClampBrightness(brightness.Value), contrast));
        }
        return levels;
    }

    private void ShowPresets()
    {
        PresetsPanel.Children.Clear();
        var presets = CurrentPresets();
        var levels = CurrentLevels();
        foreach (var preset in presets)
        {
            bool saved = preset.Name == _justSaved;
            bool active = BrightnessPresets.Matches(preset, levels);
            // The dock's menu styles live in the dock window, which the card tests and harnesses do not have.
            var menu = new ContextMenu();
            if (TryFindResource("ModernTrayMenuStyle") is Style menuStyle) menu.Style = menuStyle;
            foreach (var (header, handler) in new (string, RoutedEventHandler)[] { ("Save current levels here", PresetSave_Click), ("Rename…", PresetRename_Click), ("Delete", PresetDelete_Click) })
            {
                var item = new MenuItem { Header = header, Tag = preset.Name, IsEnabled = handler != (RoutedEventHandler)PresetDelete_Click || presets.Count > 1 };
                if (TryFindResource("ModernTrayMenuItemStyle") is Style itemStyle) item.Style = itemStyle;
                item.Click += handler;
                menu.Items.Add(item);
            }
            var button = new Button
            {
                Content = saved ? "✓ " + preset.Name : preset.Name,
                Style = (Style)FindResource(active || saved ? "IslandChipDoneButtonStyle" : "IslandChipButtonStyle"),
                Margin = new Thickness(0, 0, 6, 4),
                Tag = preset.Name,
                ToolTip = BrightnessPresets.Summary(preset) + ". Right-click to save the current levels here, rename or delete.",
                ContextMenu = menu,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{preset.Name} brightness preset" + (active ? ", active" : ""));
            button.Click += Preset_Click;
            PresetsPanel.Children.Add(button);
        }
        if (presets.Count < BrightnessPresets.MaxCount)
        {
            var add = new Button
            {
                Content = "+",
                Style = (Style)FindResource("IslandChipButtonStyle"),
                Margin = new Thickness(0, 0, 6, 4),
                ToolTip = "Save the current levels as a new preset",
            };
            System.Windows.Automation.AutomationProperties.SetName(add, "Add brightness preset");
            add.Click += PresetAdd_Click;
            PresetsPanel.Children.Add(add);
        }
    }

    private static void PromptName(FrameworkElement anchor, string initial, Action<string> accept) =>
        NamePrompt.Show(anchor, "Preset name", initial, BrightnessPresets.MaxNameLength, name => { if (name.Length > 0) accept(name); });

    private bool SavePresets(List<BrightnessPreset> list)
    {
        if (Vm is not { } vm) { AppLog.Warn("QuickControls", "Brightness presets were not saved: the card has no view model."); return false; }
        vm.UpdateSettings(s => s.BrightnessPresets = list);
        ShowPresets();
        return true;
    }

    /// <summary>Marks a preset with a check for a moment so a save is visible.</summary>
    private void MarkSaved(string name)
    {
        _justSaved = name;
        ShowPresets();
        _savedMarkTimer.Stop();
        _savedMarkTimer.Start();
    }

    private void PresetAdd_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement anchor) return;
        var levels = CurrentLevels();
        if (levels.Count == 0) return;
        PromptName(anchor, "", name =>
        {
            var list = CurrentPresets();
            if (list.Count >= BrightnessPresets.MaxCount || list.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) return;
            var preset = new BrightnessPreset { Name = name };
            BrightnessPresets.Record(preset, levels);
            list.Add(preset);
            if (SavePresets(list)) MarkSaved(preset.Name);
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
            if (SavePresets(list)) MarkSaved(newName);
        });
    }

    private void PresetDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name }) return;
        var list = CurrentPresets();
        if (list.Count <= 1) return; // the last preset stays, so the defaults never come back unasked
        list.RemoveAll(p => p.Name == name);
        SavePresets(list);
    }

    private void PresetSave_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string name }) return;
        var levels = CurrentLevels();
        var list = CurrentPresets();
        var target = list.FirstOrDefault(p => p.Name == name);
        if (target == null || levels.Count == 0) { AppLog.Warn("QuickControls", $"Preset '{name}' was not saved (found: {target != null}, displays: {levels.Count})."); return; }
        BrightnessPresets.Record(target, levels);
        if (SavePresets(list)) MarkSaved(name);
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name }) return;
        var preset = CurrentPresets().FirstOrDefault(p => p.Name == name);
        if (preset == null) { AppLog.Warn("QuickControls", $"Preset '{name}' was not found."); return; }
        // Every slider is set and its write is queued even when it already shows the value, so a preset always reaches the monitor.
        _updating = true;
        try
        {
            foreach (var (key, slider) in _sliders)
            {
                var (brightness, contrast) = BrightnessPresets.LevelFor(preset, _displayNames[key.DisplayId]);
                int? level = key.Channel == Channel.Brightness ? brightness : contrast;
                if (level is not { } value) continue;
                slider.Value = value;
                _pending[key] = value;
                if (_valueTexts.TryGetValue(key, out var text)) text.Text = QuickControlsPolicy.BrightnessText(value);
            }
        }
        finally { _updating = false; }
        _writeTimer.Stop();
        _writeTimer.Start();
        ShowPresets();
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
            await _writes.Idle;   // a level from just before this opened is on the monitor before it is read
            if (version != _displayVersion || _monitors != monitors) return;
            var displays = await Task.Run(() =>
            {
                var list = new List<DisplayControlInfo>();
                if (QuickControlsService.ReadBrightness() is { } builtIn)
                    list.Add(new DisplayControlInfo(DisplayControlInfo.BuiltInId, BrightnessPresetWriter.BuiltInName, true, builtIn, null));
                list.AddRange(monitors.Scan());
                return list;
            }, cts.Token);
            if (version != _displayVersion || _monitors != monitors) return;
            ShowDisplays(displays);
            ShowPresets();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    /// <summary>
    /// Re-reads the monitors' levels now and then, so a change made with a monitor's own buttons shows here. Skipped while a write is
    /// queued or running or a slider is being dragged, and a result that arrives after the card changed is dropped.
    /// </summary>
    private async Task RefreshLevelsAsync()
    {
        var monitors = _monitors;
        var cts = _cts;
        if (monitors == null || cts == null || _displayOrder.Count == 0) return;
        if (_pending.Count > 0 || _writing || _writeTimer.IsEnabled || _sliders.Values.Any(s => s.IsMouseCaptureWithin)) return;
        int version = _displayVersion;
        bool hasBuiltIn = _displayOrder.Contains(DisplayControlInfo.BuiltInId);
        try
        {
            var read = await Task.Run(() =>
            {
                var levels = new Dictionary<string, (int? Brightness, int? Contrast)>(monitors.ReadLevels());
                if (hasBuiltIn && QuickControlsService.ReadBrightness() is { } builtIn) levels[DisplayControlInfo.BuiltInId] = (builtIn, null);
                return levels;
            }, cts.Token);
            if (version != _displayVersion || _monitors != monitors || _pending.Count > 0 || _writing || _writeTimer.IsEnabled) return;
            _updating = true;
            try
            {
                foreach (var (key, slider) in _sliders)
                {
                    if (!read.TryGetValue(key.DisplayId, out var level)) continue;
                    int? value = key.Channel == Channel.Brightness ? level.Brightness : level.Contrast;
                    if (value is not { } v || Math.Abs(slider.Value - v) < 1) continue;
                    slider.Value = v;
                    if (_valueTexts.TryGetValue(key, out var text)) text.Text = QuickControlsPolicy.BrightnessText(v);
                }
            }
            finally { _updating = false; }
            ShowPresets();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }
    private void ShowDisplays(IReadOnlyList<DisplayControlInfo> displays)
    {
        _updating = true;
        try
        {
            DisplaysPanel.Children.Clear();
            _valueTexts.Clear();
            _sliders.Clear();
            _displayNames.Clear();
            _displayOrder.Clear();
            for (int i = 0; i < displays.Count; i++)
            {
                var d = displays[i];
                _displayNames[d.Id] = d.Name;
                _displayOrder.Add(d.Id);
                var block = new StackPanel { Margin = i < displays.Count - 1 ? new Thickness(0, 0, 0, 8) : new Thickness(0) };
                var heading = new TextBlock
                {
                    Text = d.Name,
                    Style = (Style)FindResource("CardBodyText"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                heading.SetResourceReference(TextBlock.FontWeightProperty, "IslandPrimaryReadingWeight");
                block.Children.Add(heading);
                if (d.Brightness is { } b) block.Children.Add(MakeRow(d, Channel.Brightness, "Brightness", b));
                if (d.Contrast is { } c) block.Children.Add(MakeRow(d, Channel.Contrast, "Contrast", c));
                DisplaysPanel.Children.Add(block);
            }
            DisplaysHint.Text = QuickControlsPolicy.DisplaysHint(displays.Count);
            DisplaysHint.Visibility = string.IsNullOrEmpty(DisplaysHint.Text) ? Visibility.Collapsed : Visibility.Visible;
        }
        finally { _updating = false; }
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
        };
        name.SetResourceReference(TextBlock.ForegroundProperty, "IslandMutedInkBrush");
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
        };
        value.SetResourceReference(TextBlock.ForegroundProperty, "IslandSecondaryInkBrush");
        System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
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
            await _writes.Enqueue(() => WriteLevels(monitors, batch));
        }
        finally { _writing = false; }
        if (_pending.Count > 0 && _monitors != null) _writeTimer.Start();
    }

    private static void WriteLevels(ExternalMonitorService monitors, List<KeyValuePair<SliderKey, int>> levels)
    {
        foreach (var (key, value) in levels)
        {
            if (key.DisplayId == DisplayControlInfo.BuiltInId) QuickControlsService.SetBrightness(value);
            else if (key.Channel == Channel.Brightness) monitors.SetBrightness(key.DisplayId, value);
            else monitors.SetContrast(key.DisplayId, value);
        }
    }
}
