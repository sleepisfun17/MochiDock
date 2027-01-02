using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MochiDock.Services;

/// <summary>
/// Minimal Win32 <c>Shell_NotifyIconW</c> tray icon attached to an existing window HWND.
/// Avoids pulling in <c>System.Windows.Forms</c> / <c>System.Drawing</c>.
/// Supports multiple icons on one window via distinct <c>iconId</c> and <c>callbackMessage</c> values.
/// </summary>
public sealed class Win32TrayIcon : IDisposable
{
    public const int CallbackMessage = 0x8101; // WM_APP + 257
    public const int ControlCenterCallbackMessage = 0x8102; // WM_APP + 258

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_INFO = 0x00000010;
    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIIF_INFO = 0x00000001;
    private const uint NIIF_NOSOUND = 0x00000010;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const uint LR_DEFAULTSIZE = 0x00000040;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_MBUTTONUP = 0x0208;
    private const int WM_CONTEXTMENU = 0x007B;

    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NOTIFYICONIDENTIFIER
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint cPlanes, uint cBitsPerPel, IntPtr lpvBits);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    private readonly uint _iconId;
    private readonly int _callbackMessage;
    private string _tooltip;
    private readonly IntPtr _iconHandle;
    private readonly bool _ownsIcon;
    private IntPtr _hwnd;
    private bool _visible;
    private bool _added;
    private bool _disposed;

    public event Action? LeftClick;
    public event Action? DoubleClick;
    public event Action? RightClick;
    public event Action? MiddleClick;
    public event Action? HoverMoved;

    public Win32TrayIcon(string? iconPath, string tooltip, uint iconId = 1, int callbackMessage = CallbackMessage)
    {
        _iconId = iconId;
        _callbackMessage = callbackMessage;
        _tooltip = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        if (!string.IsNullOrWhiteSpace(iconPath) && System.IO.File.Exists(iconPath))
        {
            _iconHandle = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
            _ownsIcon = _iconHandle != IntPtr.Zero;
        }
        if (_iconHandle == IntPtr.Zero)
        {
            _iconHandle = LoadIconW(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
        }
    }

    public Win32TrayIcon(IntPtr iconHandle, bool ownsIcon, string tooltip, uint iconId, int callbackMessage)
    {
        _iconId = iconId;
        _callbackMessage = callbackMessage;
        _tooltip = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        if (iconHandle != IntPtr.Zero)
        {
            _iconHandle = iconHandle;
            _ownsIcon = ownsIcon;
        }
        else
        {
            _iconHandle = LoadIconW(IntPtr.Zero, new IntPtr(32512));
        }
    }

    /// <summary>
    /// Renders a crisp 32×32 rounded sliders tray icon (matching MochiDock's Controls icon) into an owned HICON
    /// with high contrast on both dark and light Windows taskbars.
    /// </summary>
    public static IntPtr CreateControlCenterIconHandle()
    {
        const int size = 32;
        try
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                // Subtle dark rounded badge with crisp light rim so the sliders stay legible on light and dark taskbars.
                var badgeBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 24, 32));
                var rimPen = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromRgb(94, 102, 124)), 1.5);
                dc.DrawRoundedRectangle(badgeBrush, rimPen, new Rect(1.5, 1.5, size - 3, size - 3), 8, 8);

                var stroke = new System.Windows.Media.Pen(System.Windows.Media.Brushes.White, 2.5)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                var accentFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(48, 209, 88));

                // Top slider bar + mint knob
                dc.DrawLine(stroke, new System.Windows.Point(7, 11.5), new System.Windows.Point(25, 11.5));
                dc.DrawEllipse(accentFill, null, new System.Windows.Point(19.5, 11.5), 3.4, 3.4);

                // Bottom slider bar + white knob
                dc.DrawLine(stroke, new System.Windows.Point(7, 20.5), new System.Windows.Point(25, 20.5));
                dc.DrawEllipse(System.Windows.Media.Brushes.White, null, new System.Windows.Point(12.5, 20.5), 3.4, 3.4);
            }

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            byte[] pixels = new byte[size * size * 4];
            rtb.CopyPixels(pixels, size * 4, 0);

            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = size,
                biHeight = -size, // top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            };

            IntPtr colorBmp = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
            if (colorBmp == IntPtr.Zero || bits == IntPtr.Zero) return IntPtr.Zero;

            IntPtr maskBmp = IntPtr.Zero;
            try
            {
                Marshal.Copy(pixels, 0, bits, pixels.Length);
                maskBmp = CreateBitmap(size, size, 1, 1, IntPtr.Zero);
                if (maskBmp == IntPtr.Zero) return IntPtr.Zero;

                var iconInfo = new ICONINFO
                {
                    fIcon = true,
                    hbmColor = colorBmp,
                    hbmMask = maskBmp,
                };
                return CreateIconIndirect(ref iconInfo);
            }
            finally
            {
                if (maskBmp != IntPtr.Zero) DeleteObject(maskBmp);
                DeleteObject(colorBmp);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrayIcon", ex);
            return IntPtr.Zero;
        }
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            _visible = value;
            if (_disposed || _hwnd == IntPtr.Zero) return;
            if (value) AddOrUpdate();
            else Delete();
        }
    }

    public void Attach(IntPtr hwnd)
    {
        if (_disposed || hwnd == IntPtr.Zero) return;
        _hwnd = hwnd;
        if (_visible) AddOrUpdate();
    }

    /// <summary>Updates the hover tooltip text without re-adding the tray icon.</summary>
    public void SetTooltip(string tooltip)
    {
        if (_disposed || string.IsNullOrEmpty(tooltip)) return;
        string clamped = tooltip.Length > 127 ? tooltip[..127] : tooltip;
        if (string.Equals(_tooltip, clamped, StringComparison.Ordinal)) return;
        _tooltip = clamped;
        if (!_tooltipHidden) SendTooltip();
    }

    private bool _tooltipHidden;

    /// <summary>Takes the tooltip away for as long as something else shows above the icon.</summary>
    public bool TooltipHidden
    {
        get => _tooltipHidden;
        set
        {
            if (_tooltipHidden == value) return;
            _tooltipHidden = value;
            if (!_disposed) SendTooltip();
        }
    }

    private void SendTooltip()
    {
        if (_added && _hwnd != IntPtr.Zero)
        {
            var data = CreateBaseData();
            data.uFlags = NIF_TIP;
            Shell_NotifyIconW(NIM_MODIFY, ref data);
        }
    }

    /// <summary>Returns the physical-pixel bounding rectangle of this tray icon, when available from Windows.</summary>
    public bool TryGetRect(out int left, out int top, out int right, out int bottom)
    {
        if (!_disposed && _hwnd != IntPtr.Zero && _added)
        {
            var id = new NOTIFYICONIDENTIFIER
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
                hWnd = _hwnd,
                uID = _iconId,
            };
            if (Shell_NotifyIconGetRect(ref id, out var rect) == 0 && rect.Right > rect.Left && rect.Bottom > rect.Top)
            {
                left = rect.Left;
                top = rect.Top;
                right = rect.Right;
                bottom = rect.Bottom;
                return true;
            }
        }
        left = top = right = bottom = 0;
        return false;
    }

    /// <summary>Returns the physical-pixel center of this tray icon (or cursor position as fallback) for anchoring a flyout.</summary>
    public bool TryGetAnchorPoint(out int x, out int y)
    {
        if (TryGetRect(out int left, out int top, out int right, out int bottom))
        {
            x = (left + right) / 2;
            y = (top + bottom) / 2;
            return true;
        }
        if (GetCursorPos(out var pt))
        {
            x = pt.X;
            y = pt.Y;
            return true;
        }
        x = y = 0;
        return false;
    }

    public bool ProcessMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (_disposed) return false;
        if (TaskbarCreatedMessage != 0 && (uint)msg == TaskbarCreatedMessage)
        {
            _added = false;
            if (_visible && _hwnd != IntPtr.Zero) AddOrUpdate();
            return false;
        }
        if (msg != _callbackMessage) return false;

        int notifyMsg = unchecked((int)(lParam.ToInt64() & 0xFFFF));
        switch (notifyMsg)
        {
            case WM_MOUSEMOVE:
                HoverMoved?.Invoke();
                return true;
            case WM_LBUTTONUP:
                LeftClick?.Invoke();
                return true;
            case WM_LBUTTONDBLCLK:
                DoubleClick?.Invoke();
                return true;
            case WM_MBUTTONUP:
                MiddleClick?.Invoke();
                return true;
            case WM_RBUTTONUP:
            case WM_CONTEXTMENU:
                RightClick?.Invoke();
                return true;
            default:
                return false;
        }
    }

    public void ShowBalloonTip(int timeoutMs, string title, string text)
    {
        if (_disposed || _hwnd == IntPtr.Zero) return;
        if (!_added) AddOrUpdate();
        var data = CreateBaseData();
        data.uFlags = NIF_INFO;
        data.szInfoTitle = title.Length > 63 ? title[..63] : title;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        data.dwInfoFlags = NIIF_INFO | NIIF_NOSOUND;   // MochiDock plays its own sound; Windows' one ignores its volume and its sound switch
        data.uTimeoutOrVersion = (uint)Math.Clamp(timeoutMs, 1000, 30000);
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    private NOTIFYICONDATAW CreateBaseData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = _iconId,
        uCallbackMessage = (uint)_callbackMessage,
        hIcon = _iconHandle,
        szTip = _tooltipHidden ? "" : _tooltip,
        szInfo = "",
        szInfoTitle = ""
    };

    private void AddOrUpdate()
    {
        var data = CreateBaseData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        bool ok = Shell_NotifyIconW(_added ? NIM_MODIFY : NIM_ADD, ref data);
        if (!ok && _added) ok = Shell_NotifyIconW(NIM_ADD, ref data);
        _added = ok;
    }

    private void Delete()
    {
        if (!_added || _hwnd == IntPtr.Zero) return;
        var data = CreateBaseData();
        Shell_NotifyIconW(NIM_DELETE, ref data);
        _added = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Delete();
        if (_ownsIcon && _iconHandle != IntPtr.Zero) DestroyIcon(_iconHandle);
    }
}
