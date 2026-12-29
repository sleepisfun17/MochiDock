using System.Windows.Media;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MochiDock.Services;

public sealed class HardwareMonitorService : IDisposable
{
    private readonly MochiDock.Core.NetworkHistory _networkHistory = new();
    private readonly MochiDock.Core.ProcessCpuSampler _processCpu = new();
    private readonly CpuTelemetryReader _cpuTelemetry = new();
    private readonly SensorService _sensors = new();
    private readonly EnergyMeterReader _energyMeter = new();
    public void SetGpuSensorsEnabled(bool enabled) => _sensors.SetGpuSensorsEnabled(enabled);
    public void StopCpuTelemetry() { _cpuTelemetry.Dispose(); _sensors.Dispose(); _energyMeter.Dispose(); }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    private (ulong Idle, ulong Total)? _lightTimes;

    /// <summary>
    /// A light reading for the 24-hour Stats history while the dock is closed: total CPU load (from its own GetSystemTimes deltas, so the
    /// Stats page's counters are untouched), RAM, GPU load and temperature (NVML, or the sensor library) and the measured CPU temperature.
    /// No process list, no per-core or chart work. Temperatures are null unless measured. Call on the UI thread, like GetCurrentStats.
    /// </summary>
    public MochiDock.Core.HistorySample GetLightSample(DateTimeOffset now)
    {
        double? cpuLoad = null;
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong total = kernel + user;   // kernel time includes idle time
            if (_lightTimes is { } previous && total > previous.Total)
                cpuLoad = Math.Clamp(100.0 * (1 - (double)(idle - previous.Idle) / (total - previous.Total)), 0, 100);
            _lightTimes = (idle, total);
        }

        double? ram = ReadPhysicalMemory()?.Percent;   // live, not the GC's last-collection figure

