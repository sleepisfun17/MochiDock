using Microsoft.Win32;
using MochiDock.Core;
using LibreHardwareMonitor.Hardware;

namespace MochiDock.Services;

/// <summary>
/// Reads real CPU and GPU sensors (temperature, GPU clock and power) through LibreHardwareMonitorLib.
/// Reads are lazy: a refresh only starts when <see cref="Latest"/> is requested and the last one is stale,
/// so no background work runs unless the hardware card or alerts actually ask for data.
/// </summary>
public sealed class SensorService : IDisposable
{
    static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);
    static readonly TimeSpan OpenRetryDelay = TimeSpan.FromMinutes(1);
    static readonly TimeSpan DisplayResetCooldown = TimeSpan.FromSeconds(3);

    /// <summary>The PawnIO driver address and the winget command that installs it (shown to the user; never run by the app).</summary>
    public const string PawnIoUrl = "https://pawnio.eu";
    public const string PawnIoWingetCommand = "winget install --id namazso.PawnIO --exact --source winget";

    /// <summary>Whether the optional PawnIO driver (real CPU temperature) is installed on this PC.</summary>
    public static bool IsPawnIoInstalled
    {
        get
        {
            try { return LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled; }
            catch (Exception ex) { AppLog.Warn("Sensors", ex); return false; }
        }
    }

    // Non-reentrant gate for all LibreHardwareMonitor Computer open/update/close operations.
    // Refresh() uses Wait(0) so overlapping timer/thread-pool ticks skip immediately instead of queuing up
    // or calling native ADL/ADLX/PawnIO APIs concurrently.
    readonly SemaphoreSlim _refreshGate = new(1, 1);
    Computer? _computer;
    // Both are only touched while _refreshGate is held.
    readonly HashSet<IHardware> _unsafe = [], _answered = [];
    SensorSnapshot _latest = SensorSnapshot.Empty;
    string? _gpuNameHint;
    int _refreshing;
    int _gpuSensorsEnabled = 1;
    volatile bool _disposed;
    long _lastAttemptUtcTicks;
    long _nextOpenAttemptUtcTicks;

    static readonly object InstancesGate = new();
    static readonly List<WeakReference<SensorService>> Instances = new();
    static int _suspendDepth;

    public SensorService()
    {
        lock (InstancesGate)
        {
            Instances.Add(new WeakReference<SensorService>(this));
        }

        // AMD ADL2 PMLog maps a native shared-memory pointer (pLoggingAddress) that the display driver can unmap
        // during a display reset, mode/TDR change, or sleep/resume. Closing Computer proactively avoids dereferencing
        // a dangling pointer in AmdGpu.Update() (uncatchable AccessViolationException in .NET 10).
        // AmdGpuGuard keeps the library away from that memory too, for a restart that comes without a notice or in the middle of a read.
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    /// <summary>
    /// Enables or disables LibreHardwareMonitor GPU sensor polling (<see cref="Computer.IsGpuEnabled"/>).
    /// Turning this off prevents native AMD ADL/ADLX calls (useful alongside HWiNFO64, FanControl, or unstable drivers)
    /// while Windows PDH counters and NVML continue to supply GPU load and VRAM.
    /// </summary>
    public void SetGpuSensorsEnabled(bool enabled)
    {
        int next = enabled ? 1 : 0;
        if (Interlocked.Exchange(ref _gpuSensorsEnabled, next) == next) return;
        ResetComputer(TimeSpan.Zero, clearSnapshot: true);
    }

    /// <summary>
    /// Closes all active <see cref="Computer"/> / ADL2 sensor handles and pauses polling while a display driver
    /// restart is in progress, preventing native access violations in <c>atiadlxx.dll</c>.
    /// </summary>
    public static void BeginDriverReset()
    {
        Interlocked.Increment(ref _suspendDepth);
        foreach (var instance in SnapshotInstances())
        {
            instance.ResetComputer(DisplayResetCooldown, clearSnapshot: false);
        }
    }

    /// <summary>Resumes sensor polling after a display driver restart so a fresh ADL2 context is opened.</summary>
    public static void EndDriverReset()
    {
        int depth = Interlocked.Decrement(ref _suspendDepth);
        if (depth < 0) Interlocked.Exchange(ref _suspendDepth, 0);
        foreach (var instance in SnapshotInstances())
        {
            Interlocked.Exchange(ref instance._nextOpenAttemptUtcTicks, 0);
        }
    }

    void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (Volatile.Read(ref _gpuSensorsEnabled) == 0) return;
        ResetComputer(DisplayResetCooldown, clearSnapshot: false);
    }

    void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume)
            ResetComputer(DisplayResetCooldown, clearSnapshot: false);
    }

    void ResetComputer(TimeSpan cooldown, bool clearSnapshot)
    {
        if (_disposed) return;
        long nextOpen = cooldown > TimeSpan.Zero ? (DateTimeOffset.UtcNow + cooldown).UtcTicks : 0;
        Interlocked.Exchange(ref _nextOpenAttemptUtcTicks, nextOpen);

        try { _refreshGate.Wait(); }
        catch (ObjectDisposedException) { return; }
        try
        {
            if (_disposed) return;
            CloseComputerUnsafe();
            if (clearSnapshot)
            {
                Volatile.Write(ref _latest, SensorSnapshot.Empty);
                Interlocked.Exchange(ref _lastAttemptUtcTicks, 0);
            }
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    static List<SensorService> SnapshotInstances()
    {
        var live = new List<SensorService>();
        lock (InstancesGate)
        {
            for (int i = Instances.Count - 1; i >= 0; i--)
            {
                if (Instances[i].TryGetTarget(out var target) && !target._disposed)
                    live.Add(target);
                else
                    Instances.RemoveAt(i);
            }
        }
        return live;
    }

    /// <summary>The most recent snapshot. Never blocks; schedules a background refresh when stale.</summary>
    public SensorSnapshot Latest(string? gpuNameHint)
    {
        Volatile.Write(ref _gpuNameHint, gpuNameHint);
        var snapshot = Volatile.Read(ref _latest);
        if (_disposed || Volatile.Read(ref _suspendDepth) > 0) return snapshot;

        long nowTicks = DateTimeOffset.UtcNow.UtcTicks;
        if (nowTicks < Interlocked.Read(ref _nextOpenAttemptUtcTicks)) return snapshot;

        // Check both the last successful capture and the last attempt timestamp so a failed/skipped refresh
        // never triggers a tight retry loop on every caller tick.
        long lastTicks = Math.Max(snapshot.CapturedAt.UtcTicks, Interlocked.Read(ref _lastAttemptUtcTicks));
        if (nowTicks - lastTicks < RefreshInterval.Ticks) return snapshot;

        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) == 0)
        {
            Task.Run(Refresh);
        }
        return snapshot;
    }

    void Refresh()
    {
        bool acquired = false;
        try
        {
            if (_disposed) return;
            // Non-reentrant guard: if a refresh or driver reset already holds the gate, skip this tick immediately.
            acquired = _refreshGate.Wait(0);
            if (!acquired) return;

            if (_disposed || Volatile.Read(ref _suspendDepth) > 0) return;
            if (DateTimeOffset.UtcNow.UtcTicks < Interlocked.Read(ref _nextOpenAttemptUtcTicks)) return;
            if (_computer is null && !Open()) return;
            if (_computer is null) return; // Neither CPU (PawnIO) nor GPU sensors are enabled.

            var raw = new List<RawSensor>();
            bool lostGpu = false;
            foreach (var hardware in _computer.Hardware)
            {
                if (_unsafe.Contains(hardware)) continue;
                int before = raw.Count;
                Collect(hardware, raw);
                if (hardware.HardwareType != HardwareType.GpuAmd) continue;
                if (AmdGpuGuard.HasAnswer(hardware)) _answered.Add(hardware);
                else if (_answered.Contains(hardware))
                {
                    // The driver stopped answering and the library repeats its last numbers: leave them out and connect again.
                    raw.RemoveRange(before, raw.Count - before);
                    lostGpu = true;
                }
            }
            Volatile.Write(ref _latest, SensorPicker.Pick(raw, Volatile.Read(ref _gpuNameHint), DateTimeOffset.UtcNow));
            if (lostGpu)
            {
                CloseComputerUnsafe();
                Interlocked.Exchange(ref _nextOpenAttemptUtcTicks, (DateTimeOffset.UtcNow + DisplayResetCooldown).UtcTicks);
            }
        }
        catch (ObjectDisposedException) { }
        catch (Exception ex) { AppLog.Warn("Sensors", ex); }
        finally
        {
            Interlocked.Exchange(ref _lastAttemptUtcTicks, DateTimeOffset.UtcNow.UtcTicks);
            if (acquired) _refreshGate.Release();
            Volatile.Write(ref _refreshing, 0);
        }
    }

    bool Open()
    {
        try
        {
            bool pawnIoInstalled = IsPawnIoInstalled;
            bool enableGpu = Volatile.Read(ref _gpuSensorsEnabled) != 0;

            // Without PawnIO, LibreHardwareMonitorLib 0.9.6 exposes no CPU temperature or package power sensors,
            // so enabling IsCpuEnabled only burns background CPU polling unused load/clock counters.
            bool enableCpu = pawnIoInstalled;

            if (!pawnIoInstalled)
                AppLog.Info("Sensors", "PawnIO driver is not installed, so CPU temperature stays estimated. GPU sensors do not need it.");

            if (!enableCpu && !enableGpu)
            {
                Interlocked.Exchange(ref _nextOpenAttemptUtcTicks, (DateTimeOffset.UtcNow + OpenRetryDelay).UtcTicks);
                AppLog.Info("Sensors", "Hardware sensor polling is idle (PawnIO not installed and GPU hardware sensors disabled).");
                return true;
            }

            // Enable only the hardware groups MochiDock actually reads (CPU when PawnIO is available, GPU when enabled).
            // Memory, Motherboard, Storage, Network, Controller, Battery, and PSU remain disabled.
            var computer = new Computer { IsCpuEnabled = enableCpu, IsGpuEnabled = enableGpu };
            computer.Open();
            foreach (var hardware in computer.Hardware)
                if (!AmdGpuGuard.Apply(hardware))
                {
                    _unsafe.Add(hardware);
                    AppLog.Warn("Sensors", $"{hardware.Name} is left out: this version of LibreHardwareMonitor cannot be made safe for it.");
                }
            _computer = computer;
            AppLog.Info("Sensors", $"Sensor reader started (CPU={enableCpu}, GPU={enableGpu}): " + string.Join(", ", computer.Hardware.Select(h => h.HardwareType + ":" + h.Name)));
            return true;
        }
        catch (Exception ex)
        {
            // Try again in a minute: the driver may have been installed or started since.
            Interlocked.Exchange(ref _nextOpenAttemptUtcTicks, (DateTimeOffset.UtcNow + OpenRetryDelay).UtcTicks);
            AppLog.Warn("Sensors", ex);
            return false;
        }
    }

    void CloseComputerUnsafe()
    {
        if (_computer is null) return;
        try { _computer.Close(); } catch (Exception ex) { AppLog.Warn("Sensors", ex); }
        _computer = null;
        _unsafe.Clear();
        _answered.Clear();
    }

    static void Collect(IHardware hardware, List<RawSensor> output)
    {
        try { hardware.Update(); }
        catch (Exception ex) { AppLog.Warn("Sensors", $"Update failed for {hardware.Name}: {ex.Message}"); return; }

        foreach (var sensor in hardware.Sensors)
            output.Add(new RawSensor(hardware.HardwareType.ToString(), hardware.Name, sensor.SensorType.ToString(), sensor.Name, sensor.Value));
        foreach (var sub in hardware.SubHardware) Collect(sub, output);
    }

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;

        _refreshGate.Wait();
        try
        {
            if (_disposed) return;
            _disposed = true;
            CloseComputerUnsafe();
        }
        finally
        {
            _refreshGate.Release();
        }
        _refreshGate.Dispose();
    }
}
