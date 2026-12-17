using System.Windows;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using UserControl = System.Windows.Controls.UserControl;

namespace MochiDock.Views.Cards;

/// <summary>
/// The Controls tab. While the card is loaded it owns one <see cref="QuickControlsService"/> (radio subscriptions) and a cancellation
/// source; both end when the card unloads, and results that arrive after that, or after a newer refresh, are dropped.
/// </summary>
public partial class QuickControlsCardView : UserControl
{
    private QuickControlsService? _service;
    private CancellationTokenSource? _cts;
    private int _refreshVersion;
    private bool _updating;
    private int? _pendingBrightness;
    private bool _brightnessWriting;
    private readonly DispatcherTimer _brightnessTimer;

    public QuickControlsCardView()
    {
        InitializeComponent();
        // Writes are coalesced: dragging the slider sends the last value once it pauses, not one WMI call per pixel.
        _brightnessTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _brightnessTimer.Tick += (_, _) => { _brightnessTimer.Stop(); _ = FlushBrightnessAsync(); };
    }

    private void Card_Loaded(object sender, RoutedEventArgs e)
    {
        if (_service != null) return;
        _cts = new CancellationTokenSource();
        _service = new QuickControlsService();
        _service.RadioStateChanged += OnRadioStateChanged;
        _ = RefreshAsync();
    }

    private void Card_Unloaded(object sender, RoutedEventArgs e)
    {
        _brightnessTimer.Stop();
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _service?.Dispose();
        _service = null;
        _refreshVersion++;
    }

    // Raised on a worker thread (also when Windows or a hardware key changes a radio).
    private void OnRadioStateChanged() => Dispatcher.BeginInvoke(new Action(() => { if (_service != null) _ = RefreshAsync(); }));

    private async Task RefreshAsync()
    {
        var service = _service;
        var cts = _cts;
        if (service == null || cts == null) return;
        int version = ++_refreshVersion;
        try
        {
            var radios = await service.ReadRadiosAsync(cts.Token);
            int? brightness = await Task.Run(QuickControlsService.ReadBrightness, cts.Token);
            if (version != _refreshVersion || _service != service) return; // a newer refresh or the card closed
            ShowRadio(WifiSwitch, WifiStatus, radios[QuickRadioKind.WiFi]);
            ShowRadio(BluetoothSwitch, BluetoothStatus, radios[QuickRadioKind.Bluetooth]);
            ShowBrightness(brightness);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
    }

    private void ShowRadio(CheckBox box, System.Windows.Controls.TextBlock text, QuickRadioStatus status)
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

    private void ShowBrightness(int? percent)
    {
        // Do not move the slider under the user's hand while a change is waiting to be written.
        if (_pendingBrightness == null && !_brightnessWriting)
        {
            _updating = true;
            try { BrightnessSlider.Value = percent ?? 0; }
            finally { _updating = false; }
        }
        BrightnessSlider.IsEnabled = percent != null;
        BrightnessValue.Text = QuickControlsPolicy.BrightnessText(percent);
        BrightnessHint.Text = QuickControlsPolicy.BrightnessHint(percent);
    }

    private async void Radio_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox box) return;
        var service = _service;
        var cts = _cts;
        if (service == null || cts == null) return;
        var kind = box.Tag as string == "Bluetooth" ? QuickRadioKind.Bluetooth : QuickRadioKind.WiFi;
        bool on = box.IsChecked == true;
        box.IsEnabled = false; // until Windows answers; RefreshAsync puts the real state back
        try { await service.SetRadioAsync(kind, on, cts.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        if (_service == service) _ = RefreshAsync();
    }

    private void Brightness_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _service == null) return;
        int value = QuickControlsPolicy.ClampBrightness(e.NewValue);
        _pendingBrightness = value;
        BrightnessValue.Text = QuickControlsPolicy.BrightnessText(value);
        _brightnessTimer.Stop();
        _brightnessTimer.Start();
    }

    private async Task FlushBrightnessAsync()
    {
        if (_brightnessWriting) { _brightnessTimer.Start(); return; } // one WMI write at a time; the newest value goes next
        var service = _service;
        if (service == null || _pendingBrightness is not { } value) return;
        _pendingBrightness = null;
        _brightnessWriting = true;
        try { await Task.Run(() => QuickControlsService.SetBrightness(value)); }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        finally { _brightnessWriting = false; }
        if (_pendingBrightness != null && _service != null) _brightnessTimer.Start();
    }
}
