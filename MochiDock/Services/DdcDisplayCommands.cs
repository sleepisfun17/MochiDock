using System.Runtime.InteropServices;
using MochiDock.Core;
using Native = MochiDock.Services.ExternalMonitorService.NativeMethods;

namespace MochiDock.Services;

/// <summary>
/// The monitor commands of the privacy screen over DDC/CI. Handles stay open while a display is dimmed or off, because Windows may
/// stop listing a monitor that is off; its old handle is then the only way to reach it. Used by one thread at a time.
/// </summary>
internal sealed class DdcDisplayCommands : IDisplayCommands, IDisposable
{
    private const uint PrimaryMonitor = 1;
    private readonly Dictionary<string, IntPtr> _handles = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Others() => Open();

    public uint? Brightness(string id) => Read(id, DdcPolicy.BrightnessCode) is { Max: > 0 } r ? r.Current : null;

    public bool SetBrightness(string id, uint value) => Write(id, DdcPolicy.BrightnessCode, value);

    // Only the low byte is the power mode; some monitors put other bits above it.
    public bool? IsOn(string id) => Read(id, DdcPolicy.PowerCode) is { } r && (r.Current & 0xFF) is var mode and not 0 ? mode == DdcPolicy.PowerOn : null;

    public bool SetPower(string id, bool on) => Write(id, DdcPolicy.PowerCode, on ? DdcPolicy.PowerOn : DdcPolicy.PowerOff);

    private (uint Current, uint Max)? Read(string id, byte code)
    {
        (uint, uint)? Try() => _handles.TryGetValue(id, out var h) && Native.GetVCPFeatureAndVCPFeatureReply(h, code, out _, out uint current, out uint max) ? (current, max) : null;
        if (Try() is { } first) return first;
        Open();
        return Try();
    }

    private bool Write(string id, byte code, uint value)
    {
        bool Try() => _handles.TryGetValue(id, out var h) && Native.SetVCPFeature(h, code, value);
        if (Try()) return true;
        Open();
        return Try();
    }

    /// <summary>Opens the listed displays other than the main one and returns their ids. A display that is not listed keeps its old handle.</summary>
    private List<string> Open()
    {
        var monitors = new List<IntPtr>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref Native.Rect _, IntPtr _) => { monitors.Add(h); return true; }, IntPtr.Zero);

        var ids = new List<string>();
        foreach (var monitor in monitors)
        {
            var info = new Native.MonitorInfoEx { Size = (uint)Marshal.SizeOf<Native.MonitorInfoEx>() };
            if (!Native.GetMonitorInfo(monitor, ref info) || (info.Flags & PrimaryMonitor) != 0) continue;
            string id = MultiMonitorHelper.GetMonitorHardwareId(info.Device);
            if (id.Length == 0) continue;
            ids.Add(id);
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count == 0) continue;
            var physical = new Native.PhysicalMonitor[count];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(monitor, count, physical)) continue;
            // Several screens on one output show the same picture; the first one stands for them.
            foreach (var extra in physical.Skip(1)) Native.DestroyPhysicalMonitor(extra.Handle);
            if (_handles.Remove(id, out var old)) Native.DestroyPhysicalMonitor(old);
            _handles[id] = physical[0].Handle;
        }
        return ids;
    }

    public void Dispose()
    {
        foreach (var handle in _handles.Values) Native.DestroyPhysicalMonitor(handle);
        _handles.Clear();
    }
}
