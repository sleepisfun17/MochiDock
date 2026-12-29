using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Brings the window an AI agent runs in to the front, when <see cref="AgentWindowMatch"/> finds it.</summary>
public static class AgentWindowFocus
{
    private const uint GW_OWNER = 4, TH32CS_SNAPPROCESS = 2;
    private const int SW_RESTORE = 9, MaxAncestors = 12;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint Size, Usage, ProcessId;
        public UIntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    /// <summary>False when no window fits, or Windows does not let it come forward. Call it from a click: Windows then allows the change.</summary>
    /// <param name="fromOutside">The click was on another device (a dashboard), which Windows does not know about.</param>
    public static async Task<bool> ShowAsync(AiAgentSession session, bool fromOutside = false)
    {
        var found = await Task.Run(() => AgentWindowMatch.Pick(session, Windows(), session.ProcessId is { } id ? Ancestors(id) : []));
        if (found is not { } window) return false;
        if (IsIconic(window)) ShowWindowAsync(window, SW_RESTORE);
        if (fromOutside) ActLikeLastInput();
        return SetForegroundWindow(window);
    }

    // Only the program that got the last input may bring a window forward. An empty mouse event (no movement, no button) counts as input
    // and changes nothing else.
    private static void ActLikeLastInput()
    {
        var nothing = new INPUT[1];
        SendInput(1, nothing, Marshal.SizeOf<INPUT>());
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    /// <summary>All zero is a mouse event that does nothing.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint Type;
        public MOUSEINPUT Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr ExtraInfo;
    }

    private static List<DesktopWindow> Windows()
    {
        var list = new List<DesktopWindow>();
        var names = new Dictionary<int, string>();
        var text = new StringBuilder(512);
        // From front to back.
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return true;
            text.Clear();
            if (GetWindowTextW(hwnd, text, text.Capacity) == 0) return true;
            GetWindowThreadProcessId(hwnd, out uint process);
            int id = (int)process;
            if (id == Environment.ProcessId) return true;
            if (!names.TryGetValue(id, out string? name)) names[id] = name = NameOf(id);
            list.Add(new DesktopWindow(hwnd, id, name, text.ToString()));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static string NameOf(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; }
    }

    private static List<int> Ancestors(int processId)
    {
        var parents = Parents();
        var chain = new List<int>();
        var started = StartOf(processId);
        for (int id = processId; chain.Count < MaxAncestors && !chain.Contains(id);)
        {
            chain.Add(id);
            if (!parents.TryGetValue(id, out int parent) || parent == 0) break;
            // A process id is used again after its process ends: a "parent" that is younger than its child is another program.
            var parentStarted = StartOf(parent);
            if (started is null || parentStarted is null || parentStarted > started) break;
            (id, started) = (parent, parentStarted);
        }
        return chain;
    }

    private static DateTime? StartOf(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    private static Dictionary<int, int> Parents()
    {
        var parents = new Dictionary<int, int>();
        IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == new IntPtr(-1)) return parents;
        try
        {
            var entry = new PROCESSENTRY32W { Size = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
                parents[(int)entry.ProcessId] = (int)entry.ParentProcessId;
        }
        finally { CloseHandle(snapshot); }
        return parents;
    }
}
