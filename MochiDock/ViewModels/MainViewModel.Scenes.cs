using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>Desk scenes: named sets of changes applied by a chip, a shortcut or the command box (<see cref="DeskSceneService"/>).</summary>
public partial class MainViewModel : IDeskSceneHost
{
    /// <summary>How long a scene's quiet mode holds notifications when nobody ends it before.</summary>
    public static readonly TimeSpan SceneQuietLength = TimeSpan.FromHours(8);

    private DeskSceneService? _scenes;
    public DeskSceneService Scenes => _scenes ??= new DeskSceneService(this);

    /// <summary>The scenes the user turned on: the only ones the dock, the command box and the shortcuts offer.</summary>
    public IReadOnlyList<DeskScene> EnabledScenes => _settings.DeskScenes.Where(s => s.Enabled).ToList();

    private string _sceneHotkeyProblem = "";
    /// <summary>Why one or more scene shortcuts are not active; empty when all work. Set by the dock window.</summary>
    public string SceneHotkeyProblem
    {
        get => _sceneHotkeyProblem;
        set { if (_sceneHotkeyProblem == value) return; _sceneHotkeyProblem = value; OnPropertyChanged(); }
    }

    /// <summary>Changes the list of scenes: saves it, registers the shortcuts again and refreshes every list of scenes.</summary>
    public void UpdateScenes(Action<List<DeskScene>> change)
    {
        UpdateSettings(x =>
        {
            change(x.DeskScenes);
            x.DeskScenes = DeskScenes.Normalize(x.DeskScenes);
        }, SettingsApply.Hotkey);
        _scenes?.OnScenesChanged();
    }

    public void ApplyScene(string id) => UiAsync.Fire(() => Scenes.ApplySceneAsync(id), "Scenes");

    IReadOnlyList<DeskScene> IDeskSceneHost.Scenes => _settings.DeskScenes;

    bool IDeskSceneHost.SetAudioOutput(string deviceId)
    {
        // Windows accepts the id of a device that is not connected, so look for it first.
        var device = _audioService.GetPlaybackDevices().FirstOrDefault(d => string.Equals(d.Id, deviceId, StringComparison.OrdinalIgnoreCase));
        return device != null && (device.IsDefault || _audioService.SetDefaultPlaybackDevice(device.Id));
    }

    bool IDeskSceneHost.SetMasterVolume(int percent) => _audioService.SetMasterVolume(percent);

    bool IDeskSceneHost.ApplyBrightnessPreset(string presetName) =>
        _settings.BrightnessPresets.FirstOrDefault(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)) is { } preset
        && BrightnessPresetWriter.Apply(preset);

    bool IDeskSceneHost.Launch(LaunchTarget target) => ShellLauncher.Open(target);

    void IDeskSceneHost.SetQuiet(bool quiet)
    {
        if (!quiet) { if (NotificationsSnoozedUntil != null) SnoozeNotifications(TimeSpan.Zero); }
        // A longer snooze the user set stays.
        else if (NotificationsSnoozedUntil is not { } until || until < DateTime.Now + SceneQuietLength) SnoozeNotifications(SceneQuietLength);
    }

    void IDeskSceneHost.ApplyTheme(string theme) => UpdateSettings(x => x.CapsuleTheme = ThemePolicy.Normalize(theme), SettingsApply.Theme);

    void IDeskSceneHost.ApplyMascot(string mascot) => ApplyMascotChoice(mascot);

    void IDeskSceneHost.StartFocus(int minutes)
    {
        // A session already under way goes on: applying the scene again must not lose its time.
        if (_pomodoroService.IsWork) return;
        if (!ShowPomodoroTab) ShowPomodoroTab = true;
        StartPomodoro(minutes);
    }
}
