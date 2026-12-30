namespace MochiDock.Core;

/// <summary>
/// A user-pinned per-application volume/mute lock saved locally per PC.
/// Enforced across all playback outputs and across app restarts/updates (including Store/MSIX apps such as WhatsApp).
/// </summary>
public sealed class AppVolumeLock
{
    public string AppKey { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int VolumePercent { get; set; } = 100;
    public bool IsMuted { get; set; }
}

/// <summary>Outcome of <see cref="AppVolumeLoopGuard.TryAcquire"/>.</summary>
public enum AppVolumeGuardDecision
{
    /// <summary>Allowed to re-apply the pinned volume/mute now.</summary>
    Allow,
    /// <summary>Too many external resets happened in a short burst; paused to avoid fighting the app. Caller should log once.</summary>
    JustSuppressed,
    /// <summary>Still inside the suppression cooldown window; stay quiet.</summary>
    Suppressed,
}

/// <summary>
/// Pure policy for stable per-app volume identity, lock normalization, enforcement decisions,
/// anti-loop protection, and Control Center flyout positioning.
/// </summary>
public static class AppVolumePolicy
{
    public const string SystemSoundsKey = "__system__";
    public const string PackageKeyPrefix = "pkg:";
    public const string PidKeyPrefix = "pid:";
    public const string DefaultControlCenterHotkey = "Ctrl+Alt+X";
    public const int MaxLocks = 64;
    public const int MaxBurstAttempts = 5;
    public static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan SuppressionCooldown = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Builds a stable, cross-restart and cross-update key for an audio session.
    /// Store/MSIX apps use their Package Family Name (<c>pkg:&lt;pfn&gt;</c>) so versioned folder updates never break locks.
    /// Classic Win32 apps use their normalized lowercase process name; ephemeral <c>pid:&lt;n&gt;</c> keys are fallback-only.
    /// </summary>
    public static string BuildAppKey(bool isSystemSounds, string? packageFamilyName, string? processName, uint processId)
    {
        if (isSystemSounds) return SystemSoundsKey;

        if (!string.IsNullOrWhiteSpace(packageFamilyName))
            return PackageKeyPrefix + packageFamilyName.Trim().ToLowerInvariant();

        if (!string.IsNullOrWhiteSpace(processName))
        {
            string clean = processName.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                clean = clean[..^4].TrimEnd();
            if (clean.Length > 0)
                return clean.ToLowerInvariant();
        }

        return $"{PidKeyPrefix}{processId}";
    }

    /// <summary>True when <paramref name="appKey"/> is stable enough to persist across launches (not an ephemeral PID fallback).</summary>
    public static bool CanPin(string? appKey) =>
        !string.IsNullOrWhiteSpace(appKey) &&
        !appKey.Trim().StartsWith(PidKeyPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Normalizes a stored key to canonical lowercase form, or empty string if invalid/unpinnable.</summary>
    public static string NormalizeKey(string? appKey)
    {
        if (string.IsNullOrWhiteSpace(appKey)) return "";
        string trimmed = appKey.Trim().ToLowerInvariant();
        if (trimmed.StartsWith(PidKeyPrefix, StringComparison.Ordinal)) return "";
        if (trimmed == SystemSoundsKey) return SystemSoundsKey;
        if (trimmed.StartsWith(PackageKeyPrefix, StringComparison.Ordinal))
            return trimmed.Length > PackageKeyPrefix.Length ? trimmed : "";
        if (trimmed.EndsWith(".exe", StringComparison.Ordinal))
            trimmed = trimmed[..^4].TrimEnd();
        return trimmed;
    }

    /// <summary>
    /// Cleans a list of saved volume locks: removes invalid/PID keys, deduplicates case-insensitively (last wins),
    /// clamps volume to 0..100, and caps count at <see cref="MaxLocks"/>.
    /// </summary>
    public static List<AppVolumeLock> NormalizeLocks(IEnumerable<AppVolumeLock>? raw)
    {
        if (raw == null) return [];
        var byKey = new Dictionary<string, AppVolumeLock>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var entry in raw)
        {
            if (entry == null) continue;
            string key = NormalizeKey(entry.AppKey);
            if (key.Length == 0) continue;
            string display = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? (key == SystemSoundsKey ? "System Sounds" : key)
                : entry.DisplayName.Trim();
            if (display.Length > 80) display = display[..80];

            var clean = new AppVolumeLock
            {
                AppKey = key,
                DisplayName = display,
                VolumePercent = AudioMixer.ClampVolumePercent(entry.VolumePercent),
                IsMuted = entry.IsMuted,
            };

            if (!byKey.ContainsKey(key))
            {
                if (order.Count >= MaxLocks) continue;
                order.Add(key);
            }
            byKey[key] = clean;
        }
        return order.Select(k => byKey[k]).ToList();
    }

