namespace MochiDock.Core;

/// <summary>Normalized per-application audio session state for the Media card mixer.</summary>
public sealed record AppAudioSessionInfo(
    string GroupKey,
    string DisplayName,
    int VolumePercent,
    bool IsMuted,
    bool IsSystemSounds);

/// <summary>Pure helpers for per-app audio session naming, volume clamping, and sorting.</summary>
public static class AudioMixer
{
    public const string DefaultSwitchHotkey = "Ctrl+Alt+A";

    public static int ClampVolumePercent(int percent) => Math.Clamp(percent, 0, 100);

    public static int ScalarToPercent(float scalar) =>
        float.IsNaN(scalar) ? 100 : Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);

    public static float PercentToScalar(int percent) => Math.Clamp(percent, 0, 100) / 100f;

    public static string NormalizeAppName(string? displayName, string? processName, bool isSystemSounds)
    {
        if (isSystemSounds) return "System Sounds";

        string candidate = !string.IsNullOrWhiteSpace(displayName) && !displayName.TrimStart().StartsWith("@", StringComparison.Ordinal)
            ? displayName.Trim()
            : (!string.IsNullOrWhiteSpace(processName) ? processName.Trim() : "App");

        if (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            candidate = candidate[..^4].TrimEnd();

        return candidate.Length > 0 ? candidate : "App";
    }

    public static IReadOnlyList<AppAudioSessionInfo> SortSessions(IEnumerable<AppAudioSessionInfo> sessions) =>
        sessions
            .OrderBy(s => s.IsSystemSounds ? 1 : 0)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
