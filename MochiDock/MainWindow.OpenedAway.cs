using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock;

/// <summary>Closes the dock again after a taskbar readout opened it, without taking the keyboard from the window in use.</summary>
public partial class MainWindow
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    private DispatcherTimer? _openedAwayTimer;
    private OpenedAway? _openedAway;
    private DateTime _openedAwayUtc;

    private void OpenFromTaskbar(TaskbarBlockKind kind)
    {
        _viewModel.OpenTaskbarBlock(kind);
        if (!_viewModel.IsExpanded || _viewModel.IsPinned) return;
        _mouseLeaveTimer.Stop();   // pressing this block counted as a click elsewhere when the dock was already open
        MouseWasPressed();         // forget the click that opened it
        _openedAway = new OpenedAway(ForegroundApp.Current);
        _openedAwayUtc = DateTime.UtcNow;
        if (_openedAwayTimer == null)
        {
            _openedAwayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _openedAwayTimer.Tick += (_, _) => OpenedAwayTick();
        }
        _openedAwayTimer.Start();
    }

    private void OpenedAwayTick()
    {
        var step = _windowClosed || _openedAway == null ? OpenedAwayStep.Stop
            : _openedAway.Look(DateTime.UtcNow - _openedAwayUtc, _viewModel.IsExpanded && !_viewModel.IsPinned, ExpandedBorder.IsMouseOver || CompactContainer.IsMouseOver,
                MouseWasPressed(), ForegroundApp.Current, new WindowInteropHelper(this).Handle);
        if (step == OpenedAwayStep.Wait) return;
        _openedAwayTimer?.Stop();
        if (step != OpenedAwayStep.Close) return;
        // The usual close path: it still waits for an open menu, and entering the dock cancels it.
        _mouseLeaveTimer.Stop();
        _mouseLeaveTimer.Start();
    }

    // Down now, or pressed and released since the last call. Every button is asked, so each one's "since" starts again.
    private static bool MouseWasPressed()
    {
        bool pressed = false;
        foreach (int button in new[] { 0x01, 0x02, 0x04 }) pressed |= GetAsyncKeyState(button) != 0;
        return pressed;
    }
}