    /// <summary>Returns true when a session's current level or mute differs from the locked target.</summary>
    public static bool NeedsEnforcement(int currentVolumePercent, bool currentMuted, AppVolumeLock target) =>
        AudioMixer.ClampVolumePercent(currentVolumePercent) != AudioMixer.ClampVolumePercent(target.VolumePercent)
        || currentMuted != target.IsMuted;

    /// <summary>
    /// Computes the top-left position (in DIPs) for the Control Center flyout inside <paramref name="workArea"/>.
    /// When an anchor X (from the tray icon center or cursor) is provided, centers horizontally over it and sits
    /// cleanly above the bottom edge of the work area (or below the top edge if the taskbar is at the top).
    /// When no anchor is given (global hotkey), parks at the bottom-right corner with standard padding.
    /// </summary>
    public static (double Left, double Top) ComputeFlyoutPosition(
        double workLeft,
        double workTop,
        double workRight,
        double workBottom,
        double flyoutWidth,
        double flyoutHeight,
        double? anchorX = null,
        double? anchorY = null,
        double margin = 10)
    {
        double w = Math.Max(0, flyoutWidth);
        double h = Math.Max(0, flyoutHeight);
        double minX = workLeft + margin;
        double maxX = Math.Max(minX, workRight - w - margin);
        double minY = workTop + margin;
        double maxY = Math.Max(minY, workBottom - h - margin);

        double left = anchorX is { } ax
            ? Math.Clamp(ax - w / 2.0, minX, maxX)
            : maxX;

        bool anchorNearTop = anchorY is { } ay && (ay - workTop) < (workBottom - ay);
        double top = anchorNearTop ? minY : maxY;

        return (Math.Round(left), Math.Round(top));
    }

    /// <summary>Clamps the flyout's maximum height so it always stays inside the monitor's working area and never overlaps the taskbar.</summary>
    public static double ClampFlyoutMaxHeight(double workHeight, double preferredMax = 760, double margin = 16)
    {
        double available = Math.Max(240, workHeight - Math.Max(0, margin));
        return Math.Min(preferredMax, available);
    }
}

/// <summary>
/// Per-session burst limiter so MochiDock never enters a tight feedback loop if a hostile app continuously
/// overrides its own volume on every callback.
/// </summary>
public sealed class AppVolumeLoopGuard
{
    private readonly int _maxBurst;
    private readonly TimeSpan _window;
    private readonly TimeSpan _cooldown;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    private sealed class Entry
    {
        public Queue<DateTime> Stamps { get; } = new();
        public DateTime SuppressedUntilUtc { get; set; } = DateTime.MinValue;
    }

    public AppVolumeLoopGuard(int maxBurst = AppVolumePolicy.MaxBurstAttempts, TimeSpan? window = null, TimeSpan? cooldown = null)
    {
        _maxBurst = Math.Max(1, maxBurst);
        _window = window ?? AppVolumePolicy.BurstWindow;
        _cooldown = cooldown ?? AppVolumePolicy.SuppressionCooldown;
    }

    public AppVolumeGuardDecision TryAcquire(string sessionKey, DateTime utcNow)
    {
        if (string.IsNullOrEmpty(sessionKey)) return AppVolumeGuardDecision.Allow;
        if (!_entries.TryGetValue(sessionKey, out var entry))
        {
            entry = new Entry();
            _entries[sessionKey] = entry;
        }

        if (utcNow < entry.SuppressedUntilUtc)
            return AppVolumeGuardDecision.Suppressed;

        while (entry.Stamps.Count > 0 && (utcNow - entry.Stamps.Peek()) > _window)
            entry.Stamps.Dequeue();

        if (entry.Stamps.Count >= _maxBurst)
        {
            entry.Stamps.Clear();
            entry.SuppressedUntilUtc = utcNow + _cooldown;
            return AppVolumeGuardDecision.JustSuppressed;
        }

        entry.Stamps.Enqueue(utcNow);
        return AppVolumeGuardDecision.Allow;
    }

    public void Reset(string sessionKey)
    {
        if (!string.IsNullOrEmpty(sessionKey)) _entries.Remove(sessionKey);
    }

    public void Clear() => _entries.Clear();
}