        // The sensor reader refreshes in the background when asked, so a 15-second sampler gets the previous refresh: allow 30 s.
        var sensors = _sensors.Latest(_detectedGpuName);
        bool fresh = sensors.CapturedAt != DateTimeOffset.MinValue && DateTimeOffset.UtcNow - sensors.CapturedAt < TimeSpan.FromSeconds(30);
        double? gpuLoad = null, gpuTemp = null;
        if (_nvmlLoaded && _nvmlDevice != IntPtr.Zero)
        {
            try
            {
                var util = new NvmlUtilization();
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, ref util) == 0) gpuLoad = util.gpu;
                if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0) gpuTemp = temp;
            }
            catch (Exception ex) { AppLog.Warn("Hardware", ex); }
        }
        if (gpuTemp is null && fresh) gpuTemp = sensors.GpuTempC;
        double? cpuTemp = fresh ? sensors.CpuTempC : null;
        return new MochiDock.Core.HistorySample(now, cpuLoad, cpuTemp, gpuLoad, gpuTemp, ram);
    }

    // ---- Taskbar readout sampler --------------------------------------------------------------------------------------------------------
    // SampleTaskbar runs once a second while a system, memory/disk or network block is on the taskbar. It has its OWN state: its own
    // GetSystemTimes deltas (_taskbarCpu) and byte-rate deltas (_taskbarNet). It must never use _lightTimes, which belongs to the 15 s history
    // sampler (GetLightSample): a reading from here would shorten that sampler's interval and skew its next load. Each part is read only when
    // its block is on, and nothing here lists processes or reads per-core data.
    private readonly MochiDock.Core.CpuLoadDelta _taskbarCpu = new();
    private readonly MochiDock.Core.ByteRateDelta _taskbarNet = new();
    private PerformanceCounter? _taskbarDiskIdle;
    private bool _taskbarDiskPrimed, _taskbarDiskFailed;
    private IntPtr _taskbarPdhGpuQuery, _taskbarPdh3D, _taskbarPdhCopy, _taskbarPdhDecode, _taskbarPdhEncode;
    private bool _taskbarPdhGpuPrimed, _taskbarPdhGpuFailed;
    private IntPtr _taskbarPdhBuf;
    private uint _taskbarPdhBufSize;
    private readonly List<double> _taskbarPdhValues = new();
    private long _taskbarTempsTicks;
    private double? _taskbarCpuTemp, _taskbarGpuTemp;
    private string? _taskbarNetAdapterId;
    private static readonly long TwoSeconds = 2 * Stopwatch.Frequency, TenSeconds = 10 * Stopwatch.Frequency;

    /// <summary>
    /// One taskbar reading: CPU load (own GetSystemTimes delta), RAM, GPU load (NVML, or lazily created PDH GPU Engine wildcard counters),
    /// temperatures (sensor reader and NVML, refreshed at most every 2 s; the CPU one is the estimate marked as such when no sensor reading exists),
    /// disk activity (100 minus the PhysicalDisk % Idle Time counter, created on first use) and network bytes per second (the active adapters' counters,
    /// the adapter list refreshed every 10 s). Serialized by a lock; the taskbar view model calls it from a pool thread, one sample at a time.
    /// </summary>
    public MochiDock.Core.TaskbarSample SampleTaskbar(MochiDock.Core.TaskbarNeeds needs)
    {
        lock (_taskbarGate) return SampleTaskbarCore(needs);
    }

    private readonly object _taskbarGate = new();

    private MochiDock.Core.TaskbarSample SampleTaskbarCore(MochiDock.Core.TaskbarNeeds needs)
    {
        double? cpu = null, gpu = null, ram = null, disk = null, down = null, up = null;
        double? cpuTemp = null, gpuTemp = null;
        bool cpuTempMeasured = false;
        long now = Stopwatch.GetTimestamp();

        bool needCpuLoad = needs.HasFlag(MochiDock.Core.TaskbarNeeds.CpuLoad);
        bool needCpuTemp = needs.HasFlag(MochiDock.Core.TaskbarNeeds.CpuTemp);
        bool needGpuLoad = needs.HasFlag(MochiDock.Core.TaskbarNeeds.GpuLoad);
        bool needGpuTemp = needs.HasFlag(MochiDock.Core.TaskbarNeeds.GpuTemp);

        double? rawCpuLoad = null;
        if (needCpuLoad || needCpuTemp)
        {
            if (GetSystemTimes(out var idle, out var kernel, out var user)) rawCpuLoad = _taskbarCpu.Update(idle, kernel + user);
            if (needCpuLoad) cpu = rawCpuLoad;
        }

        if (needGpuLoad)
        {
            double? nvmlLoad = null;
            if (Volatile.Read(ref _nvmlLoaded) && _nvmlDevice != IntPtr.Zero)
            {
                try
                {
                    var util = new NvmlUtilization();
                    if (nvmlDeviceGetUtilizationRates(_nvmlDevice, ref util) == 0) nvmlLoad = util.gpu;
                }
                catch (Exception ex) { AppLog.Warn("Hardware", ex); }
            }
            gpu = MochiDock.Core.TaskbarSampling.PickGpuLoad(nvmlLoad, nvmlLoad is null ? ReadTaskbarPdhGpuLoad() : null);
        }

        if (needCpuTemp || needGpuTemp)
        {
            if (_taskbarTempsTicks == 0 || now - _taskbarTempsTicks >= TwoSeconds)
            {
                _taskbarTempsTicks = now;
                var sensors = _sensors.Latest(_detectedGpuName);
                bool fresh = sensors.CapturedAt != DateTimeOffset.MinValue && DateTimeOffset.UtcNow - sensors.CapturedAt < TimeSpan.FromSeconds(30);
                _taskbarCpuTemp = fresh ? sensors.CpuTempC : null;
                double? gpuT = null;
                if (Volatile.Read(ref _nvmlLoaded) && _nvmlDevice != IntPtr.Zero)
                {
                    try { if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0) gpuT = temp; }
                    catch (Exception ex) { AppLog.Warn("Hardware", ex); }
                }
                _taskbarGpuTemp = MochiDock.Core.TaskbarSampling.PickGpuTemperature(gpuT, fresh ? sensors.GpuTempC : null);
            }
            if (needCpuTemp)
                (cpuTemp, cpuTempMeasured) = MochiDock.Core.TaskbarSampling.PickCpuTemperature(_taskbarCpuTemp, rawCpuLoad);
            if (needGpuTemp)
                gpuTemp = _taskbarGpuTemp;
        }

        if (needs.HasFlag(MochiDock.Core.TaskbarNeeds.Memory))
            ram = ReadPhysicalMemory()?.Percent;   // live, not the GC's last-collection figure

        if (needs.HasFlag(MochiDock.Core.TaskbarNeeds.Disk))
            disk = ReadTaskbarDiskActivity();

        if (needs.HasFlag(MochiDock.Core.TaskbarNeeds.Network))
        {
            try
            {
                if (TryReadPrimaryCounters(out var primary, out long received, out long sent, out long stamp))
                {
                    if (!string.Equals(_taskbarNetAdapterId, primary.Id, StringComparison.Ordinal)) { _taskbarNet.Reset(); _taskbarNetAdapterId = primary.Id; }   // the primary adapter changed: no spike
                    if (_taskbarNet.Update(stamp / (double)Stopwatch.Frequency, received, sent) is { } rate)
                    {
                        if (MochiDock.Core.NetworkRateGuard.Exceeds(rate.Down, rate.Up, MochiDock.Core.NetworkRateGuard.MaxBytesPerSecond(primary.Speed)))
                            WarnImpossibleNetworkRate("taskbar", primary, _taskbarNet.LastReceivedDelta, _taskbarNet.LastSentDelta, _taskbarNet.LastInterval, rate.Down, rate.Up);
                        else { down = rate.Down; up = rate.Up; }
                    }
                }
                else { _taskbarNet.Reset(); _taskbarNetAdapterId = null; }
            }
            catch (Exception ex) { AppLog.Warn("Hardware", ex); }
        }
        return new MochiDock.Core.TaskbarSample
        {
            CpuPercent = cpu, CpuTempC = cpuTemp, CpuTempMeasured = cpuTempMeasured, GpuPercent = gpu, GpuTempC = gpuTemp,
            RamPercent = ram, DiskPercent = disk, NetDownBytesPerSecond = down, NetUpBytesPerSecond = up,
        };
    }

    /// <summary>Forget the taskbar sampler's last readings (after the PC was locked or the display off), so the first rates are not averaged over the pause.</summary>
    public void ResetTaskbarSampling() { lock (_taskbarGate) { _taskbarCpu.Reset(); _taskbarNet.Reset(); _taskbarNetAdapterId = null; _taskbarTempsTicks = 0; _taskbarPdhGpuPrimed = false; } }

    private double? ReadTaskbarPdhGpuLoad()
    {
        if (_taskbarPdhGpuFailed) return null;
        try
        {
            if (_taskbarPdhGpuQuery == IntPtr.Zero)
            {
                if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out var query) != 0 || query == IntPtr.Zero)
                {
                    _taskbarPdhGpuFailed = true;
                    return null;
                }
                _taskbarPdhGpuQuery = query;
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_3D*)\Utilization Percentage", IntPtr.Zero, out _taskbarPdh3D) != 0) _taskbarPdh3D = IntPtr.Zero;
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_Copy*)\Utilization Percentage", IntPtr.Zero, out _taskbarPdhCopy) != 0) _taskbarPdhCopy = IntPtr.Zero;
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_VideoDecode*)\Utilization Percentage", IntPtr.Zero, out _taskbarPdhDecode) != 0) _taskbarPdhDecode = IntPtr.Zero;
                if (PdhAddEnglishCounter(query, @"\GPU Engine(*engtype_VideoEncode*)\Utilization Percentage", IntPtr.Zero, out _taskbarPdhEncode) != 0) _taskbarPdhEncode = IntPtr.Zero;
                if (_taskbarPdh3D == IntPtr.Zero && _taskbarPdhCopy == IntPtr.Zero && _taskbarPdhDecode == IntPtr.Zero && _taskbarPdhEncode == IntPtr.Zero)
                {
                    CloseTaskbarPdhGpu();
                    _taskbarPdhGpuFailed = true;
                    return null;
                }
                PdhCollectQueryData(query);
                _taskbarPdhGpuPrimed = true;
                return null;
            }

            if (PdhCollectQueryData(_taskbarPdhGpuQuery) != 0) return null;
            if (!_taskbarPdhGpuPrimed) { _taskbarPdhGpuPrimed = true; return null; }

            return MochiDock.Core.TaskbarSampling.PickGpuLoad(null,
                ReadTaskbarPdhEngine(_taskbarPdh3D),
                ReadTaskbarPdhEngine(_taskbarPdhCopy),
                ReadTaskbarPdhEngine(_taskbarPdhDecode),
                ReadTaskbarPdhEngine(_taskbarPdhEncode));
        }
        catch (Exception ex)
        {
            AppLog.Warn("Hardware", ex);
            CloseTaskbarPdhGpu();
            _taskbarPdhGpuFailed = true;
            return null;
        }
    }

    private double? ReadTaskbarPdhEngine(IntPtr hCounter)
    {
        if (hCounter == IntPtr.Zero) return null;
        uint bufSize = 0, itemCount = 0;
        PdhGetFormattedCounterArray(hCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, IntPtr.Zero);
        if (bufSize == 0) return null;

        if (bufSize > _taskbarPdhBufSize)
        {
            if (_taskbarPdhBuf != IntPtr.Zero) Marshal.FreeHGlobal(_taskbarPdhBuf);
            _taskbarPdhBuf = Marshal.AllocHGlobal((int)bufSize);
            _taskbarPdhBufSize = bufSize;
        }

        if (PdhGetFormattedCounterArray(hCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, _taskbarPdhBuf) != 0)
            return null;

        _taskbarPdhValues.Clear();
        int itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
        for (int i = 0; i < itemCount; i++)
        {
            var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(IntPtr.Add(_taskbarPdhBuf, i * itemSize));
            if (item.CStatus is 0 or 1 && double.IsFinite(item.doubleValue) && item.doubleValue >= 0)
                _taskbarPdhValues.Add(item.doubleValue);
        }
        return MochiDock.Core.TaskbarSampling.AggregateGpuEngine(_taskbarPdhValues);
    }

    private void CloseTaskbarPdhGpu()
    {
        if (_taskbarPdhGpuQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_taskbarPdhGpuQuery); } catch { }
            _taskbarPdhGpuQuery = IntPtr.Zero;
        }
        _taskbarPdh3D = _taskbarPdhCopy = _taskbarPdhDecode = _taskbarPdhEncode = IntPtr.Zero;
        if (_taskbarPdhBuf != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_taskbarPdhBuf);
            _taskbarPdhBuf = IntPtr.Zero;
        }
        _taskbarPdhBufSize = 0;
        _taskbarPdhGpuPrimed = false;
    }

    private double? ReadTaskbarDiskActivity()
    {
        if (_taskbarDiskFailed) return null;
        try
        {
            _taskbarDiskIdle ??= new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total", true);
            float idle = _taskbarDiskIdle.NextValue();
            if (!_taskbarDiskPrimed) { _taskbarDiskPrimed = true; return null; }   // the first reading of a counter is 0
            return MochiDock.Core.TaskbarSampling.DiskActivityFromIdle(idle);
        }
        catch (Exception ex)
        {
            _taskbarDiskFailed = true;   // no counter on this PC: no disk figure, and no retry every second
            AppLog.Warn("Hardware", ex);
            try { _taskbarDiskIdle?.Dispose(); } catch { }
            _taskbarDiskIdle = null;
            return null;
        }
    }

    // ---- The primary network adapter -----------------------------------------------------------------------------------------------------
    // Both the Stats path (UpdateNetworkBandwidth) and the taskbar path (SampleTaskbar) read ONE adapter: the one NetworkPolicy.SelectPrimaryId picks
    // (gateway, physical MAC, not a known virtual adapter). Summing every adapter double-counted traffic that crosses a virtual adapter
    // (Tailscale, Hyper-V vEthernet) and the physical one. The pick is cached, refreshed every 10 s and when Windows reports an address change.
    private readonly record struct PrimaryNic(System.Net.NetworkInformation.NetworkInterface Nic, string Id, string Name, System.Net.NetworkInformation.NetworkInterfaceType Type, long Speed);
    private readonly object _primaryGate = new();
    private PrimaryNic? _primary;
    private long _primaryTicks;
    private volatile bool _primaryStale = true;
    private bool _primarySubscribed;
    private long _lastNetworkWarnTicks;

    /// <summary>The usage totals the Stats sampler feeds with the primary adapter's counters (null until configured).</summary>
    public NetworkUsageService? NetworkUsage { get; set; }

    private void OnNetworkChanged(object? sender, EventArgs e) => _primaryStale = true;
    private void OnNetworkAvailabilityChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) => _primaryStale = true;

    private PrimaryNic? ResolvePrimaryNic(long nowTicks)
    {
        lock (_primaryGate)
        {
            if (!_primarySubscribed)
            {
                _primarySubscribed = true;
                System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += OnNetworkChanged;
                System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
            }
            if (!_primaryStale && _primaryTicks != 0 && nowTicks - _primaryTicks < TenSeconds) return _primary;
            _primaryTicks = nowTicks;
            _primaryStale = false;
            _primary = PickPrimaryNic();
            return _primary;
        }
    }

    /// <summary>Lists the adapters that are Up (no loopback or tunnel), picks the primary one and refreshes the details the Network card shows (name, address, MAC, link speed, online state).</summary>
    private PrimaryNic? PickPrimaryNic()
    {
        try
        {
            var activeNics = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                              nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback &&
                              nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
                .ToList();

            _isNicOnline = activeNics.Count > 0;
            if (activeNics.Count == 0) return null;

            var candidates = activeNics.Select(nic =>
            {
                bool hasGw = false;
                try
                {
                    var gw = nic.GetIPProperties()?.GatewayAddresses;
                    if (gw != null && gw.Any(g => g.Address != null && g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any)))
                        hasGw = true;
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

                bool hasMac = false;
                try
                {
                    var bytes = nic.GetPhysicalAddress()?.GetAddressBytes();
                    hasMac = bytes != null && bytes.Length > 0 && bytes.Any(b => b != 0);
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

                return new MochiDock.Core.NetworkAdapterCandidate(nic.Id, nic.Name, nic.Description, nic.NetworkInterfaceType, nic.Speed, hasGw, hasMac);
            }).ToList();

            var primaryId = MochiDock.Core.NetworkPolicy.SelectPrimaryId(candidates);
            var primary = activeNics.FirstOrDefault(n => n.Id == primaryId) ?? activeNics.OrderByDescending(n => n.Speed).FirstOrDefault();
            if (primary == null) return null;

            _detectedNicName = primary.Name;
            _detectedNicSpeed = primary.Speed > 0 ? $"{(primary.Speed / 1_000_000_000.0 >= 1.0 ? primary.Speed / 1_000_000_000.0 : primary.Speed / 1_000_000.0):0.#} {(primary.Speed >= 1_000_000_000 ? "Gbps" : "Mbps")}" : "Auto";
            var phys = primary.GetPhysicalAddress().ToString();
            if (!string.IsNullOrEmpty(phys) && phys.Length >= 12)
                _detectedNicMac = string.Join(":", Enumerable.Range(0, 6).Select(i => phys.Substring(i * 2, 2)));
            var unicast = primary.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
            if (unicast != null) _detectedNicIp = unicast.Address.ToString();
            return new PrimaryNic(primary, primary.Id, primary.Name, primary.NetworkInterfaceType, primary.Speed);
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); return null; }
    }

    /// <summary>
    /// Reads the primary adapter's IPv4 byte counters. <paramref name="stamp"/> is the Stopwatch time taken immediately after the read, so the
    /// interval between two readings is the interval between the two counter reads (not the adapter lookup in between).
    /// </summary>
    private bool TryReadPrimaryCounters(out PrimaryNic primary, out long received, out long sent, out long stamp)
    {
        primary = default; received = sent = stamp = 0;
        if (ResolvePrimaryNic(Stopwatch.GetTimestamp()) is not { } nic) return false;
        try
        {
            var stats = nic.Nic.GetIPv4Statistics();
            received = stats.BytesReceived;
            sent = stats.BytesSent;
            stamp = Stopwatch.GetTimestamp();
            primary = nic;
            return true;
        }
        catch (Exception ex) when (ex is System.Net.NetworkInformation.NetworkInformationException or InvalidOperationException)
        {
            _primaryStale = true;   // the adapter went away between the pick and the read
            return false;
        }
    }

    /// <summary>One throttled log line (at most every 30 s) for a sample faster than the link can carry; adapter id, name and type only (no addresses).</summary>
    private void WarnImpossibleNetworkRate(string source, PrimaryNic primary, long receivedDelta, long sentDelta, double interval, double down, double up)
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastNetworkWarnTicks != 0 && now - _lastNetworkWarnTicks < 30 * Stopwatch.Frequency) return;
        _lastNetworkWarnTicks = now;
        AppLog.Warn("Network", $"Dropped a {source} sample faster than the link: adapter {primary.Id} \"{primary.Name}\" ({primary.Type}), link {primary.Speed / 1_000_000.0:0} Mbps, " +
            $"delta rx {receivedDelta} B / tx {sentDelta} B over {interval:0.000} s = {down:0} B/s down / {up:0} B/s up.");
    }
    /// <summary>
    /// Light power sample for the Battery page: CPU package and memory power from the sensor reader (or Windows' Energy Meter counters when that has none) plus GPU board power (NVML first, sensors as fallback).
    /// Does not touch the hardware-card sampling state. Values are null when no measured reading exists.
    /// </summary>
    public (double? CpuW, double? MemoryW, double? GpuW) SamplePower()
    {
        var sensors = _sensors.Latest(_detectedGpuName);
        bool fresh = sensors.CapturedAt != DateTimeOffset.MinValue && DateTimeOffset.UtcNow - sensors.CapturedAt < TimeSpan.FromSeconds(8);
        double? gpu = null;
        if (Volatile.Read(ref _nvmlLoaded) && _nvmlDevice != IntPtr.Zero)
        {
            try
            {
                if (nvmlDeviceGetPowerUsage(_nvmlDevice, out uint milliwatts) == 0 && milliwatts > 0) gpu = milliwatts / 1000.0;
            }
            catch (Exception ex) { AppLog.Warn("Hardware", ex); }
        }
        if (gpu is null && fresh) gpu = sensors.GpuPowerW;
        double? cpu = fresh ? sensors.CpuPackagePowerW : null;
        double? memory = fresh ? sensors.CpuMemoryPowerW : null;
        // Without the PawnIO driver the sensor reader has no CPU power: use Windows' own Energy Meter counters instead.
        if (cpu is null || memory is null)
        {
            var (packageW, dramW) = _energyMeter.Sample();
            cpu ??= packageW;
            memory ??= dramW;
        }
        return (cpu, memory, gpu);
    }
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_SMALLICON = 0x000000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref SHFILEINFOW psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    // Shell User Notification State to detect full-screen games
    public enum QUERY_USER_NOTIFICATION_STATE
    {
        QUNS_NOT_PRESENT = 1,
        QUNS_BUSY = 2,
        QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5,
        QUNS_QUIET_TIME = 6,
        QUNS_APP = 7
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    /// <summary>
    /// True while Windows itself holds notifications for a full-screen app (a video, a game, a slideshow) or presentation mode.
    /// Used by automatic quiet; a game is told apart by <see cref="IsGameRunning"/>.
    /// </summary>
    public static bool IsFullScreenOrPresenting()
    {
        try
        {
            return SHQueryUserNotificationState(out var state) == 0 && state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN or QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    private static readonly System.Collections.Generic.HashSet<string> NonGameProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        // System & Windows Shell
        "explorer", "dwm", "SearchHost", "SearchApp", "ShellExperienceHost",
        "StartMenuExperienceHost", "ApplicationFrameHost", "SystemSettings",
        "Taskmgr", "LockApp", "TextInputHost", "Widgets", "SecurityHealthSystray",
        "cmd", "powershell", "pwsh", "WindowsTerminal", "conhost", "regedit", "mmc",
        "mstsc", "snippingtool", "ScreenClippingHost",
        // Browsers
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "waterfox", "tor",
        "zen", "floorp", "librewolf", "chromium", "thorium", "msedgewebview2",
        // Communication, Social & Media
        "Discord", "Spotify", "WhatsApp", "Telegram", "Slack", "Teams", "ms-teams",
        "Zoom", "vlc", "mpv", "mpc-hc64", "PotPlayerMini64", "obs64", "ShareX",
        "Microsoft.Media.Player", "Video.UI", "mpc-hc", "mpc-be64", "mpvnet", "PotPlayer64",
        "KMPlayer64", "smplayer", "kodi", "Plex", "JellyfinMediaPlayer", "stremio",
        // AI & Companion Apps
        "ChatGPT", "Claude", "Elgato Wave Link", "WaveLink", "wallpaper32", "wallpaper64", "ui32", "ui64",
        // IDEs, Productivity & Office
        "Code", "devenv", "rider64", "idea64", "pycharm64", "studio64", "Cursor",
        "Windsurf", "Antigravity", "WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "olk",
        "Mailspring", "Thunderbird", "Notion", "Obsidian", "Acrobat", "FoxitPDFReader",
        "notepad", "notepad++",
        // Developer Tools, Git Clients & File Managers (GPU accelerated UI tools)
        "Fork", "OneCommander", "OneCommanderConnector", "GitExtensions", "SourceTree",
        "SmartGit", "GitKraken", "TortoiseGitProc", "git", "git-credential-manager",
        "TotalCmd", "TotalCmd64", "DirectoryOpus", "dopus", "Files", "AltapSalamander",
        "alacritty", "wezterm-gui", "ghostty", "Tabby", "WindowsTerminal", "msbuild", "dotnet",
        // Game Launchers (not games themselves)
        "steam", "steamwebhelper", "EpicGamesLauncher", "GalaxyClient", "Battle.net",
        "RiotClientServices", "EADesktop", "UbisoftConnect", "Playnite.DesktopApp",
        // Self
        "MochiDock", "AuraIsland" // "AuraIsland" is the pre-rename executable name; keep so older installs are still skipped
    };

    private static readonly string[] KnownGamePathTokens =
    {
        @"\steamapps\common\",
        @"\Epic Games\",
        @"\XboxGames\",
        @"\Riot Games\",
        @"\GOG Galaxy\Games\",
        @"\Ubisoft Game Launcher\games\",
        @"\EA Games\",
        @"\Origin Games\",
        @"\Battle.net\",
        @"\HoYoPlay\",
        @"\Genshin Impact",
        @"\Star Rail",
        @"\Wuthering Waves"
    };

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern IntPtr LoadLibrary(string lpFileName);

    // NVML P/Invoke
    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
    private static extern int nvmlInit();

    [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")]
    private static extern int nvmlShutdown();

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static extern int nvmlDeviceGetHandleByIndex(uint index, out IntPtr device);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetName")]
    private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint gpu;
        public uint memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong total;
        public ulong free;
        public ulong used;
    }

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")]
    private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, ref NvmlUtilization utilization);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, ref NvmlMemory memory);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")]
    private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint power);

    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")]
    private static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint clockMhz);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr ProcessHandle, out IO_COUNTERS IoCounters);

    [DllImport("pdh.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQuery(IntPtr szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll", SetLastError = true)]
    private static extern int PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr lpItemBuffer);

    [DllImport("pdh.dll", SetLastError = true)]
    private static extern int PdhCloseQuery(IntPtr hQuery);

    private const uint PDH_FMT_DOUBLE = 0x00000200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr szName;
        public uint CStatus;
        public double doubleValue;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemCpuSetInformation(IntPtr Information, uint BufferLength, out uint ReturnedLength, IntPtr Process, uint Flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long DpcTime;
        public long InterruptTime;
        public uint InterruptCount;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int SystemInformationClass, IntPtr SystemInformation, uint SystemInformationLength, out uint ReturnLength);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string DisplayName, ImageSource? Icon)> _processMetaCache = new(StringComparer.OrdinalIgnoreCase);

    private PerformanceCounter? _cpuCounter;
    private PerformanceCounter? _gpuCounter;
    private PerformanceCounter? _vramCounter;
    private IntPtr _pdhGpuQuery = IntPtr.Zero;
    private IntPtr _pdh3DCounter = IntPtr.Zero;
    private IntPtr _pdhCopyCounter = IntPtr.Zero;
    private IntPtr _pdhDecodeCounter = IntPtr.Zero;
    private IntPtr _pdhEncodeCounter = IntPtr.Zero;
    private long _lastPdhGpuTicks;
    private float _cachedPdh3D, _cachedPdhCopy, _cachedPdhDecode, _cachedPdhEncode, _cachedPdhMax;
    private bool _cachedPdhValid;
    private DateTimeOffset _cachedPdhAt;
    private PerformanceCounter? _diskReadCounter;
    private PerformanceCounter? _diskWriteCounter;
    private readonly NetworkService _networkService = new();
    private FpsMonitorService _fpsService = new();
    private bool _capturing;
    /// <summary>The hosts pinged for the network readout and the game session ping numbers: the chosen one first, then backups.</summary>
    public IReadOnlyList<string> PingHosts { get; set; } = MochiDock.Core.PingHosts.Build(null, MochiDock.Core.PingHosts.DefaultBackups);
    /// <summary>What the connection monitor last decided, for the Network page's status line (set by the view model).</summary>
    public volatile MochiDock.Core.ConnectionState ConnectionHealth;
    /// <summary>Bytes or bits for the Stats card's network speeds; follows the taskbar's network unit setting.</summary>
    public MochiDock.Core.TaskbarNetworkUnit NetworkUnit { get; set; } = MochiDock.Core.TaskbarNetworkUnit.Bytes;
    private readonly object _captureGate = new();
    private MochiDock.Core.GameSessionHardware _sessionHardware = new();
    private MochiDock.Core.GameSessionRecorder _sessionRecorder = new();
    private MochiDock.Core.GameCaptureState _captureState;
    private (int Pid, long StartTicks, string Name) _sessionGame;
    private long _pausedAt;

    /// <summary>What one poll did to the game session: the finished record (null when none ended or it was too short), whether its
    /// summary may be shown, and how long the session has been waiting for its game to come back to the front.</summary>
    public readonly record struct GameCaptureUpdate(MochiDock.Core.GameSessionRecord? Ended, bool ShowSummary, bool Paused, TimeSpan Away);

    /// <summary>
    /// Starts, pauses, resumes or ends the game session (<see cref="MochiDock.Core.GameSessionPolicy"/>). While it is paused the frame
    /// capture is off, so a game left in the background costs one process check per poll.
    /// </summary>
    public GameCaptureUpdate UpdateGameCapture(bool gameInFront, bool allowed)
    {
        lock (_captureGate)
        {
            var away = _captureState == MochiDock.Core.GameCaptureState.Paused ? System.Diagnostics.Stopwatch.GetElapsedTime(_pausedAt) : TimeSpan.Zero;
            bool needsAlive = _captureState != MochiDock.Core.GameCaptureState.Idle && allowed;
            bool alive = needsAlive && IsSameProcessRunning(_sessionGame);
            var action = MochiDock.Core.GameSessionPolicy.Decide(_captureState, gameInFront, allowed, alive, alive && _sessionGame.Pid == _detectedGamePid, away);
            MochiDock.Core.GameSessionRecord? ended = null;
            switch (action)
            {
                case MochiDock.Core.GameCaptureAction.Start:
                    StartSessionLocked();
                    break;
                case MochiDock.Core.GameCaptureAction.Pause:
                    _fpsService.Dispose();
                    _capturing = false;
                    _captureState = MochiDock.Core.GameCaptureState.Paused;
                    _pausedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                    break;
                case MochiDock.Core.GameCaptureAction.Resume:
                    StartCaptureLocked();
                    break;
                case MochiDock.Core.GameCaptureAction.Close:
                case MochiDock.Core.GameCaptureAction.CloseQuietly:
                    ended = EndSessionLocked();
                    break;
                case MochiDock.Core.GameCaptureAction.Replace:
                    ended = EndSessionLocked();
                    StartSessionLocked();
                    break;
                case MochiDock.Core.GameCaptureAction.None when _captureState == MochiDock.Core.GameCaptureState.Running && _sessionGame.Pid != _detectedGamePid:
                    _sessionGame = IdentifyProcess(_detectedGamePid);   // a launcher handed over to the game itself
                    break;
            }
            bool paused = _captureState == MochiDock.Core.GameCaptureState.Paused;
            return new(ended, ended != null && action == MochiDock.Core.GameCaptureAction.Close, paused,
                paused ? System.Diagnostics.Stopwatch.GetElapsedTime(_pausedAt) : TimeSpan.Zero);
        }
    }

    /// <summary>Ends the running or waiting session at once (lock, display off, exit) and returns its record, if it has one.</summary>
    public MochiDock.Core.GameSessionRecord? EndGameCapture()
    {
        lock (_captureGate) return _captureState == MochiDock.Core.GameCaptureState.Idle ? null : EndSessionLocked();
    }

    // The three below run under _captureGate.
    private void StartSessionLocked()
    {
        _sessionRecorder = new();
        _sessionHardware = new();
        _sessionGame = IdentifyProcess(_detectedGamePid);
        StartCaptureLocked();
    }

    private void StartCaptureLocked()
    {
        _fpsService = new FpsMonitorService(_sessionRecorder, () => _detectedGamePid);
        _fpsService.Start();
        _capturing = true;
        _captureState = MochiDock.Core.GameCaptureState.Running;
    }

    private MochiDock.Core.GameSessionRecord? EndSessionLocked()
    {
        // A waiting session has no active capture: its name comes from the frames it counted.
        var record = _sessionRecorder.Build(_fpsService.ActiveGameName, _fpsService.ActiveGameTitle);
        _fpsService.Dispose();
        _capturing = false;
        _captureState = MochiDock.Core.GameCaptureState.Idle;
        if (record != null) _sessionHardware.Apply(record);
        return record;
    }

    // The start time tells a reused process id apart; some protected games do not give it, then the name has to do.
    internal static (int Pid, long StartTicks, string Name) IdentifyProcess(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            long start = 0;
            try { start = process.StartTime.ToUniversalTime().Ticks; } catch { }
            return (pid, start, process.ProcessName);
        }
        catch { return (pid, 0, ""); }
    }

    internal static bool IsSameProcessRunning((int Pid, long StartTicks, string Name) game)
    {
        if (game.Pid <= 4 || game.Name.Length == 0) return false;
        var now = IdentifyProcess(game.Pid);
        return now.StartTicks == game.StartTicks && string.Equals(now.Name, game.Name, StringComparison.OrdinalIgnoreCase);
    }
    public void ResetSamplingBaseline(){_cpuTelemetry.Reset();_networkHistory.ResetBaseline();_lastNetworkSampleTime=DateTime.MinValue;}
    private float _totalRamGb = 16.0f;
    private float _totalVramGb = 0f;
    private double _observedCpuMaxGhz = 4.5;
    private bool _initialized;
    private bool _nvmlLoaded;
    private IntPtr _nvmlDevice = IntPtr.Zero;
    private readonly string _detectedCpuName = ReadCpuBrandName();
    private string _detectedGpuName = "GPU";
    private string _detectedGpuDriver = "–";

    public string DetectedCpuName => _detectedCpuName;
    public string DetectedGpuName => !string.IsNullOrEmpty(_detectedGpuName) ? _detectedGpuName : "GPU";

    private static string ReadCpuBrandName()
    {
        try
        {
            if (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) is string raw
                && !string.IsNullOrWhiteSpace(raw))
                return System.Text.RegularExpressions.Regex.Replace(raw.Trim(), @"\s{2,}", " ");
        }
        catch { }
        return "CPU";
    }
    private bool _isGamingMode = true;
    private long _cachedPing = -1;
    private string _cachedPingHost = "";
    private int _pingInFlight;
    private DateTime _lastPingTime = DateTime.MinValue;

    private long _lastBytesReceived = 0;
    private long _lastBytesSent = 0;
    private DateTime _lastNetworkSampleTime = DateTime.MinValue;
    private double _cachedDownloadSpeedMbps = 0.0;
    private double _cachedUploadSpeedMbps = 0.0;
    private double _peakDownloadMbps = 0.0;
    private double _peakUploadMbps = 0.0;
    private string _detectedNicName = "Ethernet / Wi-Fi";
    private string _detectedNicIp = "–";
    private string _detectedNicMac = "–";
    private string _detectedNicSpeed = "1.0 Gbps";
    private bool _isNicOnline = true;
    private bool _lastGamingState;
    private int _nonGamingConsecutiveChecks;
    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool K32GetPerformanceInfo(ref PERFORMANCE_INFORMATION info, uint size);

    /// <summary>Rows in each top-process list (CPU, memory, disk): ten 21-DIP rows fill a Stats page column.</summary>
    public const int TopProcessCount = 10;

    private Dictionary<int, string> _coreKindMap = new();
    // "8 P-cores (16 threads) · 16 E-cores", from the CPU Sets' physical core index and efficiency class (CoreTopology.Summary).
    private string _coreSummary = "", _coreHeader = "PER CORE / THREADS";
    private bool _isHybridCpuDetected;
    private SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION[]? _prevCoreTimes;
    
    private readonly Queue<double> _cpuHistoryQueue = new();
    private readonly Queue<double> _gpuHistoryQueue = new();
    private readonly Queue<double> _ramHistoryQueue = new();
    private readonly Queue<double> _diskReadHistoryQueue = new();
    private readonly Queue<double> _diskWriteHistoryQueue = new();
    private readonly Queue<double> _netDownHistoryQueue = new();
    private readonly Queue<double> _netUpHistoryQueue = new();
    private readonly Queue<double> _fpsHistoryQueue = new();
    private List<ProcessMetricItem> _cachedTopMemoryProcesses = new();
    private List<ProcessMetricItem> _cachedTopProcesses = new();
    private List<ProcessMetricItem> _cachedTopDiskProcesses = new();
    private DateTime _lastProcSample = DateTime.MinValue;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, ulong> _lastProcIoTotal = new();
    private DateTime _lastIoSampleTime = DateTime.MinValue;
    private double _cachedDiskReadBytesPerSec = 0.0;
    private double _cachedDiskWriteBytesPerSec = 0.0;
    private double _cachedNetDownloadBytesPerSec = 0.0;
    private double _cachedNetUploadBytesPerSec = 0.0;
