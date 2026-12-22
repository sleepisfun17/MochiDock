using System.Management;
using MochiDock.Core;
using Windows.Devices.Radios;

namespace MochiDock.Services;

/// <summary>
/// Reads and switches the Wi-Fi and Bluetooth radios (Windows.Devices.Radios) and the built-in display's brightness (WMI).
/// One instance belongs to one open Controls card: it holds the radio objects and their StateChanged subscriptions, and Dispose
/// releases them. <see cref="RadioStateChanged"/> is raised on a worker thread; the owner marshals to the UI dispatcher.
/// </summary>
public sealed class QuickControlsService : IDisposable
{
    private readonly object _gate = new();
    private List<Radio> _radios = [];
    private bool _disposed;

    /// <summary>A radio changed state, from this app or from Windows (the Wi-Fi flyout, a hardware key).</summary>
    public event Action? RadioStateChanged;

    /// <summary>Asks Windows for access, then returns the current status of Wi-Fi and Bluetooth. A kind with no radio is Unavailable.</summary>
    public async Task<IReadOnlyDictionary<QuickRadioKind, QuickRadioStatus>> ReadRadiosAsync(CancellationToken ct)
    {
        var result = new Dictionary<QuickRadioKind, QuickRadioStatus>
        {
            [QuickRadioKind.WiFi] = QuickRadioStatus.Unavailable,
            [QuickRadioKind.Bluetooth] = QuickRadioStatus.Unavailable,
        };

        RadioAccessStatus access;
        try { access = await Radio.RequestAccessAsync(); }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return result; }
        ct.ThrowIfCancellationRequested();

        IReadOnlyList<Radio> radios;
        try { radios = await Radio.GetRadiosAsync(); }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return result; }
        ct.ThrowIfCancellationRequested();

        Track(radios);
        foreach (var kind in new[] { QuickRadioKind.WiFi, QuickRadioKind.Bluetooth })
        {
            var ofKind = radios.Where(r => Map(r.Kind) == kind).ToList();
            if (ofKind.Count == 0) continue;
            if (access != RadioAccessStatus.Allowed) { result[kind] = QuickRadioStatus.Denied; continue; }
            // One adapter on is "on": the switch then turns every adapter of that kind off.
            if (ofKind.Any(r => r.State == RadioState.On)) result[kind] = QuickRadioStatus.On;
            else if (ofKind.Any(r => r.State == RadioState.Off)) result[kind] = QuickRadioStatus.Off;
        }
        return result;
    }

    /// <summary>Switches every radio of the kind. Returns false when Windows refused or no radio could be changed.</summary>
    public async Task<bool> SetRadioAsync(QuickRadioKind kind, bool on, CancellationToken ct)
    {
        List<Radio> targets;
        lock (_gate) targets = _radios.Where(r => Map(r.Kind) == kind).ToList();
        if (targets.Count == 0) return false;

        bool any = false;
        foreach (var radio in targets)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var status = await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
                any |= status == RadioAccessStatus.Allowed;
            }
            catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        }
        return any;
    }

    /// <summary>The built-in display's brightness in percent, or null on a PC without one (desktops, external monitors).</summary>
    public static int? ReadBrightness()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            foreach (ManagementObject mo in searcher.Get())
            {
                using (mo) return QuickControlsPolicy.ClampBrightness(Convert.ToDouble(mo["CurrentBrightness"]));
            }
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotSupported) { }   // a PC without a built-in display
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        return null;
    }

    /// <summary>Sets the built-in display's brightness. Returns false when there is no such display or WMI refused.</summary>
    public static bool SetBrightness(int percent)
    {
        percent = QuickControlsPolicy.ClampBrightness(percent);
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            bool any = false;
            foreach (ManagementObject mo in searcher.Get())
            {
                using (mo)
                {
                    mo.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)percent]);
                    any = true;
                }
            }
            return any;
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); return false; }
    }

    private static QuickRadioKind? Map(Windows.Devices.Radios.RadioKind kind) => kind switch
    {
        Windows.Devices.Radios.RadioKind.WiFi => QuickRadioKind.WiFi,
        Windows.Devices.Radios.RadioKind.Bluetooth => QuickRadioKind.Bluetooth,
        _ => null,
    };

    private void Track(IReadOnlyList<Radio> radios)
    {
        lock (_gate)
        {
            if (_disposed) return;
            foreach (var old in _radios) old.StateChanged -= OnRadioStateChanged;
            _radios = radios.Where(r => Map(r.Kind) != null).ToList();
            foreach (var radio in _radios) radio.StateChanged += OnRadioStateChanged;
        }
    }

    private void OnRadioStateChanged(Radio sender, object args) => RadioStateChanged?.Invoke();

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var radio in _radios) radio.StateChanged -= OnRadioStateChanged;
            _radios = [];
        }
        RadioStateChanged = null;
    }
}
