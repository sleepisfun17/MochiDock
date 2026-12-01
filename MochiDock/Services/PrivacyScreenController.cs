using MochiDock.Core;
using MochiDock.ViewModels;
using MochiDock.Views;

namespace MochiDock.Services;

/// <summary>
/// Manages full-screen <see cref="PrivacyScreenWindow"/> overlays across all connected monitors.
/// </summary>
public sealed class PrivacyScreenController : IDisposable
{
    private readonly List<PrivacyScreenWindow> _windows = new();
    private PrivacyScreenWindow? _primaryWindow;
    private bool _hasPin;

    public bool IsActive => _windows.Count > 0;
    public event Action<bool>? ActiveChanged;

    public void Toggle(MainViewModel viewModel)
    {
        if (IsActive)
        {
            if (_hasPin) _primaryWindow?.ShowPinPrompt();
            else Dismiss();
            return;
        }

        Activate(viewModel);
    }

    public void Activate(MainViewModel viewModel)
    {
        if (IsActive) return;

        var settings = viewModel.Settings;
        string storedHash = settings.PrivacyScreenPinHash;
        _hasPin = PrivacyScreenPolicy.HasPin(storedHash);

        var monitors = MultiMonitorHelper.GetAllMonitors();
        if (monitors.Count == 0) return;

        bool anyPrimary = monitors.Any(m => m.IsPrimary);

        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            bool isPrimary = m.IsPrimary || (!anyPrimary && i == 0);

            var win = new PrivacyScreenWindow(
                bounds: m.Screen.Bounds,
                isPrimary: isPrimary,
                pureBlack: settings.PrivacyScreenPureBlack,
                hasPin: _hasPin,
                theme: viewModel.CapsuleTheme,
                mascotChoice: settings.Mascot,
                onWakeRequested: () =>
                {
                    if (_hasPin) _primaryWindow?.ShowPinPrompt();
                    else Dismiss();
                },
                verifyPin: candidate => PrivacyScreenPolicy.VerifyPin(candidate, storedHash),
                onUnlocked: Dismiss);

            _windows.Add(win);
            if (isPrimary) _primaryWindow = win;
        }

        foreach (var win in _windows) win.Show();
        _primaryWindow?.Activate();
        ActiveChanged?.Invoke(true);
    }

    public void Dismiss()
    {
        if (_windows.Count == 0) return;
        var copy = _windows.ToArray();
        _windows.Clear();
        _primaryWindow = null;

        foreach (var win in copy)
        {
            try { win.Close(); }
            catch (Exception ex) { AppLog.Warn("PrivacyScreen", ex); }
        }
        ActiveChanged?.Invoke(false);
    }

    public void Dispose() => Dismiss();
}
