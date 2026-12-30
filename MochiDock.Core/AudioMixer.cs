namespace MochiDock.Core;

/// <summary>Normalized per-application audio session state for the Media card, Controls card, and Control Center mixer.</summary>
public sealed record AppAudioSessionInfo(
    string GroupKey,
    string DisplayName,
    int VolumePercent,
    bool IsMuted,
    bool IsSystemSounds)
{
    /// <summary>Best-effort path to the app's executable or session icon resource, for rendering an icon in the mixer.</summary>
    public string? IconPath { get; init; }
    /// <summary>Representative process ID for icon extraction when <see cref="IconPath"/> is absent.</summary>
    public uint ProcessId { get; init; }
    /// <summary>True when this app's key is stable enough to pin across restarts.</summary>
    public bool CanPin => AppVolumePolicy.CanPin(GroupKey);
}

/// <summary>Pure helpers for per-app audio session naming, volume clamping, and sorting.</summary>
public static class AudioMixer
{
    public const string DefaultSwitchHotkey = "Ctrl+Alt+A";
    public const int DefaultVolumeScrollStep = 5;
    public static readonly int[] VolumeScrollSteps = [1, 2, 5, 10];

    /// <summary>Snaps a volume scroll step to one of the supported presets (1, 2, 5, or 10%); non-positive values return the default (5%).</summary>
    public static int NormalizeVolumeScrollStep(int step)
    {
        if (step <= 0) return DefaultVolumeScrollStep;
        int best = VolumeScrollSteps[0];
        int bestDiff = Math.Abs(step - best);
        foreach (int candidate in VolumeScrollSteps)
        {
            int diff = Math.Abs(step - candidate);
            if (diff < bestDiff)
            {
                best = candidate;
                bestDiff = diff;
            }
        }
        return best;
    }

    /// <summary>Formats the Control Center tray icon hover tooltip with the live master volume or Muted state.</summary>
    public static string FormatControlCenterTooltip(float volumePercent, bool muted) =>
        muted
            ? "MochiDock Control Center — Muted (scroll: volume, middle-click: mute)"
            : $"MochiDock Control Center — {ClampVolumePercent((int)Math.Round(volumePercent))}% (scroll: volume, middle-click: mute)";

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

    /// <summary>Sorts sessions with pinned apps first (alphabetically), then unpinned apps, with System Sounds last among unpinned.</summary>
    public static IReadOnlyList<AppAudioSessionInfo> SortSessions(
        IEnumerable<AppAudioSessionInfo> sessions,
        IReadOnlySet<string>? pinnedKeys)
    {
        if (pinnedKeys == null || pinnedKeys.Count == 0) return SortSessions(sessions);
        return sessions
            .OrderBy(s => pinnedKeys.Contains(s.GroupKey) ? 0 : 1)
            .ThenBy(s => s.IsSystemSounds ? 1 : 0)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static double PreferredCardHeight(bool mixerOpen, int sessionCount)
    {
        if (!mixerOpen) return 170;
        int rows = Math.Max(0, sessionCount);
        return Math.Clamp(110 + rows * 28, 170, 290);
    }

    public static string? SelectNextCycleDevice(
        IReadOnlyList<(string Id, bool IsDefault)> availableDevices,
        IReadOnlyCollection<string>? cycleIds)
    {
        if (availableDevices == null || availableDevices.Count == 0)
            return null;

        IReadOnlyList<(string Id, bool IsDefault)> candidates = availableDevices;
        if (cycleIds != null && cycleIds.Count > 0)
        {
            var wanted = new HashSet<string>(
                cycleIds.Where(id => !string.IsNullOrWhiteSpace(id)),
                StringComparer.OrdinalIgnoreCase);

            if (wanted.Count > 0)
            {
                var filtered = availableDevices.Where(d => wanted.Contains(d.Id)).ToList();
                if (filtered.Count > 0)
                    candidates = filtered;
            }
        }

        if (candidates.Count == 1)
            return candidates[0].IsDefault ? null : candidates[0].Id;

        int currentIndex = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i].IsDefault)
            {
                currentIndex = i;
                break;
            }
        }

        return currentIndex < 0
            ? candidates[0].Id
            : candidates[(currentIndex + 1) % candidates.Count].Id;
    }
}
