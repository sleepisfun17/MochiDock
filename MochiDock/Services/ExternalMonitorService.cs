using System.Runtime.InteropServices;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Brightness and contrast of external monitors over DDC/CI (dxva2 physical-monitor API). One instance belongs to one open Controls
/// card: <see cref="Scan"/> opens the physical-monitor handles, <see cref="Dispose"/> closes them. Every call blocks for tens of
/// milliseconds per monitor, so callers run them on a worker thread; calls are serialized because the handles are not thread-safe.
/// A monitor that does not answer the brightness read (the laptop panel, DDC/CI switched off, some docks) is simply not listed.
/// </summary>
public sealed class ExternalMonitorService : IDisposable
{
    private sealed record Entry(string Id, IntPtr Handle, uint BrightnessMax, uint ContrastMax);

    private readonly object _gate = new();
    private List<Entry> _entries = [];
    private bool _disposed;

    /// <summary>Finds the monitors that answer DDC/CI brightness and reads their current brightness and contrast.</summary>
    public IReadOnlyList<DisplayControlInfo> Scan()
    {
        lock (_gate)
        {
            if (_disposed) return [];
            CloseHandles();

            var found = new List<(string Description, IntPtr Handle)>();
            var hMonitors = new List<IntPtr>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref NativeMethods.Rect _, IntPtr _) => { hMonitors.Add(h); return true; }, IntPtr.Zero);

            foreach (var hMonitor in hMonitors)
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0) continue;
                var physical = new NativeMethods.PhysicalMonitor[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physical)) continue;
                foreach (var p in physical) found.Add((p.Description, p.Handle));
            }

            var entries = new List<Entry>();
            var infos = new List<DisplayControlInfo>();
            var usable = new List<(string Description, IntPtr Handle, uint BMax, int BPercent, uint CMax, int? CPercent, uint? Input)>();
            foreach (var (description, handle) in found)
            {
                if (!NativeMethods.GetVCPFeatureAndVCPFeatureReply(handle, DdcPolicy.BrightnessCode, out _, out uint bCur, out uint bMax)
                    || DdcPolicy.ToPercent(bCur, bMax) is not { } bPercent)
                {
                    NativeMethods.DestroyPhysicalMonitor(handle);
                    continue;
                }
                int? cPercent = null;
                uint cMax = 0;
                if (NativeMethods.GetVCPFeatureAndVCPFeatureReply(handle, DdcPolicy.ContrastCode, out _, out uint cCur, out cMax))
                    cPercent = DdcPolicy.ToPercent(cCur, cMax);
                uint? input = NativeMethods.GetVCPFeatureAndVCPFeatureReply(handle, DdcInputs.Code, out _, out uint inCur, out _) ? inCur & 0xFF : null;
                usable.Add((description, handle, bMax, bPercent, cMax, cPercent, input));
            }

            for (int i = 0; i < usable.Count; i++)
            {
                var u = usable[i];
                string id = "ddc" + i;
                entries.Add(new Entry(id, u.Handle, u.BMax, u.CPercent == null ? 0 : u.CMax));
                infos.Add(new DisplayControlInfo(id, DdcPolicy.DisplayName(u.Description, i, usable.Count), false, u.BPercent, u.CPercent, u.Input));
            }
            _entries = entries;
            return infos;
        }
    }

    public bool SetBrightness(string id, int percent) => Set(id, DdcPolicy.BrightnessCode, percent, e => e.BrightnessMax);

    public bool SetContrast(string id, int percent) => Set(id, DdcPolicy.ContrastCode, percent, e => e.ContrastMax);

    private bool Set(string id, byte code, int percent, Func<Entry, uint> max)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            uint m = entry == null ? 0 : max(entry);
            if (entry == null || m == 0) return false;
            try { return NativeMethods.SetVCPFeature(entry.Handle, code, DdcPolicy.ToRaw(percent, m)); }
            catch (Exception ex) { AppLog.Warn("QuickControls", ex); return false; }
        }
    }

    /// <summary>
    /// The inputs the monitor offers, from its capabilities string (can take a few seconds, so call it on a worker thread and after
    /// <see cref="Scan"/>); the common inputs plus the current one when the monitor does not answer.
    /// </summary>
    public IReadOnlyList<DdcInputOption> GetInputOptions(string id, uint? current)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            IReadOnlyList<uint> supported = [];
            if (entry != null)
            {
                try
                {
                    if (NativeMethods.GetCapabilitiesStringLength(entry.Handle, out uint len) && len > 0 && len < 8192)
                    {
                        var buffer = new byte[len];
                        if (NativeMethods.CapabilitiesRequestAndCapabilitiesReply(entry.Handle, buffer, len))
                            supported = DdcInputs.ParseSupported(System.Text.Encoding.ASCII.GetString(buffer).TrimEnd('\0'));
                    }
                }
                catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
            }
            return DdcInputs.Options(supported, current);
        }
    }

    /// <summary>Switches the monitor to the input (an MCCS value from <see cref="GetInputOptions"/>).</summary>
    public bool SetInput(string id, uint value)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry == null) return false;
            try { return NativeMethods.SetVCPFeature(entry.Handle, DdcInputs.Code, value); }
            catch (Exception ex) { AppLog.Warn("QuickControls", ex); return false; }
        }
    }

    private void CloseHandles()
    {
        foreach (var e in _entries) NativeMethods.DestroyPhysicalMonitor(e.Handle);
        _entries = [];
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            CloseHandles();
        }
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect { public int Left, Top, Right, Bottom; }

        public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref Rect rect, IntPtr data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        public struct PhysicalMonitor
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        }

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PhysicalMonitor[] monitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool DestroyPhysicalMonitor(IntPtr handle);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr handle, byte code, out uint codeType, out uint current, out uint max);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetCapabilitiesStringLength(IntPtr handle, out uint length);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr handle, [Out] byte[] buffer, uint length);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool SetVCPFeature(IntPtr handle, byte code, uint value);
    }
}
