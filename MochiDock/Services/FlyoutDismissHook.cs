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
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_KEYDOWN = 0x0100;
    private const uint VK_ESCAPE = 0x1B;

    private delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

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

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    private readonly Dispatcher _dispatcher;
    private readonly LowLevelHookProc _mouseProc;
    private readonly LowLevelHookProc _keyProc;
    private IntPtr _mouseHook;
    private IntPtr _keyHook;
    private volatile int _left, _top, _right, _bottom;
    private bool _disposed;

    /// <summary>Raised asynchronously on the UI dispatcher when a mouse button is pressed outside the flyout bounds, with its screen position in pixels.</summary>
    public event Action<int, int>? OutsideClicked;

    /// <summary>Raised asynchronously on the UI dispatcher when Escape is pressed while the flyout is open.</summary>
    public event Action? EscapePressed;

    public FlyoutDismissHook(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _mouseProc = MouseHookCallback;
        _keyProc = KeyHookCallback;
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
        if (_disposed) return;
        IntPtr hMod = GetModuleHandleW(null);
        if (_mouseHook == IntPtr.Zero)
        {
            _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseProc, hMod, 0);
            if (_mouseHook == IntPtr.Zero)
                AppLog.Warn("FlyoutDismiss", $"SetWindowsHookExW(WH_MOUSE_LL) failed: {Marshal.GetLastWin32Error()}");
        }
        if (_keyHook == IntPtr.Zero)
        {
            _keyHook = SetWindowsHookExW(WH_KEYBOARD_LL, _keyProc, hMod, 0);
            if (_keyHook == IntPtr.Zero)
                AppLog.Warn("FlyoutDismiss", $"SetWindowsHookExW(WH_KEYBOARD_LL) failed: {Marshal.GetLastWin32Error()}");
        }
    }

    public void Stop()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        if (_keyHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyHook);
            _keyHook = IntPtr.Zero;
        }
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            int msg = unchecked((int)wParam.ToInt64());
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                bool inside = data.pt.X >= _left && data.pt.X <= _right && data.pt.Y >= _top && data.pt.Y <= _bottom;
                if (!inside && !_dispatcher.HasShutdownStarted)
                    _dispatcher.BeginInvoke(() => OutsideClicked?.Invoke(data.pt.X, data.pt.Y));
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            int msg = unchecked((int)wParam.ToInt64());
            if (msg == WM_KEYDOWN)
            {
                var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (data.vkCode == VK_ESCAPE && !_dispatcher.HasShutdownStarted)
                    _dispatcher.BeginInvoke(() => EscapePressed?.Invoke());
            }
        }
        return CallNextHookEx(_keyHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        OutsideClicked = null;
        EscapePressed = null;
        Stop();
    }
}
