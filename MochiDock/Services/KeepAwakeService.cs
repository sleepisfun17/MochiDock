using System.Runtime.InteropServices;

namespace MochiDock.Services;

/// <summary>
/// Asks Windows not to turn off the display or sleep when the PC is idle. The request belongs to the thread that made it, so always call this
/// on the UI thread; Windows drops it when the process ends.
/// </summary>
public static class KeepAwakeService
{
    private const uint ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2, ES_CONTINUOUS = 0x80000000;

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    public static bool Set(bool awake)
    {
        if (SetThreadExecutionState(awake ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED : ES_CONTINUOUS) != 0) return true;
        AppLog.Warn("KeepAwake", "Windows did not accept the request.");
        return false;
    }
}
