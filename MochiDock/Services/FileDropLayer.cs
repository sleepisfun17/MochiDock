using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace MochiDock.Services;

/// <summary>
/// An invisible window that lies over the open dock while something is dragged from another program. Windows blocks the usual (OLE) drop from
/// a normal program such as File Explorer into this one, which runs as administrator. The older WM_DROPFILES can be let through, but only for
/// a window that is not an OLE drop target, and every WPF window is one. So this window gives that up and the dock keeps its own drag and drop.
/// </summary>
internal sealed class FileDropLayer : IDisposable
{
    private const int WM_DROPFILES = 0x0233, WM_COPYDATA = 0x004A, WM_COPYGLOBALDATA = 0x0049;
    private const int WS_POPUP = unchecked((int)0x80000000), WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80, SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, MSGFLT_ALLOW = 1;
    private static readonly IntPtr Topmost = new(-1);

    [DllImport("ole32.dll")] private static extern int RevokeDragDrop(IntPtr hwnd);
    [DllImport("shell32.dll")] private static extern void DragAcceptFiles(IntPtr hwnd, bool accept);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern uint DragQueryFileW(IntPtr drop, uint index, StringBuilder? name, uint size);
    [DllImport("shell32.dll")] private static extern void DragFinish(IntPtr drop);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr status);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    private readonly HwndSource _source;
    private (int, int, int, int) _placed;

    public event Action<IReadOnlyList<string>>? FilesDropped;
    public bool IsShown { get; private set; }
    internal IntPtr Handle => _source.Handle;

    public FileDropLayer(IntPtr owner)
    {
        _source = new HwndSource(new HwndSourceParameters("MochiDock file drop")
        {
            WindowStyle = WS_POPUP,
            ExtendedWindowStyle = WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
            ParentWindow = owner,   // for a pop-up this is the owner, which keeps the layer above the dock
            UsesPerPixelOpacity = true,
            Width = 1,
            Height = 1
        });
        // Nearly transparent, not transparent: Windows looks through pixels that have no color at all.
        _source.RootVisual = new System.Windows.Controls.Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0)) };
        _source.AddHook(Hook);
        RevokeDragDrop(Handle);
        foreach (int message in new[] { WM_DROPFILES, WM_COPYDATA, WM_COPYGLOBALDATA })
            if (!ChangeWindowMessageFilterEx(Handle, (uint)message, MSGFLT_ALLOW, IntPtr.Zero))
                AppLog.Warn("FileDrop", $"Windows did not allow message 0x{message:X} (error {Marshal.GetLastPInvokeError()}); files cannot be dragged onto the dock.");
        DragAcceptFiles(Handle, true);
    }

    /// <summary>Covers this part of the screen, in pixels.</summary>
    public void Show(int x, int y, int width, int height)
    {
        if (IsShown && _placed == (x, y, width, height)) return;
        _placed = (x, y, width, height);
        IsShown = true;
        SetWindowPos(Handle, Topmost, x, y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE | SWP_HIDEWINDOW);
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != WM_DROPFILES) return IntPtr.Zero;
        handled = true;
        var files = new List<string>();
        try
        {
            uint count = DragQueryFileW(wParam, 0xFFFFFFFF, null, 0);
            for (uint i = 0; i < count; i++)
            {
                uint length = DragQueryFileW(wParam, i, null, 0);
                var name = new StringBuilder((int)length + 1);
                if (DragQueryFileW(wParam, i, name, length + 1) > 0) files.Add(name.ToString());
            }
        }
        finally { DragFinish(wParam); }
        Hide();
        if (files.Count > 0) FilesDropped?.Invoke(files);
        return IntPtr.Zero;
    }

    public void Dispose() => _source.Dispose();
}
