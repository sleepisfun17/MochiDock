using System;
using System.IO;

namespace MochiDock.Core;

/// <summary>
/// Pure rules for distinguishing real games from fullscreen media players, browsers, and user-excluded apps.
/// </summary>
public static class GameDetectionPolicy
{
    public const int MinActiveFps = 15;
    public const float MinActiveGpuLoad = 15f;

    public static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string trimmed = name.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4].Trim();
        return trimmed;
    }

    /// <summary>
    /// Returns true when the foreground app is the one currently playing media (for example YouTube in Zen Browser),
    /// unless it lives in a known game installation directory.
    /// </summary>
    public static bool IsMediaPlayingFromApp(
        bool isMediaPlaying,
        string? mediaAppSource,
        string? mediaSessionIdentity,
        string? foregroundProcessName,
        string? foregroundWindowTitle,
        bool isKnownGameDir)
    {
        if (!isMediaPlaying || isKnownGameDir) return false;

        string proc = NormalizeProcessName(foregroundProcessName);
        if (proc.Length == 0) return false;

        string sessionId = (mediaSessionIdentity ?? "").Trim();
        if (sessionId.Length > 0)
        {
            string sessionBase = Path.GetFileNameWithoutExtension(sessionId);
            if (string.Equals(proc, sessionBase, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(proc, sessionId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (proc.Length >= 3 && sessionId.Contains(proc, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        string appSource = (mediaAppSource ?? "").Trim();
        if (appSource.Length >= 3)
        {
            if (proc.Length >= 3 && appSource.Contains(proc, StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrWhiteSpace(foregroundWindowTitle) &&
                foregroundWindowTitle.Contains(appSource, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool ShouldDetectExclusiveFullscreen(
        bool isQunsD3dFullscreen,
        bool isForegroundExcluded,
        bool isForegroundPlayingMedia) =>
        isQunsD3dFullscreen && !isForegroundExcluded && !isForegroundPlayingMedia;

    public static bool ShouldDetectBorderlessFullscreen(
        bool isFullscreenOrBorderless,
        int currentFps,
        int fpsTargetPid,
        int foregroundPid,
        float gpuLoad,
        bool isQunsBusy)
    {
        if (!isFullscreenOrBorderless) return false;
        if (currentFps >= MinActiveFps && fpsTargetPid == foregroundPid) return true;
        if (gpuLoad >= MinActiveGpuLoad) return true;
        return isQunsBusy;
    }
}
