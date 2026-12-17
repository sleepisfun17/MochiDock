using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

/// <summary>
/// The Controls tab. While the card is loaded it owns a <see cref="QuickControlsService"/> (radio subscriptions), an
/// <see cref="ExternalMonitorService"/> (DDC/CI handles) and a cancellation source; all end when the card unloads, and results that
/// arrive after that, or after a newer refresh, are dropped. Display sliders are written after a short pause, newest value only.
/// </summary>
public partial class QuickControlsCardView : UserControl
{
    private enum Channel { Brightness, Contrast }
    private sealed record SliderKey(string DisplayId, Channel Channel);

    private QuickControlsService? _service;
    private ExternalMonitorService? _monitors;
    private CancellationTokenSource? _cts;
    private int _radioVersion, _displayVersion;
    private bool _updating;
    private bool _writing;
    private readonly Dictionary<SliderKey, int> _pending = [];
    private readonly Dictionary<SliderKey, System.Windows.Controls.TextBlock> _valueTexts = [];
    private readonly DispatcherTimer _writeTimer;

    public QuickControlsCardView()
    {
        InitializeComponent();
        // Dragging a slider sends the last value once it pauses, not one DDC/CI or WMI call per pixel.
        _writeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _writeTimer.Tick += (_, _) => { _writeTimer.Stop(); _ = FlushAsync(); };
    }

    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (_service != null) return;
        _cts = new CancellationTokenSource();
        _service = new QuickControlsService();
        _monitors = new ExternalMonitorService();
        _service.RadioStateChanged += OnRadioStateChanged;
        _ = RefreshRadiosAsync();
        _ = RefreshDisplaysAsync();
    }

    private void Card_Unloaded(object sender, RoutedEventArgs e)
    {
        _writeTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _service?.Dispose();
        _service = null;
        // The monitor handles close after any write still running (Scan, Set and Dispose share one lock).
        var monitors = _monitors;
        _monitors = null;
        if (monitors != null) _ = Task.Run(monitors.Dispose);
        _pending.Clear();
        _radioVersion++;
        _displayVersion++;
    }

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
            ShowRadio(WifiSwitch, WifiStatus, radios[QuickRadioKind.WiFi]);
            ShowRadio(BluetoothSwitch, BluetoothStatus, radios[QuickRadioKind.Bluetooth]);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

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
            ShowDisplays(displays);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private void ShowRadio(CheckBox box, TextBlock text, QuickRadioStatus status)
    {
        _updating = true;
        try
        {
            box.IsChecked = status == QuickRadioStatus.On;
            box.IsEnabled = QuickControlsPolicy.CanToggle(status);
            text.Text = QuickControlsPolicy.RadioStatusText(status);
        }
        finally { _updating = false; }
    }

    private void ShowDisplays(IReadOnlyList<DisplayControlInfo> displays)
    {
        _updating = true;
        try
        {
            DisplaysPanel.Children.Clear();
            _valueTexts.Clear();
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
                DisplaysPanel.Children.Add(block);
            }
            DisplaysHint.Text = QuickControlsPolicy.DisplaysHint(displays.Count);
        }
        finally { _updating = false; }
    }

    private Grid MakeRow(DisplayControlInfo display, Channel channel, string label, int percent)
    {
        var key = new SliderKey(display.Id, channel);
        var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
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
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(name);
        row.Children.Add(slider);
        row.Children.Add(value);
        return row;
    }

    private async void Radio_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox box) return;
        var service = _service;
        var cts = _cts;
        if (service == null || cts == null) return;
        var kind = box.Tag as string == "Bluetooth" ? QuickRadioKind.Bluetooth : QuickRadioKind.WiFi;
        bool on = box.IsChecked == true;
        box.IsEnabled = false; // until Windows answers; RefreshRadiosAsync puts the real state back
        try { await service.SetRadioAsync(kind, on, cts.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        if (_service == service) _ = RefreshRadiosAsync();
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
