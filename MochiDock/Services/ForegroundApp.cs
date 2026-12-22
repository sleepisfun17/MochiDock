using System.Runtime.InteropServices;

namespace MochiDock.Services;

/// <summary>The window the user is working in: remembering it, giving the keyboard back to it, and pressing Ctrl+V in it.</summary>
public static class ForegroundApp
{
    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x0002;
    private const ushort VK_CONTROL = 0x11, VK_V = 0x56;
    private static readonly int[] Modifiers = [0x10, VK_CONTROL, 0x12, 0x5B, 0x5C];   // Shift, Ctrl, Alt and both Windows keys

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    // The size and offsets of the native INPUT in a 64-bit process (its union starts at 8 and is as large as MOUSEINPUT).
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }

    public static IntPtr Current => GetForegroundWindow();

    public static void Return(IntPtr window) { if (window != IntPtr.Zero) SetForegroundWindow(window); }

    /// <summary>
    /// Presses Ctrl+V in <paramref name="window"/>. It first waits until that window has the keyboard and no modifier key is held any more;
    /// false when that does not happen within a second, and then nothing is pressed, so it can never end up in another window.
    /// </summary>
    public static async Task<bool> PasteAsync(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        for (int waited = 0; GetForegroundWindow() != window || Array.Exists(Modifiers, k => GetAsyncKeyState(k) < 0); waited += 25)
        {
            if (waited >= 1000) return false;
            await Task.Delay(25);
        }
        INPUT[] keys = [Press(VK_CONTROL, 0), Press(VK_V, 0), Press(VK_V, KEYEVENTF_KEYUP), Press(VK_CONTROL, KEYEVENTF_KEYUP)];
        return SendInput((uint)keys.Length, keys, Marshal.SizeOf<INPUT>()) == keys.Length;
    }

    private static INPUT Press(ushort key, uint flags) => new() { Type = INPUT_KEYBOARD, Key = key, Flags = flags };
}
