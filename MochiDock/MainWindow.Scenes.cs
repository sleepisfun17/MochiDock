using System.Windows.Interop;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock;

// Desk scenes: their global shortcuts and the notice in the capsule (Settings > Scenes).
public partial class MainWindow
{
    private const int HOTKEY_ID_SCENE_BASE = 9200; // + position in _sceneHotkeys, up to DeskScenes.MaxCount
    private static readonly System.Windows.Media.Geometry SceneNoticeGeometry = FreezeNoticeGeometry(
        "M12,2L2,7L12,12L22,7ZM4.2,10.9L2,12L12,17L22,12L19.8,10.9L12,14.8ZM4.2,15.9L2,17L12,22L22,17L19.8,15.9L12,19.8Z");
    private readonly List<string> _sceneHotkeys = [];

    private void WatchScenes()
    {
        _viewModel.Scenes.Applying += OnSceneApplying;
        _viewModel.Scenes.Applied += OnSceneApplied;
        Closed += (_, _) =>
        {
            _viewModel.Scenes.Applying -= OnSceneApplying;
            _viewModel.Scenes.Applied -= OnSceneApplied;
        };
    }

    // The scene's own notice names the whole change, so the ones for the volume and the audio output stay away meanwhile.
    private void OnSceneApplying() => HoldAudioNotices(TimeSpan.FromSeconds(15));

    private void OnSceneApplied(DeskSceneResult result)
    {
        // Windows reports the change a moment after it was made.
        HoldAudioNotices(TimeSpan.FromSeconds(1.5));
        _viewModel.RefreshAudioDeviceName();
        if (!_windowClosed && !_privacyScreen.IsActive) ShowResolutionNotice(result.Notice, icon: SceneNoticeGeometry);
    }

    private DateTime _sceneAudioUntilUtc;
    private void HoldAudioNotices(TimeSpan length) => _sceneAudioUntilUtc = DateTime.UtcNow + length;

    private bool SceneOpensApps(CommandOption option) =>
        option.Kind == CommandKind.Scene && DeskScenes.Find(_viewModel.Settings.DeskScenes, option.Value) is { LaunchTargets.Count: > 0 };

    /// <summary>
    /// Registers the scenes' shortcuts to match the settings; safe to call repeatedly. Called after every other shortcut, so a scene never
    /// takes one of theirs. Problems go to Settings.
    /// </summary>
    private void ApplySceneHotkeys()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            UnregisterSceneHotkeys(hwnd);

            var problems = new List<string>();
            var used = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var scene in _viewModel.EnabledScenes.Where(s => s.Hotkey != null).Take(DeskScenes.MaxCount))
            {
                if (!HotkeyParser.TryParse(scene.Hotkey, out var hotkey, out string? error)) { problems.Add($"{scene.Name}: {error}"); continue; }
                if (!used.TryAdd(hotkey.Text, scene.Name)) { problems.Add($"{scene.Name}: {hotkey.Text} is already used by {used[hotkey.Text]}."); continue; }
                if (RegisterHotKey(hwnd, HOTKEY_ID_SCENE_BASE + _sceneHotkeys.Count, hotkey.Modifiers | MOD_NOREPEAT, hotkey.VirtualKey)) _sceneHotkeys.Add(scene.Id);
                else problems.Add($"{scene.Name}: {hotkey.Text} is already used by MochiDock or another program.");
            }
            _viewModel.SceneHotkeyProblem = string.Join(" ", problems);
            if (problems.Count > 0) AppLog.Warn("Scenes", _viewModel.SceneHotkeyProblem);
        }
        catch (Exception ex) { AppLog.Warn("Scenes", ex); }
    }

    private void UnregisterSceneHotkeys(IntPtr hwnd)
    {
        for (int i = 0; i < _sceneHotkeys.Count; i++) UnregisterHotKey(hwnd, HOTKEY_ID_SCENE_BASE + i);
        _sceneHotkeys.Clear();
    }

    /// <summary>Handles a WM_HOTKEY id if it is one of the scenes' shortcuts; returns false otherwise.</summary>
    private bool HandleSceneHotkey(int id)
    {
        int index = id - HOTKEY_ID_SCENE_BASE;
        if (index < 0 || index >= DeskScenes.MaxCount) return false;
        if (index < _sceneHotkeys.Count && !_privacyScreen.IsActive) _viewModel.ApplyScene(_sceneHotkeys[index]);
        return true;
    }
}
