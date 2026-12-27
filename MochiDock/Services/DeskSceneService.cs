using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Services;

/// <summary>
/// What a scene can change. The first four calls may block on hardware or on starting a program, so they run on a worker thread; the
/// others belong to the UI and run where <see cref="DeskSceneService.ApplySceneAsync"/> was called. A call that returns false or throws
/// only loses that one action.
/// </summary>
public interface IDeskSceneHost
{
    IReadOnlyList<DeskScene> Scenes { get; }

    bool SetAudioOutput(string deviceId);
    bool SetMasterVolume(int percent);
    bool ApplyBrightnessPreset(string presetName);
    /// <summary>Opens a link or program with the user's normal rights, never MochiDock's own.</summary>
    bool Launch(LaunchTarget target);

    void SetQuiet(bool quiet);
    void ApplyTheme(string theme);
    void ApplyMascot(string mascot);
    void StartFocus(int minutes);
}

/// <summary>How a scene went: how many actions worked and what did not.</summary>
public sealed record DeskSceneResult(string SceneId, string Name, int Applied, IReadOnlyList<string> Failed, bool Cancelled = false)
{
    /// <summary>The short line for the capsule.</summary>
    public string Notice => Applied == 0 && Failed.Count == 0 ? $"{Name} changes nothing yet"
        : Failed.Count == 0 ? $"{Name} scene on"
        : Applied == 0 ? $"{Name}: nothing could be changed"
        : Failed.Count == 1 ? $"{Name} on, but not the {Failed[0]}"
        : $"{Name} on, but {Failed.Count} parts failed";
}

/// <summary>
/// Applies desk scenes. Each action is tried by itself, so a disconnected monitor or headset never stops the rest; failures are logged
/// and named in the result. One scene runs at a time: asking for the running one again returns the same run, and asking for another
/// stops the first after the action it is on. Call it from one thread (the UI thread in the app).
/// </summary>
public sealed class DeskSceneService(IDeskSceneHost host) : IDisposable
{
    private CancellationTokenSource? _cts;
    private Task<DeskSceneResult?>? _running;
    private string? _runningId;
    private bool _disposed;

    /// <summary>The scene applied last, until another one is or it is deleted. Not saved: after a restart the desktop may be different.</summary>
    public string? ActiveSceneId { get; private set; }

    public event Action? ActiveSceneChanged;
    /// <summary>Raised before a scene's first action.</summary>
    public event Action? Applying;
    /// <summary>Raised when a scene has finished. Not raised for one that another scene or the shutdown stopped.</summary>
    public event Action<DeskSceneResult>? Applied;

    /// <summary>Applies a scene, also one that is turned off (Settings tests it that way). Null when there is no such scene.</summary>
    public Task<DeskSceneResult?> ApplySceneAsync(string sceneId)
    {
        if (_disposed || DeskScenes.Find(host.Scenes, sceneId) is not { } scene) return Task.FromResult<DeskSceneResult?>(null);
        if (_running is { IsCompleted: false } same && _runningId == sceneId) return same;

        var previous = _running;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _runningId = sceneId;
        // A copy: Settings may change the scene while it runs.
        return _running = RunAsync(scene.Copy(), previous, cts);
    }

    /// <summary>Forgets the active scene when it was deleted.</summary>
    public void OnScenesChanged()
    {
        if (ActiveSceneId != null && DeskScenes.Find(host.Scenes, ActiveSceneId) is null) SetActive(null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts?.Cancel();
    }

    private async Task<DeskSceneResult?> RunAsync(DeskScene scene, Task? previous, CancellationTokenSource cts)
    {
        var token = cts.Token;
        int applied = 0;
        var failed = new List<string>();
        try
        {
            // The stopped scene finishes the action it is on first, so its device or volume cannot land on top of this one's.
            if (previous != null) await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            if (token.IsCancellationRequested) return Stopped();
            Applying?.Invoke();

            // The device before the volume, because every device has its own volume. Without the device the volume still counts.
            if (scene.AudioOutputDeviceId is { } device) await Hardware("audio output", () => host.SetAudioOutput(device));
            if (scene.MasterVolumePercent is { } volume) await Hardware("volume", () => host.SetMasterVolume(volume));
            if (scene.MonitorBrightnessPreset is { } preset) await Hardware("brightness", () => host.ApplyBrightnessPreset(preset));
            if (scene.QuietMode is { } quiet) Do("quiet mode", () => host.SetQuiet(quiet));
            if (scene.ThemeId is { } theme) Do("theme", () => host.ApplyTheme(theme));
            if (scene.MascotId is { } mascot) Do("mascot", () => host.ApplyMascot(mascot));
            if (scene.StartFocusMinutes is { } minutes) Do("focus timer", () => host.StartFocus(minutes));
            foreach (string line in scene.LaunchTargets)
            {
                if (LaunchTarget.TryParse(line, out var target, out string problem)) await Hardware(target.Name, () => host.Launch(target));
                else Fail("launch list", problem);
            }
            if (token.IsCancellationRequested) return Stopped();

            var result = new DeskSceneResult(scene.Id, scene.Name, applied, failed);
            // It may have been deleted while it ran.
            if (applied > 0 && DeskScenes.Find(host.Scenes, scene.Id) != null) SetActive(scene.Id);
            Applied?.Invoke(result);
            return result;
        }
        finally
        {
            if (ReferenceEquals(_cts, cts)) _cts = null;
            cts.Dispose();
        }

        DeskSceneResult Stopped() => new(scene.Id, scene.Name, applied, failed, Cancelled: true);

        void Fail(string part, string reason)
        {
            failed.Add(part);
            AppLog.Warn("Scenes", $"A scene could not set the {part}: {reason}");
        }

        async Task Hardware(string part, Func<bool> action)
        {
            if (token.IsCancellationRequested) return;
            try
            {
                if (await Task.Run(action)) applied++;
                else Fail(part, "it is not available.");
            }
            catch (Exception ex) { Fail(part, ex.Message); }
        }

        void Do(string part, Action action)
        {
            if (token.IsCancellationRequested) return;
            try { action(); applied++; }
            catch (Exception ex) { Fail(part, ex.Message); }
        }
    }

    private void SetActive(string? id)
    {
        if (ActiveSceneId == id) return;
        ActiveSceneId = id;
        ActiveSceneChanged?.Invoke();
    }
}
