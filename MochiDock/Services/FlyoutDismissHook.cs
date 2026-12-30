using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MochiDock.Services;

/// <summary>
/// Lightweight low-level mouse click observer active ONLY while a non-activating flyout window (such as
/// <see cref="Views.ControlCenterWindow"/>) is visible. Never swallows or delays clicks — every click outside
/// the flyout passes straight through to the taskbar or target app while posting an asynchronous dismiss callback.
/// </summary>
public sealed class FlyoutDismissHook : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;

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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    private readonly Dispatcher _dispatcher;
    private readonly LowLevelMouseProc _proc;
    private IntPtr _hook;
    private volatile int _left, _top, _right, _bottom;
    private bool _disposed;

    /// <summary>Raised asynchronously on the UI dispatcher when a mouse button is pressed outside the flyout bounds.</summary>
    public event Action? OutsideClicked;

    public FlyoutDismissHook(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookCallback;
    }

    public void UpdateBounds(int left, int top, int right, int bottom)
    {
        _left = left;
        _top = top;
        _right = right;
        _bottom = bottom;
    }

    public void Start()
    {
        if (_disposed || _hook != IntPtr.Zero) return;
        IntPtr hMod = GetModuleHandleW(null);
        _hook = SetWindowsHookExW(WH_MOUSE_LL, _proc, hMod, 0);
        if (_hook == IntPtr.Zero)
            AppLog.Warn("FlyoutDismiss", $"SetWindowsHookExW(WH_MOUSE_LL) failed: {Marshal.GetLastWin32Error()}");
    }

    public void Stop()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            int msg = unchecked((int)wParam.ToInt64());
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                bool inside = data.pt.X >= _left && data.pt.X <= _right && data.pt.Y >= _top && data.pt.Y <= _bottom;
                if (!inside && !_dispatcher.HasShutdownStarted)
                    _dispatcher.BeginInvoke(() => OutsideClicked?.Invoke());
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        OutsideClicked = null;
        Stop();
    }
}
