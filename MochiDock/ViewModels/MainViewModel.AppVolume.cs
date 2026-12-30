using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// Shared per-application audio mixer state, persistent volume/mute locks (solving Store/Electron apps like WhatsApp
/// resetting to 100% on launch), and the separate Control Center tray icon preference.
/// </summary>
public partial class MainViewModel
{
    private AppVolumeGuardService? _appVolumeGuard;

    /// <summary>Shared WASAPI per-app session reader/writer used by Media, Controls, and the tray Control Center.</summary>
    public AudioSessionService AudioSessions { get; } = new();

    /// <summary>Background event-driven enforcer for pinned per-app volumes (idle when no apps are pinned).</summary>
    public AppVolumeGuardService? AppVolumeGuard => _appVolumeGuard;

    /// <summary>Raised whenever any app's pinned volume/mute lock is added, updated, or removed.</summary>
    public event Action? PinnedAppVolumesChanged;

    private void InitAppVolumeGuard()
    {
        _appVolumeGuard = new AppVolumeGuardService(_audioService);
        _appVolumeGuard.Configure(_settings.PinnedAppVolumes);
    }

    public bool ShowControlCenterTrayIcon
    {
        get => _settings?.ShowControlCenterTrayIcon ?? false;
        set
        {
            if (_settings == null || _settings.ShowControlCenterTrayIcon == value) return;
            UpdateSettings(x => x.ShowControlCenterTrayIcon = value, SettingsApply.TrayIcon);
            OnPropertyChanged();
        }
    }

    public int VolumeScrollStep
    {
        get => AudioMixer.NormalizeVolumeScrollStep(_settings?.VolumeScrollStep ?? AudioMixer.DefaultVolumeScrollStep);
        set
        {
            int clean = AudioMixer.NormalizeVolumeScrollStep(value);
            if (_settings == null || _settings.VolumeScrollStep == clean) return;
            UpdateSettings(x => x.VolumeScrollStep = clean, SettingsApply.None);
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<AppVolumeLock> GetPinnedAppVolumes() =>
        AppVolumePolicy.NormalizeLocks(_settings?.PinnedAppVolumes);

    public IReadOnlySet<string> GetPinnedAppVolumeKeys()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_settings?.PinnedAppVolumes != null)
        {
            foreach (var l in _settings.PinnedAppVolumes)
            {
                string key = AppVolumePolicy.NormalizeKey(l.AppKey);
                if (key.Length > 0) set.Add(key);
            }
        }
        return set;
    }

    public bool IsAppVolumePinned(string? appKey)
    {
        string key = AppVolumePolicy.NormalizeKey(appKey);
        if (key.Length == 0 || _settings?.PinnedAppVolumes == null) return false;
        return _settings.PinnedAppVolumes.Any(l => string.Equals(l.AppKey, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Pins an app's current volume/mute across restarts and audio outputs, or unpins it if already pinned.</summary>
    public bool ToggleAppVolumePin(string appKey, string displayName, int volumePercent, bool isMuted)
    {
        string key = AppVolumePolicy.NormalizeKey(appKey);
        if (key.Length == 0 || _settings == null) return false;

        bool nowPinned = false;
        UpdateSettings(s =>
        {
            var list = AppVolumePolicy.NormalizeLocks(s.PinnedAppVolumes);
            int idx = list.FindIndex(l => string.Equals(l.AppKey, key, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                list.RemoveAt(idx);
                nowPinned = false;
            }
            else if (list.Count < AppVolumePolicy.MaxLocks)
            {
                list.Add(new AppVolumeLock
                {
                    AppKey = key,
                    DisplayName = string.IsNullOrWhiteSpace(displayName) ? key : displayName.Trim(),
                    VolumePercent = AudioMixer.ClampVolumePercent(volumePercent),
                    IsMuted = isMuted,
                });
                nowPinned = true;
            }
            s.PinnedAppVolumes = list;
        }, SettingsApply.None);

        ApplyPinnedAppVolumesFromSettings();
        return nowPinned;
    }

    /// <summary>Updates the saved target volume/mute when the user adjusts an already-pinned app in MochiDock.</summary>
    public void UpdatePinnedAppVolumeIfLocked(string appKey, string displayName, int volumePercent, bool isMuted)
    {
        string key = AppVolumePolicy.NormalizeKey(appKey);
        if (key.Length == 0 || _settings?.PinnedAppVolumes == null) return;
        int clamped = AudioMixer.ClampVolumePercent(volumePercent);
        var existing = _settings.PinnedAppVolumes.FirstOrDefault(l => string.Equals(l.AppKey, key, StringComparison.OrdinalIgnoreCase));
        if (existing == null) return;
        if (existing.VolumePercent == clamped && existing.IsMuted == isMuted) return;

        UpdateSettings(s =>
        {
            var list = AppVolumePolicy.NormalizeLocks(s.PinnedAppVolumes);
            var target = list.FirstOrDefault(l => string.Equals(l.AppKey, key, StringComparison.OrdinalIgnoreCase));
            if (target != null)
            {
                target.VolumePercent = clamped;
                target.IsMuted = isMuted;
                if (!string.IsNullOrWhiteSpace(displayName)) target.DisplayName = displayName.Trim();
            }
            s.PinnedAppVolumes = list;
        }, SettingsApply.None);

        ApplyPinnedAppVolumesFromSettings();
    }

    public void ApplyPinnedAppVolumesFromSettings()
    {
        _appVolumeGuard?.Configure(_settings?.PinnedAppVolumes);
        PinnedAppVolumesChanged?.Invoke();
    }
}
