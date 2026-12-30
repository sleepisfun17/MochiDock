using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MochiDock.Services;

/// <summary>
/// On-demand low-level mouse wheel listener for the Control Center system tray icon.
/// Because Windows <c>Shell_NotifyIconW</c> never forwards <c>WM_MOUSEWHEEL</c> to tray icons, this installs
/// <c>WH_MOUSE_LL</c> only while the pointer is hovering over the tray icon rect and immediately unhooks once the
/// pointer leaves — keeping zero global mouse hook active during normal desktop use or gaming.
/// </summary>
public sealed class TrayScrollHook : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int HitPadPx = 4;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    private readonly Dispatcher _dispatcher;
    private readonly LowLevelMouseProc _proc; // rooted so GC cannot collect the native callback
    private readonly DispatcherTimer _leaveTimer;
    private IntPtr _hook;
    private int _left, _top, _right, _bottom;
    private bool _disposed;

    /// <summary>Raised on the UI dispatcher when the user scrolls the mouse wheel over the tray icon (positive = up, negative = down).</summary>
    public event Action<int>? WheelScrolled;

    public TrayScrollHook(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookCallback;
        _leaveTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(350),
        };
        _leaveTimer.Tick += (_, _) => CheckLeave();
    }

    /// <summary>Updates the tray icon's hit rectangle and ensures the wheel hook is active while hovered.</summary>
    public void Activate(int left, int top, int right, int bottom)
    {
        if (_disposed || right <= left || bottom <= top) return;
        _left = left - HitPadPx;
        _top = top - HitPadPx;
        _right = right + HitPadPx;
        _bottom = bottom + HitPadPx;

        if (_hook == IntPtr.Zero)
        {
            IntPtr hMod = GetModuleHandleW(null);
            _hook = SetWindowsHookExW(WH_MOUSE_LL, _proc, hMod, 0);
            if (_hook == IntPtr.Zero)
            {
                AppLog.Warn("TrayScroll", $"SetWindowsHookExW(WH_MOUSE_LL) failed: {Marshal.GetLastWin32Error()}");
                return;
            }
        }
        if (!_leaveTimer.IsEnabled) _leaveTimer.Start();
    }

    /// <summary>Immediately detaches the mouse hook (called when the pointer leaves or the tray icon is hidden).</summary>
    public void Deactivate()
    {
        _leaveTimer.Stop();
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private void CheckLeave()
    {
        if (_disposed || _hook == IntPtr.Zero)
        {
            _leaveTimer.Stop();
            return;
        }
        if (!GetCursorPos(out var pt) || !Contains(pt.X, pt.Y))
            Deactivate();
    }

    private bool Contains(int x, int y) => x >= _left && x <= _right && y >= _top && y <= _bottom;

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == (IntPtr)WM_MOUSEWHEEL && lParam != IntPtr.Zero)
        {
            var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            if (Contains(data.pt.X, data.pt.Y))
            {
                short delta = unchecked((short)((data.mouseData >> 16) & 0xFFFF));
                if (delta != 0 && !_dispatcher.HasShutdownStarted)
                {
                    int captured = delta;
                    _dispatcher.BeginInvoke(() => WheelScrolled?.Invoke(captured));
                }
                return (IntPtr)1; // swallow wheel so the Windows taskbar doesn't scroll
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        WheelScrolled = null;
        Deactivate();
    }
}
