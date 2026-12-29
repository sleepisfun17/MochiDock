using System.IO;
using System.Runtime.InteropServices;

namespace MochiDock.Services;

/// <summary>
/// Where Windows may look for native DLLs. By default a DLL that is named without a folder is also searched for in the current
/// folder and every folder on PATH, many of which any program of the user can write to. MochiDock runs as Administrator, so a DLL
/// planted there (an "nvml.dll" on a PC without an NVIDIA card) would run with those rights.
/// </summary>
public static class NativeLibrarySearch
{
    private const uint LOAD_LIBRARY_SEARCH_DEFAULT_DIRS = 0x00001000;

    /// <summary>
    /// Limits the search to the app's own folder and System32, for the whole process and so for the libraries it uses too. Call it
    /// before anything else at startup. DLLs loaded by their full path are not affected.
    /// </summary>
    public static bool Restrict()
    {
        if (SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_DEFAULT_DIRS)) return true;
        AppLog.Warn("App", $"The DLL search could not be limited (Win32 {Marshal.GetLastWin32Error()}).");
        return false;
    }

    /// <summary>
    /// Loads the first of these full paths that exists, so later imports by its name use that copy. False when none is there: the
    /// caller must then not call into the DLL, because that would start a search for it.
    /// </summary>
    public static bool LoadFirst(IEnumerable<string> fullPaths)
    {
        foreach (string path in fullPaths)
            if (Path.IsPathFullyQualified(path) && File.Exists(path) && LoadLibraryW(path) != IntPtr.Zero) return true;
        return false;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDefaultDllDirectories(uint directoryFlags);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryW(string path);
}
