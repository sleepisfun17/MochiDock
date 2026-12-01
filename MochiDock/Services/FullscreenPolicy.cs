using System.Runtime.InteropServices;
using System.Text;

namespace MochiDock.Services;

public static class FullscreenPolicy
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out Rect r);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);

    private static bool TryGetForegroundOnTargetMonitor(
        IntPtr own,
        string? targetMonitor,
        out IntPtr hwnd,
        out MonitorScreen? fgScreen)
    {
        hwnd = GetForegroundWindow();
        fgScreen = null;
        if (hwnd == IntPtr.Zero || hwnd == own || hwnd == GetShellWindow()) return false;

        var cls = new StringBuilder(64);
        if (GetClassName(hwnd, cls, cls.Capacity) > 0)
        {
            string name = cls.ToString();
            if (name is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return false;
        }

        fgScreen = MultiMonitorHelper.FromHandle(hwnd);
        if (fgScreen == null) return false;
        var dockScreen = MultiMonitorHelper.GetTargetScreen(targetMonitor);
        if (dockScreen != null && !string.Equals(fgScreen.DeviceName, dockScreen.DeviceName, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    public static bool IsFullscreen(IntPtr own, string? targetMonitor = null)
    {
        if (!TryGetForegroundOnTargetMonitor(own, targetMonitor, out var h, out var fgScreen) || fgScreen == null)
            return false;
        if (!GetWindowRect(h, out var r)) return false;

        var bounds = fgScreen.Bounds;
        return r.Left <= bounds.Left && r.Top <= bounds.Top && r.Right >= bounds.Right && r.Bottom >= bounds.Bottom;
    }

    public static bool IsMaximizedOnMonitor(IntPtr own, string? targetMonitor = null)
    {
        if (!TryGetForegroundOnTargetMonitor(own, targetMonitor, out var h, out _))
            return false;

        return IsZoomed(h);
    }
}