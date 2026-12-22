using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MochiDock.Views;

namespace MochiDock.Services;

/// <summary>
/// Lets the user drag a box, or click one pixel, on a still picture of the displays. The pictures are taken first, so a menu or a moment of a video
/// stays readable, and are dropped when the choice is made.
/// </summary>
public sealed class ScreenAreaPicker : IDisposable
{
    private readonly List<ScreenAreaWindow> _windows = new();
    private TaskCompletionSource<(BitmapSource, Int32Rect)?>? _choice;

    public bool IsOpen => _choice != null;

    /// <summary>The chosen part as PNG, or null when the user stopped. Call on the UI thread, one at a time.</summary>
    public async Task<byte[]?> PickAsync(string theme) =>
        await ChooseAsync(theme, color: false) is var (source, area) ? await Task.Run(() => ScreenPicture.Crop(source, area)) : null;

    /// <summary>The color of the clicked pixel, "#FFD43B", or null when the user stopped.</summary>
    public async Task<string?> PickColorAsync(string theme)
    {
        if (await ChooseAsync(theme, color: true) is not var (source, area)) return null;
        var color = ScreenPicture.ColorAt(source, area.X, area.Y);
        return MochiDock.Core.ScreenColor.Hex(color.R, color.G, color.B);
    }

    private async Task<(BitmapSource, Int32Rect)?> ChooseAsync(string theme, bool color)
    {
        if (IsOpen) return null;
        var pictures = MultiMonitorHelper.GetAllMonitors().Select(m => (m.Screen.Bounds, m.IsPrimary, Picture: ScreenPicture.Take(m.Screen.Bounds))).Where(m => m.Picture != null).ToList();
        if (pictures.Count == 0) return null;
        var choice = _choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            foreach (var (bounds, _, picture) in pictures)
            {
                var window = new ScreenAreaWindow(bounds, picture!, theme, color);
                window.Chosen += part => choice.TrySetResult((picture!, part));
                window.Stopped += Cancel;
                _windows.Add(window);
            }
            foreach (var window in _windows) window.Show();
            (_windows.Find(w => w.IsUnderPointer) ?? _windows[Math.Max(0, pictures.FindIndex(m => m.IsPrimary))]).Activate();
            // Another program coming forward ends it; going from one display to another does not.
            foreach (var window in _windows)
                window.Deactivated += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (!_windows.Exists(w => w.IsActive)) Cancel(); });
            return await choice.Task;
        }
        finally
        {
            CloseWindows();
            _choice = null;
        }
    }

    public void Cancel() => _choice?.TrySetResult(null);

    private void CloseWindows()
    {
        var open = _windows.ToArray();
        _windows.Clear();
        foreach (var window in open)
        {
            try { window.Close(); }
            catch (Exception ex) { AppLog.Warn("ScreenText", ex); }
        }
    }

    public void Dispose()
    {
        Cancel();
        CloseWindows();
    }
}
