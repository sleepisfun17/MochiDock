using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MochiDock.Services;

/// <summary>
/// Extracts and caches small frozen WPF <see cref="ImageSource"/> icons for apps shown in the per-app volume mixer.
/// Supports executable paths and Windows <c>file,index</c> icon resource strings; always destroys native HICON handles.
/// </summary>
public static class AppIconLoader
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_SMALLICON = 0x000000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, out SHFILEINFOW psfi, uint cbFileInfo, uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns a cached frozen icon for <paramref name="appKey"/> from <paramref name="iconPath"/>, or null if unavailable.</summary>
    public static ImageSource? GetIcon(string appKey, string? iconPath)
    {
        if (string.IsNullOrWhiteSpace(appKey) || string.IsNullOrWhiteSpace(iconPath))
            return null;

        if (Cache.TryGetValue(appKey, out var cached))
            return cached;

        ImageSource? loaded = LoadFromPath(iconPath);
        if (Cache.Count > 128) Cache.Clear();
        Cache[appKey] = loaded;
        return loaded;
    }

    private static ImageSource? LoadFromPath(string rawPath)
    {
        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
            if (expanded.StartsWith('@')) expanded = expanded[1..];
            if (expanded.Length == 0) return null;

            // Support "C:\path\file.dll,-101" icon resource syntax used by WASAPI GetIconPath.
            int comma = expanded.LastIndexOf(',');
            if (comma > 2 && int.TryParse(expanded[(comma + 1)..].Trim(), out int iconIndex))
            {
                string resFile = expanded[..comma].Trim().Trim('"');
                if (File.Exists(resFile))
                {
                    var small = new IntPtr[1];
                    if (ExtractIconExW(resFile, iconIndex, null, small, 1) > 0 && small[0] != IntPtr.Zero)
                    {
                        try { return FromHIcon(small[0]); }
                        finally { DestroyIcon(small[0]); }
                    }
                }
            }

            string cleanPath = expanded.Trim('"');
            if (!File.Exists(cleanPath)) return null;

            // Direct PNG/ICO asset (some Store/MSIX sessions expose a PNG logo path)
            string ext = Path.GetExtension(cleanPath);
            if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 24;
                bmp.UriSource = new Uri(cleanPath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }

            if (SHGetFileInfoW(cleanPath, FILE_ATTRIBUTE_NORMAL, out var info, (uint)Marshal.SizeOf<SHFILEINFOW>(), SHGFI_ICON | SHGFI_SMALLICON) != IntPtr.Zero
                && info.hIcon != IntPtr.Zero)
            {
                try { return FromHIcon(info.hIcon); }
                finally { DestroyIcon(info.hIcon); }
            }
        }
        catch { }
        return null;
    }

    private static ImageSource? FromHIcon(IntPtr hIcon)
    {
        var source = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(20, 20));
        source.Freeze();
        return source;
    }
}
