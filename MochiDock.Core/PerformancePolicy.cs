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

    /// <summary>Adaptive interval for the main hardware poll timer.</summary>
    public static TimeSpan HardwarePollInterval(bool isGaming, bool statsVisible, bool lowResource)
    {
        if (isGaming) return lowResource ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(1);
        if (statsVisible) return lowResource ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(1);
        return lowResource ? TimeSpan.FromSeconds(8) : TimeSpan.FromSeconds(3);
    }

    /// <summary>
    /// Whether <c>SampleGpu</c> should run the expensive Windows PDH GPU Engine wildcard query right now.
    /// Skipped whenever NVML already supplies GPU load and the Stats card's per-engine breakdown is closed.
    /// </summary>
    public static bool ShouldQueryPdhGpu(bool nvmlAvailable, bool includeHeavy, bool lowResource, double secondsSinceLastQuery)
    {
        if (nvmlAvailable && !includeHeavy) return false;
        double minInterval = includeHeavy ? 1.0 : (lowResource ? 8.0 : 5.0);
        return secondsSinceLastQuery >= minInterval;
    }

    /// <summary>Only ping the network probe host when Stats is open or an active game session is recording ping.</summary>
    public static bool ShouldPingNetwork(bool includeHeavy, bool capturingGame) => includeHeavy || capturingGame;

    /// <summary>Whether the 500 ms window policy tick needs to query fullscreen/maximized foreground windows.</summary>
    public static bool ShouldCheckWindowState(bool hideInFullscreen, DockVisibilityMode visibilityMode, bool privacyScreenActive) =>
        hideInFullscreen || visibilityMode != DockVisibilityMode.Always || privacyScreenActive;
}