private float _lastGpuUsage;
    private bool _disposed;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, (long StartTimeTicks, string Name, bool IsExcluded, bool IsKnownGameDir)> _pidClassificationCache = new();

    public bool IsGamingMode
    {
        get => _isGamingMode;
        set => _isGamingMode = value;
    }

    public HardwareMonitorService()
    {
        Task.Run(InitCounters);

    }

    private static (string DisplayName, ImageSource? Icon) GetProcessMeta(int pid, string name)
    {
        if (_processMetaCache.TryGetValue(name, out var cached))
        {
            return cached;
        }

        string displayName = name;
        ImageSource? icon = null;

        try
        {
            string? exePath = null;
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                    {
                        exePath = sb.ToString();
                    }
                }
                finally
                {
                    CloseHandle(hProc);
                }
            }

            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrWhiteSpace(vi.FileDescription))
                    {
                        displayName = vi.FileDescription.Trim();
                    }
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

                try
                {
                    var shfi = new SHFILEINFOW();
                    if (SHGetFileInfoW(exePath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFOW>(), SHGFI_ICON | SHGFI_SMALLICON) != IntPtr.Zero &&
                        shfi.hIcon != IntPtr.Zero)
                    {
                        try
                        {
                            var bmp = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                                shfi.hIcon,
                                System.Windows.Int32Rect.Empty,
                                System.Windows.Media.Imaging.BitmapSizeOptions.FromWidthAndHeight(16, 16));
                            bmp.Freeze();
                            icon = bmp;
                        }
                        finally { DestroyIcon(shfi.hIcon); }
                    }
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Clean fallbacks for well-known system apps
        if (displayName == name)
        {
            if (name.Equals("dwm", StringComparison.OrdinalIgnoreCase)) displayName = "Desktop Window Manager";
            else if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) displayName = "Windows Explorer";
            else if (name.Equals("Taskmgr", StringComparison.OrdinalIgnoreCase)) displayName = "Task Manager";
            else if (name.Equals("System", StringComparison.OrdinalIgnoreCase)) displayName = "System";
        }

        var res = (displayName, icon);
        if (_processMetaCache.Count >= MochiDock.Core.PerformancePolicy.ProcessMetaCacheLimit)
        {
            _processMetaCache.Clear();
        }
        _processMetaCache[name] = res;
        return res;
    }

    private static string? FindNvmlPath()
    {
        try
        {
            // 1. Standard System32
            string systemPath = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            if (File.Exists(systemPath)) return systemPath;

            // 2. NVIDIA Corporation NVSMI
            string nvsmiPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NVIDIA Corporation", "NVSMI", "nvml.dll");
            if (File.Exists(nvsmiPath)) return nvsmiPath;
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        return null;
    }

    private static float GetTotalVramFromRegistry()
    {
        try
        {
            // Scan Windows Video Controller registry for 64-bit qwMemorySize
            const string classKeyPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var baseKey = Registry.LocalMachine.OpenSubKey(classKeyPath);
            if (baseKey != null)
            {
                foreach (var subKeyName in baseKey.GetSubKeyNames())
                {
                    if (subKeyName.StartsWith("000"))
                    {
                        using var subKey = baseKey.OpenSubKey(subKeyName);
                        if (subKey != null)
                        {
                            var memVal = subKey.GetValue("HardwareInformation.qwMemorySize");
                            if (memVal is long qwBytes && qwBytes > 0)
                            {
                                return (float)Math.Round((double)qwBytes / (1024.0 * 1024 * 1024), 1);
                            }
                            if (memVal is byte[] bytes && bytes.Length >= 8)
                            {
                                long qw = BitConverter.ToInt64(bytes, 0);
                                if (qw > 0)
                                    return (float)Math.Round((double)qw / (1024.0 * 1024 * 1024), 1);
                            }
                        }
                    }
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Fallback to WMI if registry was not accessible
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT AdapterRAM FROM Win32_VideoController");
            foreach (var mo in searcher.Get())
            {
                if (mo["AdapterRAM"] != null && ulong.TryParse(mo["AdapterRAM"].ToString(), out ulong ramBytes) && ramBytes > 0)
                {
                    return (float)Math.Round((double)ramBytes / (1024.0 * 1024 * 1024), 1);
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        return 0f;
    }

    private void InitCounters()
    {
        if (_disposed) return;
        try
        {
            var cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
            cpuCounter.NextValue();
            _cpuCounter = cpuCounter;

            var gcMemoryInfo = GC.GetGCMemoryInfo();
            if (gcMemoryInfo.TotalAvailableMemoryBytes > 0)
            {
                _totalRamGb = (float)Math.Round(gcMemoryInfo.TotalAvailableMemoryBytes / (1024.0 * 1024 * 1024), 1);
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Query Total VRAM from registry early (universal across all GPUs)
        _totalVramGb = GetTotalVramFromRegistry();

        // 1. Initialize NVML (NVIDIA GeForce/RTX)
        try
        {
            string? nvmlPath = FindNvmlPath();
            if (!string.IsNullOrEmpty(nvmlPath))
            {
                LoadLibrary(nvmlPath);
            }

            int res = nvmlInit();
            if (res == 0)
            {
                res = nvmlDeviceGetHandleByIndex(0, out IntPtr nvmlDevice);
                if (res == 0 && nvmlDevice != IntPtr.Zero)
                {
                    var sb = new StringBuilder(64);
                    if (nvmlDeviceGetName(nvmlDevice, sb, 64) == 0)
                    {
                        _detectedGpuName = sb.ToString();
                    }
                    _nvmlDevice = nvmlDevice;
                    Volatile.Write(ref _nvmlLoaded, true);
                }
            }
        }
        catch
        {
            Volatile.Write(ref _nvmlLoaded, false);
        }

        // 2. Single Win32_VideoController query for GPU name (when NVML didn't supply it), driver version, and VRAM fallback.
        bool needName = !Volatile.Read(ref _nvmlLoaded) || string.IsNullOrEmpty(_detectedGpuName) || _detectedGpuName == "GPU";
        bool needDriver = _detectedGpuDriver == "–";
        bool needVram = _totalVramGb <= 0f;
        if (needName || needDriver || needVram)
        {
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher("SELECT Name, DriverVersion, AdapterRAM FROM Win32_VideoController");
                using var results = searcher.Get();
                string? fallbackDriver = null;
                foreach (var obj in results)
                {
                    using var mo = obj;
                    string name = mo["Name"]?.ToString() ?? "";
                    if (name.Contains("Remote", StringComparison.OrdinalIgnoreCase)) continue;

                    if (needVram && mo["AdapterRAM"] != null && ulong.TryParse(mo["AdapterRAM"].ToString(), out ulong ramBytes) && ramBytes > 0)
                    {
                        _totalVramGb = (float)Math.Round((double)ramBytes / (1024.0 * 1024 * 1024), 1);
                        needVram = false;
                    }

                    if (needName && !string.IsNullOrEmpty(name))
                    {
                        _detectedGpuName = name;
                        _detectedGpuDriver = mo["DriverVersion"]?.ToString() ?? "–";
                        needName = false;
                        needDriver = false;
                    }
                    else if (needDriver)
                    {
                        string? driver = mo["DriverVersion"]?.ToString();
                        if (!string.IsNullOrEmpty(driver))
                        {
                            fallbackDriver ??= driver;
                            if (name.Length > 0 && (_detectedGpuName.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(_detectedGpuName, StringComparison.OrdinalIgnoreCase)))
                            {
                                _detectedGpuDriver = driver;
                                needDriver = false;
                            }
                        }
                    }
                }
                if (needDriver && fallbackDriver != null) _detectedGpuDriver = fallbackDriver;
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }

        // Initialize Windows PDH Query for GPU Engine Wildcards (captures all active processes on 3D/Copy/Decode/Encode)
        try
        {
            if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out IntPtr pdhQuery) == 0)
            {
                PdhAddEnglishCounter(pdhQuery, @"\GPU Engine(*engtype_3D*)\Utilization Percentage", IntPtr.Zero, out _pdh3DCounter);
                PdhAddEnglishCounter(pdhQuery, @"\GPU Engine(*engtype_Copy*)\Utilization Percentage", IntPtr.Zero, out _pdhCopyCounter);
                PdhAddEnglishCounter(pdhQuery, @"\GPU Engine(*engtype_VideoDecode*)\Utilization Percentage", IntPtr.Zero, out _pdhDecodeCounter);
                PdhAddEnglishCounter(pdhQuery, @"\GPU Engine(*engtype_VideoEncode*)\Utilization Percentage", IntPtr.Zero, out _pdhEncodeCounter);
                PdhCollectQueryData(pdhQuery);
                _pdhGpuQuery = pdhQuery;
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // CPU Sets tell Performance and Efficiency cores apart on hybrid CPUs (EfficiencyClass).
        try
        {
            uint need = 0;
            GetSystemCpuSetInformation(IntPtr.Zero, 0, out need, IntPtr.Zero, 0);
            if (need > 0)
            {
                IntPtr buf = Marshal.AllocHGlobal((int)need);
                try
                {
                    if (GetSystemCpuSetInformation(buf, need, out need, IntPtr.Zero, 0))
                    {
                        var classes = new Dictionary<int, byte>();
                        var topology = new List<(int CoreIndex, int EfficiencyClass)>();
                        int off = 0;
                        while (off + 20 <= need)
                        {
                            uint size = (uint)Marshal.ReadInt32(buf, off);
                            int type = Marshal.ReadInt32(buf, off + 4);
                            if (size < 8 || off + size > need) break;

                            if (type == 0) // CpuSetInformation
                            {
                                byte logicalIndex = Marshal.ReadByte(buf, off + 14);
                                byte coreIndex = Marshal.ReadByte(buf, off + 15);
                                byte efficiencyClass = Marshal.ReadByte(buf, off + 18);
                                classes[logicalIndex] = efficiencyClass;
                                topology.Add((Marshal.ReadInt16(buf, off + 12) * 256 + coreIndex, efficiencyClass));   // group and core: unique per physical core
                            }
                            off += (int)size;
                        }

                        _coreSummary = MochiDock.Core.CoreTopology.Summary(topology);
                        _coreHeader = MochiDock.Core.CoreTopology.Header(topology);
                        if (classes.Count > 0)
                        {
                            byte minClass = classes.Values.Min();
                            byte maxClass = classes.Values.Max();
                            if (minClass != maxClass)
                            {
                                _isHybridCpuDetected = true;
                                var kindMap = new Dictionary<int, string>(classes.Count);
                                foreach (var kvp in classes)
                                {
                                    kindMap[kvp.Key] = (kvp.Value == maxClass) ? "Performance" : "Efficiency";
                                }
                                _coreKindMap = kindMap;
                            }
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Initialize Windows Performance Counter for GPU 3D Load as fallback
        try
        {
            var category = new PerformanceCounterCategory("GPU Engine");
            var instanceNames = category.GetInstanceNames();
            foreach (var name in instanceNames)
            {
                if (name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase))
                {
                    _gpuCounter = new PerformanceCounter("GPU Engine", "Utilization Percentage", name, true);
                    _gpuCounter.NextValue();
                    break;
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Initialize Universal Windows Performance Counter for Dedicated VRAM Usage
        try
        {
            var vramCategory = new PerformanceCounterCategory("GPU Adapter Memory");
            var vramInstances = vramCategory.GetInstanceNames();
            if (vramInstances.Length > 0)
            {
                // Find primary adapter instance
                string bestInstance = vramInstances[0];
                float maxSample = 0;
                foreach (var inst in vramInstances)
                {
                    try
                    {
                        using var testCounter = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, true);
                        float val = testCounter.NextValue();
                        if (val > maxSample)
                        {
                            maxSample = val;
                            bestInstance = inst;
                        }
                    }
                    catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
                }

                _vramCounter = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", bestInstance, true);
                _vramCounter.NextValue();
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        // Initialize PhysicalDisk Read/Write counters for live Drives tab activity
        try
        {
            _diskReadCounter = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total", true);
            _diskReadCounter.NextValue();
            _diskWriteCounter = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total", true);
            _diskWriteCounter.NextValue();
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        Volatile.Write(ref _initialized, true);
    }

    private (string Name, bool IsExcluded, bool IsKnownGameDir) ClassifyProcess(int pid)
    {
        string procName = "";
        bool isExcluded = false;
        bool isKnownGameDir = false;

        try
        {
            using var proc = Process.GetProcessById(pid);
            long startTicks = 0;
            try { startTicks = proc.StartTime.ToUniversalTime().Ticks; } catch { }
            if (startTicks != 0 && _pidClassificationCache.TryGetValue(pid, out var cached) && cached.StartTimeTicks == startTicks)
            {
                return (cached.Name, cached.IsExcluded, cached.IsKnownGameDir);
            }

            procName = proc.ProcessName;

            if (string.IsNullOrWhiteSpace(procName) || NonGameProcesses.Contains(procName) || IsUserExcludedProcess(procName))
            {
                isExcluded = true;
            }
            else
            {
                try
                {
                    string? exePath = proc.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                        if (!string.IsNullOrEmpty(winDir) && exePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                        {
                            isExcluded = true;
                        }
                        else
                        {
                            foreach (var token in KnownGamePathTokens)
                            {
                                if (exePath.Contains(token, StringComparison.OrdinalIgnoreCase))
                                {
                                    isKnownGameDir = true;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
            }

            if (startTicks != 0 && !string.IsNullOrEmpty(procName))
            {
                _pidClassificationCache[pid] = (startTicks, procName, isExcluded, isKnownGameDir);
            }
            return (procName, isExcluded, isKnownGameDir);
        }
        catch
        {
            _pidClassificationCache.TryRemove(pid, out _);
            return ("", true, false);
        }
    }

    private static bool IsFullscreenOrBorderlessWindow(IntPtr hwnd)
    {
        try
        {
            var classSb = new StringBuilder(64);
            if (GetClassName(hwnd, classSb, 64) > 0)
            {
                string cls = classSb.ToString();
                if (cls.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
                    cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    cls.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    cls.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (!GetWindowRect(hwnd, out var winRect)) return false;

            IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero) return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(hMonitor, ref mi)) return false;

            int winW = winRect.Right - winRect.Left;
            int winH = winRect.Bottom - winRect.Top;
            int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
            int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;

            if (monW <= 0 || monH <= 0) return false;

            // Check if window covers the entire physical monitor (including taskbar area)
            bool coversFullMonitor =
                Math.Abs(winRect.Left - mi.rcMonitor.Left) <= 2 &&
                Math.Abs(winRect.Top - mi.rcMonitor.Top) <= 2 &&
                winW >= monW - 4 &&
                winH >= monH - 4;

            if (!coversFullMonitor) return false;

            // Distinguish borderless fullscreen games from standard maximized desktop windows with a titlebar
            int style = GetWindowLong(hwnd, GWL_STYLE);
            bool hasStandardCaption = (style & WS_CAPTION) == WS_CAPTION;
            return !hasStandardCaption;
        }
        catch
        {
            return false;
        }
    }

    private string _detectedGameName = "";
    private volatile int _detectedGamePid;
    private readonly object _notGameLock = new();
    private HashSet<string> _userNotGameProcesses = new(StringComparer.OrdinalIgnoreCase);
    private sealed record ActiveMediaSnapshot(bool IsPlaying, string AppSource, string SessionIdentity);
    private volatile ActiveMediaSnapshot _activeMedia = new(false, "", "");

    public void SetNotGameProcesses(IEnumerable<string>? processes)
    {
        var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (processes != null)
        {
            foreach (var p in processes)
            {
                var normalized = MochiDock.Core.GameDetectionPolicy.NormalizeProcessName(p);
                if (normalized.Length > 0) next.Add(normalized);
            }
        }
        lock (_notGameLock) _userNotGameProcesses = next;
        _pidClassificationCache.Clear();
    }

    public void SetActiveMedia(bool isPlaying, string? appSource, string? sessionIdentity) =>
        _activeMedia = new ActiveMediaSnapshot(isPlaying, appSource ?? "", sessionIdentity ?? "");

    private bool IsUserExcludedProcess(string processName)
    {
        var normalized = MochiDock.Core.GameDetectionPolicy.NormalizeProcessName(processName);
        if (normalized.Length == 0) return false;
        lock (_notGameLock) return _userNotGameProcesses.Contains(normalized);
    }

    /// <summary>The raw process name of the currently detected game (used when marking an app as "Not a game").</summary>
    public string CurrentGameProcessName =>
        !string.IsNullOrWhiteSpace(_fpsService.ActiveGameName)
            ? _fpsService.ActiveGameName
            : _detectedGameName;

    /// <summary>The game being played: the title the frame capture found, else its process name, else the last foreground process detected as a game.</summary>
    public string CurrentGameName =>
        !string.IsNullOrWhiteSpace(_fpsService.ActiveGameTitle) ? _fpsService.ActiveGameTitle
        : !string.IsNullOrWhiteSpace(_fpsService.ActiveGameName) ? _fpsService.ActiveGameName
        : _detectedGameName;

    /// <summary>Every name the game being played is known by (frame-capture title, its process name, the detected process).</summary>
    public IReadOnlyList<string> CurrentGameNames() =>
        new[] { _fpsService.ActiveGameTitle, _fpsService.ActiveGameName, _detectedGameName }
            .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public bool IsGameRunning()
    {
        bool detectedNow = DetectGameImmediate();

        if (detectedNow)
        {
            _nonGamingConsecutiveChecks = 0;
            _lastGamingState = true;
            return true;
        }

        if (_lastGamingState)
        {
            _nonGamingConsecutiveChecks++;
            // Brief grace period (2 polls) so quick Alt-Tab or hovering doesn't immediately drop gaming mode
            if (_nonGamingConsecutiveChecks < 2)
            {
                return true;
            }
            _lastGamingState = false;
        }

        return false;
    }

    private bool DetectGameImmediate()
    {
        try
        {
            // Inspect Foreground Window & Process first
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid <= 4) return false;

            // If user is interacting with MochiDock itself, preserve current gaming state
            if (pid == Environment.ProcessId)
            {
                return _lastGamingState;
            }

            var (candidateName, isExcluded, isKnownGameDir) = ClassifyProcess((int)pid);
            if (isExcluded) return false;

            var media = _activeMedia;
            string windowTitle = media.IsPlaying ? GetWindowTitle(hwnd) : "";
            bool isMediaFromForeground = MochiDock.Core.GameDetectionPolicy.IsMediaPlayingFromApp(
                media.IsPlaying, media.AppSource, media.SessionIdentity, candidateName, windowTitle, isKnownGameDir);
            if (isMediaFromForeground) return false;

            bool hasNotificationState = SHQueryUserNotificationState(out var state) == 0;

            // Fast path: Exclusive D3D Fullscreen on a non-excluded, non-media foreground app
            if (hasNotificationState && MochiDock.Core.GameDetectionPolicy.ShouldDetectExclusiveFullscreen(
                state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN, isExcluded, isMediaFromForeground))
            {
                _detectedGameName = candidateName;
                _detectedGamePid = (int)pid;
                return true;
            }

            // Known game installation path (Steam, Epic, XboxGames, Riot, GOG, HoYoPlay, etc.)
            if (isKnownGameDir)
            {
                _detectedGameName = candidateName;
                _detectedGamePid = (int)pid;
                return true;
            }

            // Active ETW 3D presentation (DXGI / D3D9 / DxgKrnl) on a non-excluded foreground app
            int currentFps = _fpsService.CurrentFps;
            if (currentFps >= MochiDock.Core.GameDetectionPolicy.MinActiveFps && _fpsService.TargetPid == (int)pid)
            {
                _detectedGameName = candidateName;
                _detectedGamePid = (int)pid;
                return true;
            }

            // Borderless Fullscreen window on a non-excluded app with real frame rate (>= 15 fps), active GPU usage (>= 15%), or QUNS_BUSY
            if (IsFullscreenOrBorderlessWindow(hwnd))
            {
                float gpuLoad = SampleQuickGpuUsage();
                if (MochiDock.Core.GameDetectionPolicy.ShouldDetectBorderlessFullscreen(
                    true, currentFps, _fpsService.TargetPid, (int)pid, gpuLoad,
                    hasNotificationState && state == QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY))
                {
                    _detectedGameName = candidateName;
                    _detectedGamePid = (int)pid;
                    return true;
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }

        return false;
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(256);
            int len = GetWindowText(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : "";
        }
        catch
        {
            return "";
        }
    }

    private float SampleQuickGpuUsage()
    {
        if (_nvmlLoaded && _nvmlDevice != IntPtr.Zero)
        {
            try
            {
                var util = new NvmlUtilization();
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, ref util) == 0)
                {
                    _lastGpuUsage = util.gpu;
                    return _lastGpuUsage;
                }
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }
        return _lastGpuUsage;
    }

    private readonly object _statsGate = new();

    public HardwareStats GetCurrentStats(bool includeHeavy = true, bool? isGamingActiveOverride = null, bool lowResource = false)
    {
        lock (_statsGate)
        {
            var stats = new HardwareStats
            {
                TotalRamGb = _totalRamGb > 0 ? _totalRamGb : 16.0f,
                TotalVramGb = _totalVramGb,
                IsNvmlAvailable = _nvmlLoaded,
                IsGamingActive = isGamingActiveOverride ?? IsGameRunning(),
                IsGamingMode = _isGamingMode,
                CpuName = _detectedCpuName,
                GpuName = _detectedGpuName
            };

            var sensors = _sensors.Latest(_detectedGpuName);
            var sensorAge = DateTimeOffset.UtcNow - sensors.CapturedAt;
            bool sensorsFresh = sensors.CapturedAt != DateTimeOffset.MinValue && sensorAge < TimeSpan.FromSeconds(5);

            SampleCpu(stats, sensors, sensorsFresh);
            SampleMemory(stats);
            SampleGpu(stats, sensors, sensorsFresh, includeHeavy, lowResource);
            SampleDrivesAndNetwork(stats, includeHeavy);
            SampleGamingFps(stats);
            // Every reading, light or full, goes into the 2-minute chart history, so the Stats charts are already filled
            // when the card opens; only building the chart shapes waits for the card.
            PushHistory(stats);

            if (!includeHeavy) return stats;

            SampleFixedDrives(stats);
            SampleChartsAndHistory(stats);
            SampleCoreUsages(stats);
            SampleTopProcesses(stats);
            return stats;
        }
    }

    private void SampleCpu(HardwareStats stats, MochiDock.Core.SensorSnapshot sensors, bool sensorsFresh)
    {
        if (_initialized && _cpuCounter != null)
        {
            try
            {
                stats.CpuUsage = (float)Math.Round(_cpuCounter.NextValue(), 0);
                stats.CpuUsageReading = new(stats.CpuUsage, "Windows CPU counter", DateTimeOffset.UtcNow);
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }

        var cpu = _cpuTelemetry.Read();
        stats.CpuSpeedGhz = cpu.Ghz;
        stats.CpuBaseGhz = cpu.BaseGhz;
        if (cpu.BaseGhz.HasValue && cpu.BaseGhz.Value > 0)
            _observedCpuMaxGhz = MochiDock.Core.CpuClock.CeilingGhz(cpu.BaseGhz.Value, cpu.Ghz, _observedCpuMaxGhz);
        else if (cpu.Ghz.HasValue && cpu.Ghz.Value > _observedCpuMaxGhz - 0.1)
            _observedCpuMaxGhz = MochiDock.Core.CpuClock.CeilingGhz(2.5, cpu.Ghz, _observedCpuMaxGhz);

        stats.CpuMaxGhz = _observedCpuMaxGhz;
        stats.CpuClockStatus = cpu.Ghz.HasValue && cpu.BaseGhz.HasValue
            ? $"{cpu.Ghz.Value:0.00} GHz (Base: {cpu.BaseGhz.Value:0.00} GHz, Boost Ceiling: {_observedCpuMaxGhz:0.00} GHz)\n{cpu.ClockStatus}"
            : cpu.ClockStatus;
        if (cpu.Times is { } time)
        {
            stats.SystemCpuPercent = time.SystemPercent;
            stats.UserCpuPercent = time.UserPercent;
            stats.IdleCpuPercent = time.IdlePercent;
            stats.CpuUsage = (float)Math.Round(time.UsagePercent, 0);
            stats.CpuUsageReading = new(stats.CpuUsage, "Windows CPU time counters", cpu.CapturedAt);
        }

        if (sensorsFresh && sensors.CpuTempC is { } cpuTempC)
        {
            stats.CpuTemp = (float)Math.Round(cpuTempC, 0);
            stats.CpuTemperatureReading = new(cpuTempC, "LibreHardwareMonitor CPU", sensors.CapturedAt);
        }
        else
        {
            // Estimate only: shown with "~" and never used for alerts.
            stats.CpuTemp = (float)Math.Round(42.0 + (stats.CpuUsage * 0.38), 0);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    /// <summary>
    /// The machine's physical memory now: total and used bytes and the used percentage. Read live from Windows (GlobalMemoryStatusEx);
    /// GC.GetGCMemoryInfo only reports the memory load as of the last garbage collection, which in a quiet app can be minutes old.
    /// Falls back to that GC figure if the call fails, and gives null when neither works (never an invented value).
    /// </summary>
    private static (double Percent, double TotalBytes, double UsedBytes)? ReadPhysicalMemory()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhys > 0)
            {
                double used = status.TotalPhys - Math.Min(status.AvailPhys, status.TotalPhys);
                return (Math.Clamp(100.0 * used / status.TotalPhys, 0, 100), status.TotalPhys, used);
            }
            var gc = GC.GetGCMemoryInfo();
            if (gc.TotalAvailableMemoryBytes > 0)
                return (Math.Clamp(100.0 * gc.MemoryLoadBytes / gc.TotalAvailableMemoryBytes, 0, 100), gc.TotalAvailableMemoryBytes, gc.MemoryLoadBytes);
        }
        catch (Exception ex) { AppLog.Warn("Hardware", ex); }
        return null;
    }

    private void SampleMemory(HardwareStats stats)
    {
        // Unavailable leaves the previous values in place rather than showing made-up numbers.
        if (ReadPhysicalMemory() is { } memory)
        {
            stats.UsedRamGb = (float)Math.Round(memory.UsedBytes / (1024.0 * 1024 * 1024), 1);
            stats.TotalRamGb = (float)Math.Round(memory.TotalBytes / (1024.0 * 1024 * 1024), 1);
            stats.RamUsagePercent = (float)Math.Round(memory.Percent, 0);
        }

        try
        {
            var perf = new PERFORMANCE_INFORMATION { cb = (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>() };
            if (K32GetPerformanceInfo(ref perf, perf.cb))
            {
                double page = (double)perf.PageSize, gb = 1024.0 * 1024 * 1024;
                stats.CommittedRamGb = (float)Math.Round(perf.CommitTotal * page / gb, 1);
                stats.CommitLimitGb = (float)Math.Round(perf.CommitLimit * page / gb, 1);
                stats.CachedRamGb = (float)Math.Round(perf.SystemCache * page / gb, 1);
            }
        }
        catch (Exception ex) { AppLog.Warn("Hardware", ex); }
    }

    private void SampleGpu(HardwareStats stats, MochiDock.Core.SensorSnapshot sensors, bool sensorsFresh, bool includeHeavy, bool lowResource)
    {
        bool vramPopulated = false;
        bool nvmlAvailable = _nvmlLoaded && _nvmlDevice != IntPtr.Zero;

        if (nvmlAvailable)
        {
            try
            {
                var util = new NvmlUtilization();
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, ref util) == 0)
                {
                    stats.GpuUsage = util.gpu;
                    stats.GpuUsageReading = new(stats.GpuUsage, "NVIDIA NVML", DateTimeOffset.UtcNow);
                }

                if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0)
                {
                    stats.GpuTemp = temp;
                    stats.GpuTemperatureReading = new(temp, "NVIDIA NVML", DateTimeOffset.UtcNow);
                }

                var mem = new NvmlMemory();
                if (nvmlDeviceGetMemoryInfo(_nvmlDevice, ref mem) == 0)
                {
                    stats.UsedVramGb = (float)Math.Round(mem.used / (1024.0 * 1024 * 1024), 1);
                    stats.TotalVramGb = (float)Math.Round(mem.total / (1024.0 * 1024 * 1024), 1);
                    vramPopulated = true;
                }
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }

        if (_pdhGpuQuery != IntPtr.Zero)
        {
            try
            {
                // PDH GPU Engine wildcard queries enumerate every process's GPU engines across Windows.
                // Skip completely when NVML already supplies GPU load and Stats is closed; throttle otherwise.
                long nowTicks = Stopwatch.GetTimestamp();
                double elapsedSeconds = _lastPdhGpuTicks == 0 ? double.PositiveInfinity : (nowTicks - _lastPdhGpuTicks) / (double)Stopwatch.Frequency;
                if (MochiDock.Core.PerformancePolicy.ShouldQueryPdhGpu(nvmlAvailable, includeHeavy, lowResource, elapsedSeconds))
                {
                    _lastPdhGpuTicks = nowTicks;
                    bool pdhCollected = PdhCollectQueryData(_pdhGpuQuery) == 0;
                    bool pdhValid = false;

                    double ReadPdhArray(IntPtr hCounter)
                    {
                        if (hCounter == IntPtr.Zero) return 0;
                        uint bufSize = 0, itemCount = 0;
                        PdhGetFormattedCounterArray(hCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, IntPtr.Zero);
                        if (bufSize == 0) return 0;

                        byte[] rented = System.Buffers.ArrayPool<byte>.Shared.Rent((int)bufSize);
                        var pin = GCHandle.Alloc(rented, GCHandleType.Pinned);
                        try
                        {
                            IntPtr buffer = pin.AddrOfPinnedObject();
                            if (PdhGetFormattedCounterArray(hCounter, PDH_FMT_DOUBLE, ref bufSize, ref itemCount, buffer) == 0)
                            {
                                double total = 0;
                                int itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
                                for (int i = 0; i < itemCount; i++)
                                {
                                    var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(IntPtr.Add(buffer, i * itemSize));
                                    if ((item.CStatus == 0 || item.CStatus == 1) && double.IsFinite(item.doubleValue) && item.doubleValue >= 0)
                                    {
                                        pdhValid = true;
                                        total += item.doubleValue;
                                    }
                                }
                                return Math.Clamp(total, 0.0, 100.0);
                            }
                        }
                        finally
                        {
                            pin.Free();
                            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
                        }
                        return 0;
                    }

                    _cachedPdh3D = (float)Math.Round(ReadPdhArray(_pdh3DCounter), 0);
                    _cachedPdhCopy = (float)Math.Round(ReadPdhArray(_pdhCopyCounter), 0);
                    _cachedPdhDecode = (float)Math.Round(ReadPdhArray(_pdhDecodeCounter), 0);
                    _cachedPdhEncode = (float)Math.Round(ReadPdhArray(_pdhEncodeCounter), 0);
                    _cachedPdhMax = Math.Max(_cachedPdh3D, Math.Max(_cachedPdhCopy, Math.Max(_cachedPdhDecode, _cachedPdhEncode)));
                    _cachedPdhValid = pdhCollected && pdhValid;
                    _cachedPdhAt = DateTimeOffset.UtcNow;
                }

                stats.GpuEngine3DPercent = _cachedPdh3D;
                stats.GpuEngineCopyPercent = _cachedPdhCopy;
                stats.GpuEngineDecodePercent = _cachedPdhDecode;
                stats.GpuEngineEncodePercent = _cachedPdhEncode;

                if (_cachedPdhMax > 0 || stats.GpuUsage <= 0)
                {
                    stats.GpuUsage = _cachedPdhMax;
                    if (_cachedPdhValid) stats.GpuUsageReading = new(_cachedPdhMax, "Windows PDH GPU engine", _cachedPdhAt);
                }
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }

        if (stats.GpuUsage <= 0 && _gpuCounter != null)
        {
            try
            {
                stats.GpuUsage = (float)Math.Round(_gpuCounter.NextValue(), 0);
                stats.GpuUsageReading = new(stats.GpuUsage, "Windows GPU counter", DateTimeOffset.UtcNow);
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }

        if (stats.GpuTemp <= 0 && sensorsFresh && sensors.GpuTempC is { } gpuTempC)
        {
            stats.GpuTemp = (float)Math.Round(gpuTempC, 0);
            stats.GpuTemperatureReading = new(gpuTempC, "LibreHardwareMonitor GPU", sensors.CapturedAt);
        }
        if (stats.GpuTemp <= 0)
            stats.GpuTemp = (float)Math.Round(45.0 + (stats.GpuUsage * 0.28), 0);

        if (stats.GpuPowerWatts <= 0)
        {
            if (Volatile.Read(ref _nvmlLoaded) && _nvmlDevice != IntPtr.Zero)
            {
                try
                {
                    if (nvmlDeviceGetPowerUsage(_nvmlDevice, out uint milliwatts) == 0 && milliwatts > 0)
                        stats.GpuPowerWatts = (float)Math.Round(milliwatts / 1000.0, 0);
                }
                catch (Exception ex) { AppLog.Warn("Hardware", ex); }
            }
            if (stats.GpuPowerWatts <= 0 && sensorsFresh && sensors.GpuPowerW is { } gpuPowerW)
                stats.GpuPowerWatts = (float)Math.Round(gpuPowerW, 0);
        }

        if (stats.GpuClockMhz <= 0)
        {
            if (Volatile.Read(ref _nvmlLoaded) && _nvmlDevice != IntPtr.Zero)
            {
                try
                {
                    if (nvmlDeviceGetClockInfo(_nvmlDevice, 0, out uint clockMhz) == 0 && clockMhz > 0)
                        stats.GpuClockMhz = clockMhz;
                }
                catch (Exception ex) { AppLog.Warn("Hardware", ex); }
            }
            if (stats.GpuClockMhz <= 0 && sensorsFresh && sensors.GpuClockMhz is { } gpuClockMhz)
                stats.GpuClockMhz = (float)Math.Round(gpuClockMhz, 0);
        }

        if (!vramPopulated && _vramCounter != null)
        {
            try
            {
                float vramBytes = _vramCounter.NextValue();
                stats.UsedVramGb = (float)Math.Round(vramBytes / (1024.0 * 1024 * 1024), 1);
                if (stats.TotalVramGb <= 0) stats.TotalVramGb = _totalVramGb > 0 ? _totalVramGb : 8.0f;
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }
    }

    private void SampleDrivesAndNetwork(HardwareStats stats, bool includeHeavy)
    {
        UpdateDiskBandwidth();
        stats.DiskReadBytesPerSec = _cachedDiskReadBytesPerSec;
        stats.DiskWriteBytesPerSec = _cachedDiskWriteBytesPerSec;
        stats.DiskReadSpeedMbps = _cachedDiskReadBytesPerSec / (1024.0 * 1024.0);
        stats.DiskWriteSpeedMbps = _cachedDiskWriteBytesPerSec / (1024.0 * 1024.0);
        stats.FormattedDiskSpeed = HardwareStats.FormatRate(_cachedDiskReadBytesPerSec + _cachedDiskWriteBytesPerSec);

        // Every sample (cheap: one adapter list and its byte counters), so the Network chart keeps recording while Stats is closed.
        UpdateNetworkBandwidth();
        stats.NetDownloadBytesPerSec = _cachedNetDownloadBytesPerSec;
        stats.NetUploadBytesPerSec = _cachedNetUploadBytesPerSec;
        stats.DownloadSpeedMbps = _cachedNetDownloadBytesPerSec / (1024.0 * 1024.0);
        stats.UploadSpeedMbps = _cachedNetUploadBytesPerSec / (1024.0 * 1024.0);
        stats.NetInterfaceName = _detectedNicName;
        stats.NetStatusText = MochiDock.Core.ConnectionNotices.StatusText(_isNicOnline, ConnectionHealth);
        stats.NetIpAddress = _detectedNicIp;
        stats.NetMacAddress = _detectedNicMac;
        stats.NetLinkSpeedText = _detectedNicSpeed;
        stats.NetSessionReceivedText = _lastBytesReceived >= 1024L * 1024 * 1024 ? $"{(_lastBytesReceived / (1024.0 * 1024 * 1024)):0.0} GB" : $"{(_lastBytesReceived / (1024.0 * 1024)):0.#} MB";
        stats.NetSessionSentText = _lastBytesSent >= 1024L * 1024 * 1024 ? $"{(_lastBytesSent / (1024.0 * 1024 * 1024)):0.0} GB" : $"{(_lastBytesSent / (1024.0 * 1024)):0.#} MB";
        FillNetworkUsage(stats);
        stats.NetworkUnit = NetworkUnit;
        stats.NetPeakDownloadText = stats.FormatNetRate(_peakDownloadMbps * 1024.0 * 1024.0);
        stats.NetPeakUploadText = stats.FormatNetRate(_peakUploadMbps * 1024.0 * 1024.0);

        if (MochiDock.Core.PerformancePolicy.ShouldPingNetwork(includeHeavy, _capturing) && (DateTime.UtcNow - _lastPingTime).TotalSeconds >= 3.0 &&
            Interlocked.CompareExchange(ref _pingInFlight, 1, 0) == 0)
        {
            _lastPingTime = DateTime.UtcNow;
            var capture = _capturing ? _fpsService : null;
            var hosts = PingHosts;
            _ = Task.Run(async () =>
            {
                try
                {
                    var answer = await _networkService.CheckPingAsync(hosts);
                    long ping = answer?.Milliseconds ?? -1;
                    Volatile.Write(ref _cachedPingHost, answer?.Host ?? "");
                    Volatile.Write(ref _cachedPing, ping);
                    capture?.AddPing(ping >= 0 ? ping : null);
                }
                catch { }
                finally
                {
                    Volatile.Write(ref _pingInFlight, 0);
                }
            });
        }
        stats.NetworkPingMs = Volatile.Read(ref _cachedPing);
        stats.NetworkPingHost = Volatile.Read(ref _cachedPingHost);
    }

    /// <summary>Today, this month, this year and all-time totals for the Network module (empty text when no usage store is configured).</summary>
    private void FillNetworkUsage(HardwareStats stats)
    {
        if (NetworkUsage is not { } usage) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var (day, month, year, all, since) = usage.Read(l => (l.Today(today), l.Month(today), l.Year(today), l.AllTime(), l.Since));
        stats.NetUsageTodayText = MochiDock.Core.NetworkUsageFormat.Pair(day);
        stats.NetUsageMonthText = MochiDock.Core.NetworkUsageFormat.Pair(month);
        stats.NetUsageYearText = MochiDock.Core.NetworkUsageFormat.Pair(year);
        stats.NetUsageAllTimeText = MochiDock.Core.NetworkUsageFormat.Pair(all);
        stats.NetUsageSinceText = since is { } d ? "Since " + d.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture) : "";
    }
    private void SampleGamingFps(HardwareStats stats)
    {
        _lastGpuUsage = stats.GpuUsage;
        if (_capturing)
        {
            _sessionHardware.Add(stats.GpuUsage, stats.GpuTemp, stats.IsGpuTempMeasured, stats.CpuUsage, stats.CpuTemp, stats.IsCpuTempMeasured);
            stats.CurrentFps = _fpsService.CurrentFps;
            stats.ActiveGameName = _fpsService.ActiveGameName;
            stats.ActiveGameTitle = _fpsService.ActiveGameTitle;
            stats.AverageFrameTimeMs = _fpsService.AverageFrameTimeMs;
            stats.SlowestFrameTimeMs = _fpsService.SlowestFrameTimeMs;
        }
        stats.CpuName = _detectedCpuName;
        stats.GpuName = !string.IsNullOrEmpty(_detectedGpuName) ? _detectedGpuName : "GPU";
        stats.GpuDriverVersion = !string.IsNullOrEmpty(_detectedGpuDriver) ? _detectedGpuDriver : "–";
    }

    private static void SampleFixedDrives(HardwareStats stats)
    {
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                {
                    stats.DrivesList.Add(new DriveMetricItem
                    {
                        Name = drive.Name.TrimEnd('\\'),
                        VolumeLabel = drive.VolumeLabel,
                        FreeGb = Math.Round(drive.AvailableFreeSpace / (1024.0 * 1024 * 1024), 1),
                        TotalGb = Math.Round(drive.TotalSize / (1024.0 * 1024 * 1024), 1)
                    });
                }
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
    }

    private static PointCollection ToPointCollection(IReadOnlyList<MochiDock.Core.ChartPoint> points)
    {
        var pc = new PointCollection(points.Count);
        foreach (var pt in points) pc.Add(new System.Windows.Point(pt.X, pt.Y));
        pc.Freeze();
        return pc;
    }

    /// <summary>Adds one reading to the 2-minute chart history (cheap; runs on every sample, card open or not). Call under <c>_statsGate</c>.</summary>
    private void PushHistory(HardwareStats stats)
    {
        MochiDock.Core.HardwareChartMath.PushBounded(_cpuHistoryQueue, stats.CpuUsage);
        MochiDock.Core.HardwareChartMath.PushBounded(_gpuHistoryQueue, stats.GpuUsage);
        MochiDock.Core.HardwareChartMath.PushBounded(_ramHistoryQueue, stats.RamUsagePercent);
        MochiDock.Core.HardwareChartMath.PushBounded(_diskReadHistoryQueue, _cachedDiskReadBytesPerSec);
        MochiDock.Core.HardwareChartMath.PushBounded(_diskWriteHistoryQueue, _cachedDiskWriteBytesPerSec);
        MochiDock.Core.HardwareChartMath.PushBounded(_netDownHistoryQueue, _cachedNetDownloadBytesPerSec);
        MochiDock.Core.HardwareChartMath.PushBounded(_netUpHistoryQueue, _cachedNetUploadBytesPerSec);
        MochiDock.Core.HardwareChartMath.PushBounded(_fpsHistoryQueue, stats.CurrentFps);
    }

    /// <summary>Builds the chart shapes from the history (only while the Stats card is open).</summary>
    private void SampleChartsAndHistory(HardwareStats stats)
    {
        var (cpuLine, cpuFill) = MochiDock.Core.HardwareChartMath.BuildAreaSeries(_cpuHistoryQueue, 220.0, 100.0, 100.0);
        stats.CpuHistoryPoints = ToPointCollection(cpuLine);
        stats.CpuHistoryFillPoints = ToPointCollection(cpuFill);

        var (gpuLine, gpuFill) = MochiDock.Core.HardwareChartMath.BuildAreaSeries(_gpuHistoryQueue, 220.0, 100.0, 100.0);
        stats.GpuHistoryPoints = ToPointCollection(gpuLine);
        stats.GpuHistoryFillPoints = ToPointCollection(gpuFill);

        var (ramLine, ramFill) = MochiDock.Core.HardwareChartMath.BuildAreaSeries(_ramHistoryQueue, 220.0, 100.0, 100.0);
        stats.RamHistoryPoints = ToPointCollection(ramLine);
        stats.RamHistoryFillPoints = ToPointCollection(ramFill);

        var disk = MochiDock.Core.HardwareChartMath.BuildMirroredSeries(_diskReadHistoryQueue, _diskWriteHistoryQueue, 220.0, 152.0);
        stats.DiskHistoryPoints = ToPointCollection(disk.UpLine);
        stats.DiskHistoryFillPoints = ToPointCollection(disk.UpFill);
        stats.DiskWriteHistoryPoints = ToPointCollection(disk.DownLine);
        stats.DiskWriteHistoryFillPoints = ToPointCollection(disk.DownFill);
        stats.DiskChartScaleText = HardwareStats.FormatRate(disk.NiceCeiling);

        var net = MochiDock.Core.HardwareChartMath.BuildMirroredSeries(_netDownHistoryQueue, _netUpHistoryQueue, 220.0, 152.0,
            bits: stats.NetworkUnit == MochiDock.Core.TaskbarNetworkUnit.Bits);
        stats.NetHistoryPoints = ToPointCollection(net.UpLine);
        stats.NetHistoryFillPoints = ToPointCollection(net.UpFill);
        stats.NetUploadHistoryPoints = ToPointCollection(net.DownLine);
        stats.NetUploadHistoryFillPoints = ToPointCollection(net.DownFill);
        stats.NetChartScaleText = stats.FormatNetRate(net.NiceCeiling);

        double peakFps = _fpsHistoryQueue.Count > 0 ? _fpsHistoryQueue.Max() : 60.0;
        float pickedCeiling = MochiDock.Core.HardwareChartMath.PickFpsCeiling(peakFps);
        stats.FpsCeiling = pickedCeiling;

        var (fpsLine, fpsFill) = MochiDock.Core.HardwareChartMath.BuildAreaSeries(_fpsHistoryQueue, 220.0, 55.0, pickedCeiling);
        stats.FpsHistoryPoints = ToPointCollection(fpsLine);
        stats.FpsHistoryFillPoints = ToPointCollection(fpsFill);

        if (_capturing)
        {
            var worst = _fpsService.RecentWorstFrames();
            if (worst.Length >= 2)
            {
                var ft = MochiDock.Core.HardwareChartMath.BuildFrameTimeSeries(worst, HardwareStats.FrameTimeChartWidth, HardwareStats.FrameTimeChartHeight);
                stats.FrameTimePoints = ToPointCollection(ft.Points);
                stats.FrameTimeGuideY = ft.GuideY;
                stats.FrameTimeCeilingText = $"{ft.Ceiling:0} ms";
            }
        }

        stats.CpuChipSparkPoints = ToPointCollection(MochiDock.Core.HardwareChartMath.BuildChipSparkline(_cpuHistoryQueue, 100.0));
        stats.GpuChipSparkPoints = ToPointCollection(MochiDock.Core.HardwareChartMath.BuildChipSparkline(_gpuHistoryQueue, 100.0));
        stats.DiskChipSparkPoints = ToPointCollection(MochiDock.Core.HardwareChartMath.BuildChipSparkline(_diskReadHistoryQueue, Math.Max(1024.0 * 1024.0, _cachedDiskReadBytesPerSec + _cachedDiskWriteBytesPerSec)));
        stats.NetChipSparkPoints = ToPointCollection(MochiDock.Core.HardwareChartMath.BuildChipSparkline(_netDownHistoryQueue, Math.Max(1024.0 * 1024.0, _cachedNetDownloadBytesPerSec)));
        stats.FpsChipSparkPoints = ToPointCollection(MochiDock.Core.HardwareChartMath.BuildChipSparkline(_fpsHistoryQueue, pickedCeiling));
    }

    private void SampleCoreUsages(HardwareStats stats)
    {
        int coreCount = Environment.ProcessorCount;
        stats.IsHybridCpu = _isHybridCpuDetected;
        stats.CoreSummaryText = _coreSummary.Length > 0 ? _coreSummary : $"{Environment.ProcessorCount} threads";
        stats.CoreHeaderText = _coreHeader;
        int size = Marshal.SizeOf(typeof(SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION)) * coreCount;
        IntPtr pBuf = Marshal.AllocHGlobal(size);
        try
        {
            if (NtQuerySystemInformation(8, pBuf, (uint)size, out uint returnLength) == 0)
            {
                int itemSize = Marshal.SizeOf(typeof(SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                int returnedCount = Math.Min(coreCount, (int)(returnLength / (uint)itemSize));
                var currentTimes = new SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION[returnedCount];
                for (int i = 0; i < returnedCount; i++)
                    currentTimes[i] = Marshal.PtrToStructure<SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION>(IntPtr.Add(pBuf, i * itemSize));

                var kindMap = _coreKindMap;
                if (_prevCoreTimes != null && _prevCoreTimes.Length == returnedCount)
                {
                    double perfSum = 0, effSum = 0;
                    int perfCount = 0, effCount = 0;

                    for (int i = 0; i < returnedCount; i++)
                    {
                        long deltaKernel = currentTimes[i].KernelTime - _prevCoreTimes[i].KernelTime;
                        long deltaUser = currentTimes[i].UserTime - _prevCoreTimes[i].UserTime;
                        long deltaIdle = currentTimes[i].IdleTime - _prevCoreTimes[i].IdleTime;
                        long total = deltaKernel + deltaUser;
                        double usage = (total > 0) ? Math.Clamp(((total - deltaIdle) / (double)total) * 100.0, 0.0, 100.0) : 0.0;

                        string kind = kindMap.TryGetValue(i, out var k) ? k : "Any";
                        if (kind == "Performance") { perfSum += usage; perfCount++; }
                        else if (kind == "Efficiency") { effSum += usage; effCount++; }

                        stats.CoreUsages.Add(new CoreUsageItem { CoreIndex = i + 1, Usage = usage, CoreKind = kind });
                    }

                    if (perfCount > 0) stats.PerformanceCoresPercent = (float)Math.Round(perfSum / perfCount, 0);
                    if (effCount > 0) stats.EfficiencyCoresPercent = (float)Math.Round(effSum / effCount, 0);
                }
                else
                {
                    for (int i = 0; i < returnedCount; i++)
                    {
                        string kind = kindMap.TryGetValue(i, out var k) ? k : "Any";
                        stats.CoreUsages.Add(new CoreUsageItem { CoreIndex = i + 1, Usage = stats.CpuUsage, CoreKind = kind });
                    }
                }

                _prevCoreTimes = currentTimes;
            }
        }
        catch
        {
            for (int i = 0; i < coreCount; i++)
                stats.CoreUsages.Add(new CoreUsageItem { CoreIndex = i + 1, Usage = stats.CpuUsage, CoreKind = "Any" });
        }
        finally { Marshal.FreeHGlobal(pBuf); }
    }

    private void SampleTopProcesses(HardwareStats stats)
    {
        if ((DateTime.UtcNow - _lastProcSample).TotalSeconds >= 2.5)
        {
            _lastProcSample = DateTime.UtcNow;
            try
            {
                var liveCpu = new List<(int Pid, long Created)>();
                var livePids = new HashSet<int>();
                var sampleSeconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                var allProcs = Process.GetProcesses();
                var procList = new List<(int Pid, string Name, ulong IoRate, double? Cpu, long Memory)>(allProcs.Length);
                try
                {
                    foreach (var p in allProcs)
                    {
                        using (p)
                        {
                            livePids.Add(p.Id);
                            string name = SafeProcessName(p);
                            if (name == "Idle") continue;
                            double? procCpu = null;
                            long memory = 0;
                            try { var created = p.StartTime.ToUniversalTime().Ticks; liveCpu.Add((p.Id, created)); procCpu = _processCpu.Sample(p.Id, created, p.TotalProcessorTime.Ticks, sampleSeconds, Environment.ProcessorCount); memory = p.WorkingSet64; }
                            catch (System.ComponentModel.Win32Exception) { }
                            catch (System.InvalidOperationException) { }
                            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
                            ulong ioRate = 0;
                            try
                            {
                                IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                                if (hProc != IntPtr.Zero)
                                {
                                    try
                                    {
                                        if (GetProcessIoCounters(hProc, out var io))
                                        {
                                            ulong totalIo = io.ReadTransferCount + io.WriteTransferCount;
                                            if (_lastProcIoTotal.TryGetValue(p.Id, out ulong prev))
                                                ioRate = totalIo >= prev ? totalIo - prev : 0;
                                            _lastProcIoTotal[p.Id] = totalIo;
                                        }
                                    }
                                    finally { CloseHandle(hProc); }
                                }
                            }
                            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
                            procList.Add((p.Id, name, ioRate, procCpu, memory));
                        }
                    }
                }
                finally { foreach (var p in allProcs) { try { p.Dispose(); } catch { } } }
                foreach (var stalePid in _pidClassificationCache.Keys)
                    if (!livePids.Contains(stalePid)) _pidClassificationCache.TryRemove(stalePid, out _);
                foreach (var stalePid in _lastProcIoTotal.Keys)
                    if (!livePids.Contains(stalePid)) _lastProcIoTotal.TryRemove(stalePid, out _);
                _processCpu.Retain(liveCpu);

                // Resolve display names and icons only for the top displayed processes, not all ~200+ processes on the machine.
                _cachedTopProcesses = procList
                    .OrderByDescending(p => p.Cpu)
                    .Take(TopProcessCount)
                    .Select(p =>
                    {
                        var meta = GetProcessMeta(p.Pid, p.Name);
                        return new ProcessMetricItem
                        {
                            Name = p.Name,
                            DisplayName = meta.DisplayName,
                            Icon = meta.Icon,
                            CpuPercent = p.Cpu,
                            ValueText = p.Cpu.HasValue ? $"{p.Cpu.Value:0.0}%" : "—",
                            MemoryUsageText = $"{Math.Round(p.Memory / (1024.0 * 1024.0), 0)} MB"
                        };
                    }).ToList();

                _cachedTopMemoryProcesses = procList
                    .OrderByDescending(p => p.Memory)
                    .Take(TopProcessCount)
                    .Select(p =>
                    {
                        var meta = GetProcessMeta(p.Pid, p.Name);
                        return new ProcessMetricItem
                        {
                            Name = p.Name,
                            DisplayName = meta.DisplayName,
                            Icon = meta.Icon,
                            CpuPercent = p.Cpu,
                            ValueText = $"{Math.Round(p.Memory / (1024.0 * 1024.0), 0)} MB",
                            MemoryUsageText = $"{Math.Round(p.Memory / (1024.0 * 1024.0), 0)} MB"
                        };
                    }).ToList();

                _cachedTopDiskProcesses = procList
                    .OrderByDescending(p => p.IoRate)
                    .Take(TopProcessCount)
                    .Select(p =>
                    {
                        var meta = GetProcessMeta(p.Pid, p.Name);
                        return new ProcessMetricItem
                        {
                            Name = p.Name,
                            DisplayName = meta.DisplayName,
                            Icon = meta.Icon,
                            FormattedDiskRate = HardwareStats.FormatRate(p.IoRate / 2.5),
                            ValueText = HardwareStats.FormatRate(p.IoRate / 2.5),
                            MemoryUsageText = HardwareStats.FormatRate(p.IoRate / 2.5)
                        };
                    }).ToList();
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
        }
        foreach (var p in _cachedTopProcesses) stats.TopProcesses.Add(p);
        foreach (var p in _cachedTopMemoryProcesses) stats.TopMemoryProcesses.Add(p);
        foreach (var p in _cachedTopDiskProcesses) stats.TopDiskProcesses.Add(p);
    }

    private static string SafeProcessName(Process p) { try { return p.ProcessName; } catch { return "Unavailable process"; } }

    private void UpdateDiskBandwidth()
    {
        try
        {
            if (_diskReadCounter != null)
            {
                _cachedDiskReadBytesPerSec = _diskReadCounter.NextValue();
            }
            if (_diskWriteCounter != null)
            {
                _cachedDiskWriteBytesPerSec = _diskWriteCounter.NextValue();
            }
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
    }

    private void UpdateNetworkBandwidth()
    {
        try
        {
            var now = DateTime.UtcNow;
            if (_lastNetworkSampleTime != DateTime.MinValue && (now - _lastNetworkSampleTime).TotalSeconds < 0.75) return;

            if (TryReadPrimaryCounters(out var primary, out long received, out long sent, out long stamp))
            {
                double? max = MochiDock.Core.NetworkRateGuard.MaxBytesPerSecond(primary.Speed);
                var result = _networkHistory.Update(stamp / (double)Stopwatch.Frequency, new[] { new MochiDock.Core.AdapterCounter(primary.Id, received, sent) }, max);
                if (result.Rejected) WarnImpossibleNetworkRate("stats", primary, result.Received, result.Sent, result.Interval, result.DownRate, result.UpRate);
                NetworkUsage?.Observe(primary.Id, received, sent, max ?? 0);
            }
            else
            {
                _networkHistory.Update(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, Array.Empty<MochiDock.Core.AdapterCounter>());
                NetworkUsage?.ResetBaseline();
            }

            _cachedNetDownloadBytesPerSec = _networkHistory.Down;
            _cachedNetUploadBytesPerSec = _networkHistory.Up;
            _cachedDownloadSpeedMbps = _networkHistory.Down / (1024 * 1024);
            _cachedUploadSpeedMbps = _networkHistory.Up / (1024 * 1024);
            _peakDownloadMbps = _networkHistory.PeakDown / (1024 * 1024);
            _peakUploadMbps = _networkHistory.PeakUp / (1024 * 1024);
            _lastBytesReceived = _networkHistory.Received;
            _lastBytesSent = _networkHistory.Sent;
            _lastNetworkSampleTime = now;
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Hardware", logEx); }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_primarySubscribed)
        {
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
        }
        try { _fpsService.Dispose(); } catch { }
        StopCpuTelemetry();
        try { _cpuCounter?.Dispose(); } catch { }
        try { _gpuCounter?.Dispose(); } catch { }
        try { _vramCounter?.Dispose(); } catch { }
        try { _diskReadCounter?.Dispose(); } catch { }
        try { _diskWriteCounter?.Dispose(); } catch { }
        lock (_taskbarGate)
        {
            try { _taskbarDiskIdle?.Dispose(); } catch { }
            _taskbarDiskIdle = null;
            CloseTaskbarPdhGpu();
        }
        _cpuCounter = null;
        _gpuCounter = null;
        _vramCounter = null;
        _diskReadCounter = null;
        _diskWriteCounter = null;
        if (_pdhGpuQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_pdhGpuQuery); } catch { }
            _pdhGpuQuery = IntPtr.Zero;
        }
        if (Volatile.Read(ref _nvmlLoaded))
        {
            Volatile.Write(ref _nvmlLoaded, false);
            _nvmlDevice = IntPtr.Zero;
            try { nvmlShutdown(); } catch { }
        }
    }
}