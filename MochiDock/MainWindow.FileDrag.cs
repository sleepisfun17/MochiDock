using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock;

/// <summary>Opens the File shelf for files dragged from another program, and takes them (see <see cref="FileDropLayer"/>).</summary>
public partial class MainWindow
{
    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int size);

    private const uint EVENT_SYSTEM_CAPTURESTART = 0x0008, WINEVENT_SKIPOWNPROCESS = 0x0002;

    private WinEventProc? _dragStarted;   // kept: Windows holds only a pointer to it
    private IntPtr _dragHook;
    private DispatcherTimer? _fileDragTimer;
    private FileDragTracker? _fileDrag;
    private FileDropLayer? _dropLayer;
    private DateTime? _dragEndedUtc;
    private Views.Cards.ScriptCardView? _scriptCard;

    // Windows gives the mouse to a window of this class for as long as a drag between programs lasts, so nothing has to be watched before that.
    private void WatchFileDrags()
    {
        if (_dragHook != IntPtr.Zero) return;
        _dragStarted = (_, _, hwnd, _, _, _, _) =>
        {
            var name = new StringBuilder(32);
            if (GetClassNameW(hwnd, name, name.Capacity) > 0 && name.ToString() == "CLIPBRDWNDCLASS") FollowFileDrag();
        };
        _dragHook = SetWinEventHook(EVENT_SYSTEM_CAPTURESTART, EVENT_SYSTEM_CAPTURESTART, IntPtr.Zero, _dragStarted, 0, 0, WINEVENT_SKIPOWNPROCESS);
        if (_dragHook == IntPtr.Zero) AppLog.Warn("FileDrop", "Could not follow drags; the dock will not open for a dragged file.");
        Closed += (_, _) =>
        {
            if (_dragHook != IntPtr.Zero) UnhookWinEvent(_dragHook);
            _dragHook = IntPtr.Zero;
            _fileDragTimer?.Stop();
            _dropLayer?.Dispose();
        };
    }

    private bool IsScriptOpen => _viewModel.IsExpanded && _viewModel.ActiveCardType == IslandCardType.Script;

    private void FollowFileDrag()
    {
        if (_windowClosed || !IsVisible || (!_viewModel.ShowFileShelfTab && !IsScriptOpen)) return;
        EndFileDrag();
        _fileDrag = new FileDragTracker();
        if (_fileDragTimer == null)
        {
            _fileDragTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _fileDragTimer.Tick += (_, _) => FileDragTick();
        }
        _fileDragTimer.Start();
    }

    private void FileDragTick()
    {
        if (_windowClosed || _fileDrag == null) { _fileDragTimer?.Stop(); return; }
        if (_dragEndedUtc is { } ended)
        {
            // The files arrive just after the button is released.
            if (DateTime.UtcNow - ended > TimeSpan.FromMilliseconds(600)) EndFileDrag();
            return;
        }
        if (GetAsyncKeyState(0x01) >= 0 && GetAsyncKeyState(0x02) >= 0)
        {
            if (_dropLayer?.IsShown == true) _dragEndedUtc = DateTime.UtcNow;
            else EndFileDrag();
            return;
        }

        bool open = _viewModel.IsExpanded;
        var bounds = !IsVisible || _policyHidden || _privacyScreen.IsActive ? Rect.Empty : ScreenBounds(open ? ExpandedBorder : CompactPillBorder);
        bool over = GetCursorPos(out var at) && bounds.Contains(at.X, at.Y);
        switch (_fileDrag.Look(DateTime.UtcNow, over, open))
        {
            case FileDragStep.Open when IsScriptOpen || _viewModel.ShowFileShelfTab:
                _mouseLeaveTimer.Stop();
                _viewModel.IsDraggingInDock = true;   // the dock sees no mouse now, so it must not close by itself
                if (!IsScriptOpen) _viewModel.ShowFileShelf(rememberSelection: false);
                break;
            case FileDragStep.Close when !_viewModel.IsPinned:
                _viewModel.IsDraggingInDock = false;
                _viewModel.IsExpanded = false;
                break;
        }
        if (over && open && _fileDrag.IsShown)
        {
            if (_dropLayer == null)
            {
                _dropLayer = new FileDropLayer(new WindowInteropHelper(this).Handle);
                _dropLayer.FilesDropped += TakeDroppedFiles;
            }
            _dropLayer.Show((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
        }
        else _dropLayer?.Hide();
        _viewModel.IsFileDragOver = _dropLayer?.IsShown == true;
    }

    private static Rect ScreenBounds(FrameworkElement element) =>
        !element.IsVisible || PresentationSource.FromVisual(element) == null ? Rect.Empty
            : new Rect(element.PointToScreen(new System.Windows.Point(0, 0)), element.PointToScreen(new System.Windows.Point(element.ActualWidth, element.ActualHeight)));

    private void TakeDroppedFiles(IReadOnlyList<string> files)
    {
        if (IsScriptOpen) _scriptCard?.LoadFile(files[0]);
        else _viewModel.AddShelfFiles(files);
        EndFileDrag();
    }

    private void EndFileDrag()
    {
        _fileDragTimer?.Stop();
        _dragEndedUtc = null;
        bool shown = _fileDrag?.IsShown == true;
        _fileDrag = null;
        _dropLayer?.Hide();
        _viewModel.IsFileDragOver = false;
        if (!shown) return;
        _viewModel.IsDraggingInDock = false;
        // The usual close path when the pointer is not on the dock any more.
        if (!GetCursorPos(out var at) || !ScreenBounds(ExpandedBorder).Contains(at.X, at.Y)) { _mouseLeaveTimer.Stop(); _mouseLeaveTimer.Start(); }
    }

    // Ctrl+V on the File shelf adds the files copied in File Explorer.
    private bool PasteFilesOnShelf()
    {
        if (!_viewModel.IsExpanded || _viewModel.ActiveCardType != IslandCardType.FileShelf) return false;
        try
        {
            if (!System.Windows.Clipboard.ContainsFileDropList()) return false;
            _viewModel.AddShelfFiles(System.Windows.Clipboard.GetFileDropList().Cast<string>().ToList());
            return true;
        }
        catch (ExternalException ex) { AppLog.Warn("FileDrop", ex); return false; }
    }
}
