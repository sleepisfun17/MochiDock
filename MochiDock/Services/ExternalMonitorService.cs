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

            var friendly = FriendlyNames();
            var found = new List<(string Description, IntPtr Handle)>();
            var hMonitors = new List<IntPtr>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref NativeMethods.Rect _, IntPtr _) => { hMonitors.Add(h); return true; }, IntPtr.Zero);

            foreach (var hMonitor in hMonitors)
            {
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out uint count) || count == 0) continue;
                var physical = new NativeMethods.PhysicalMonitor[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, physical)) continue;
                var info = new NativeMethods.MonitorInfoEx { Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfoEx>() };
                string? model = NativeMethods.GetMonitorInfo(hMonitor, ref info) && friendly.TryGetValue(info.Device, out var f) ? f : null;
                foreach (var p in physical) found.Add((model ?? p.Description, p.Handle));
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
                string name = DdcPolicy.DisplayName(u.Description, i, usable.Count);
                // Two monitors of one model would read the same; number them in screen order.
                if (usable.Where((x, k) => DdcPolicy.DisplayName(x.Description, k, usable.Count) == name).Count() > 1)
                    name += " " + (usable.Take(i).Count(x => DdcPolicy.DisplayName(x.Description, 0, usable.Count) == DdcPolicy.DisplayName(u.Description, 0, usable.Count)) + 1);
                infos.Add(new DisplayControlInfo(id, name, false, u.BPercent, u.CPercent, u.Input));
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

    /// <summary>The monitor model names Windows reads from each display's EDID, keyed by the GDI device name (\\.\DISPLAY1). Empty when the query fails.</summary>
    private static Dictionary<string, string> FriendlyNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            const uint OnlyActivePaths = 2;
            if (NativeMethods.GetDisplayConfigBufferSizes(OnlyActivePaths, out uint pathCount, out uint modeCount) != 0) return names;
            var paths = new NativeMethods.PathInfo[pathCount];
            var modes = new NativeMethods.ModeInfo[modeCount];
            if (NativeMethods.QueryDisplayConfig(OnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) return names;
            for (int i = 0; i < pathCount; i++)
            {
                var source = new NativeMethods.SourceDeviceName();
                source.Header = new NativeMethods.DeviceInfoHeader { Type = 1, Size = (uint)Marshal.SizeOf<NativeMethods.SourceDeviceName>(), AdapterId = paths[i].SourceAdapter, Id = paths[i].SourceId };
                var target = new NativeMethods.TargetDeviceName();
                target.Header = new NativeMethods.DeviceInfoHeader { Type = 2, Size = (uint)Marshal.SizeOf<NativeMethods.TargetDeviceName>(), AdapterId = paths[i].TargetAdapter, Id = paths[i].TargetId };
                if (NativeMethods.DisplayConfigGetDeviceInfo(ref source) != 0 || NativeMethods.DisplayConfigGetDeviceInfo(ref target) != 0) continue;
                if (!string.IsNullOrWhiteSpace(target.FriendlyName) && !string.IsNullOrWhiteSpace(source.GdiName)) names[source.GdiName] = target.FriendlyName.Trim();
            }
        }
        catch (Exception ex) { AppLog.Warn("QuickControls", ex); }
        return names;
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


        [StructLayout(LayoutKind.Sequential)]
        public struct Luid { public uint Low; public int High; }

        // The documented layouts of DISPLAYCONFIG_PATH_INFO (72 bytes) and DISPLAYCONFIG_MODE_INFO (64 bytes); only the ids are read.
        [StructLayout(LayoutKind.Sequential, Size = 72)]
        public struct PathInfo
        {
            public Luid SourceAdapter; public uint SourceId; public uint SourceMode; public uint SourceStatus;
            public Luid TargetAdapter; public uint TargetId;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        public struct ModeInfo { public uint InfoType; public uint Id; }

        [StructLayout(LayoutKind.Sequential)]
        public struct DeviceInfoHeader { public uint Type; public uint Size; public Luid AdapterId; public uint Id; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SourceDeviceName
        {
            public DeviceInfoHeader Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string GdiName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct TargetDeviceName
        {
            public DeviceInfoHeader Header;
            public uint Flags; public uint OutputTechnology; public ushort EdidManufacturer; public ushort EdidProduct; public uint ConnectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MonitorInfoEx
        {
            public uint Size; public Rect Monitor; public Rect Work; public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx info);

        [DllImport("user32.dll")]
        public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

        [DllImport("user32.dll")]
        public static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] PathInfo[] pathArray, ref uint modes, [Out] ModeInfo[] modeArray, IntPtr topology);

        [DllImport("user32.dll")]
        public static extern int DisplayConfigGetDeviceInfo(ref SourceDeviceName info);

        [DllImport("user32.dll")]
        public static extern int DisplayConfigGetDeviceInfo(ref TargetDeviceName info);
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
