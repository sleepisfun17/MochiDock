namespace MochiDock.Core;

public enum PerformanceMode
{
    Auto,
    Normal,
    LowResource,
}

/// <summary>
/// Pure runtime performance policy: decides when Low-Resource Mode is active and computes adaptive polling
/// intervals and sampling gates so low-end PCs, integrated GPUs, and laptops on battery stay quiet.
/// </summary>
public static class PerformancePolicy
{
    public const int ProcessMetaCacheLimit = 128;

    public static PerformanceMode ParseMode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return PerformanceMode.Auto;
        return raw.Trim().ToLowerInvariant() switch
        {
            "normal" or "balanced" => PerformanceMode.Normal,
            "lowresource" or "low-resource" or "low" or "lite" or "powersaver" => PerformanceMode.LowResource,
            _ => PerformanceMode.Auto,
        };
    }

    /// <summary>
    /// Whether Low-Resource Mode should be active. In <see cref="PerformanceMode.Auto"/>, activates when Windows
    /// Battery Saver is on or WPF reports a software / tier-1 GPU (<paramref name="renderTier"/> &lt; 2).
    /// </summary>
    public static bool IsLowResource(PerformanceMode mode, bool batterySaverOn, int renderTier) => mode switch
    {
        PerformanceMode.LowResource => true,
        PerformanceMode.Normal => false,
        _ => batterySaverOn || renderTier < 2,
    };

    /// <summary>
    /// The hardware alerts, Mochi's hot face and the sensor snapshot treat a reading older than this as missing, and a longer gap between
    /// two readings restarts an alert's count. So no poll interval may reach it, or alerts and measured temperatures silently stop.
    /// </summary>
    public static readonly TimeSpan ReadingFreshness = TimeSpan.FromSeconds(5);

    /// <summary>Adaptive interval for the main hardware poll timer; always below <see cref="ReadingFreshness"/>.</summary>
    public static TimeSpan HardwarePollInterval(bool isGaming, bool statsVisible, bool lowResource)
    {
        if (isGaming) return lowResource ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(1);
        if (statsVisible) return lowResource ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(1);
        return lowResource ? TimeSpan.FromSeconds(4) : TimeSpan.FromSeconds(3);
    }

    /// <summary>
    /// Whether <c>SampleGpu</c> should run the expensive Windows PDH GPU Engine wildcard query right now.
    /// Without NVML it is the only GPU load there is, so every poll takes it (<see cref="HardwarePollInterval"/> sets the pace); the
    /// limit, a little under the fastest poll so timer jitter never skips one, only stops extra calls in between.
    /// </summary>
    public static bool ShouldQueryPdhGpu(bool nvmlAvailable, bool includeHeavy, double secondsSinceLastQuery) =>
        UsesPdhGpu(nvmlAvailable, includeHeavy) && secondsSinceLastQuery >= 0.9;

    /// <summary>Whether the PDH reading counts at all. When it is not being refreshed, its last value must not replace NVML's live one.</summary>
    public static bool UsesPdhGpu(bool nvmlAvailable, bool includeHeavy) => includeHeavy || !nvmlAvailable;

    /// <summary>
    /// How often the playback position moves on. Often while the Media card shows it; a little less for the synced lyric line in the
    /// collapsed capsule (and on the privacy screen); once a second when only the position itself is read (progress bars elsewhere).
    /// </summary>
    public static TimeSpan MediaTimelineInterval(bool mediaCardVisible, bool lyricLineShown) =>
        TimeSpan.FromMilliseconds(mediaCardVisible ? 50 : lyricLineShown ? 100 : 1000);

    /// <summary>Only ping the network probe host when Stats is open or an active game session is recording ping.</summary>
    public static bool ShouldPingNetwork(bool includeHeavy, bool capturingGame) => includeHeavy || capturingGame;

    /// <summary>An answer older than this (a few missed pings) is no longer shown as the current ping.</summary>
    public static readonly TimeSpan PingFreshness = TimeSpan.FromSeconds(15);

    /// <summary>Whether the 500 ms window policy tick needs to query fullscreen/maximized foreground windows.</summary>
    public static bool ShouldCheckWindowState(bool hideInFullscreen, DockVisibilityMode visibilityMode, bool privacyScreenActive) =>
        hideInFullscreen || visibilityMode != DockVisibilityMode.Always || privacyScreenActive;
}
