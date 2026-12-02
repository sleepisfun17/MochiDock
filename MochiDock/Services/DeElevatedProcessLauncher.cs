using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MochiDock.Services;

/// <summary>Handle-backed handle to a non-elevated child process started via <see cref="DeElevatedProcessLauncher"/>.</summary>
public sealed class DeElevatedProcess : IDisposable
{
    private readonly SafeWaitHandle _processHandle;

    internal DeElevatedProcess(int processId, IntPtr processHandle)
    {
        ProcessId = processId;
        _processHandle = new SafeWaitHandle(processHandle, ownsHandle: true);
    }

    public int ProcessId { get; }

    public bool TryGetExitCode(out int exitCode)
    {
        if (_processHandle.IsInvalid || _processHandle.IsClosed)
        {
            exitCode = -1;
            return false;
        }
        if (GetExitCodeProcess(_processHandle.DangerousGetHandle(), out uint code) && code != 259 /* STILL_ACTIVE */)
        {
            exitCode = unchecked((int)code);
            return true;
        }
        exitCode = 0;
        return false;
    }

    public async Task<int> WaitForExitAsync(CancellationToken ct = default)
    {
        if (TryGetExitCode(out int done)) return done;
        using var waitEvent = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(_processHandle.DangerousGetHandle(), ownsHandle: false) };
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reg = ThreadPool.RegisterWaitForSingleObject(waitEvent, (state, _) => ((TaskCompletionSource)state!).TrySetResult(), tcs, -1, executeOnlyOnce: true);
        using var ctr = ct.Register(() => tcs.TrySetCanceled(ct));
        try
        {
            await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            reg.Unregister(null);
        }
        return TryGetExitCode(out int code) ? code : -1;
    }

    public void Kill()
    {
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch { }
    }

    public void Dispose() => _processHandle.Dispose();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);
}

/// <summary>
/// Launches child processes with the desktop shell's normal (medium-integrity) user token from an elevated MochiDock process,
/// preventing user-writable binaries (Outlook helper, GOWA, yt-dlp) from running at Administrator privilege.
/// Uses pure Win32 P/Invoke so it compiles on both net8.0-windows and net8.0 tests.
/// </summary>
public static class DeElevatedProcessLauncher
{
    public static bool IsElevated()
    {
        if (!OperatingSystem.IsWindows()) return false;
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, out token))
                return false;
            int size = sizeof(int);
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!GetTokenInformation(token, TokenElevation, buffer, size, out _))
                    return false;
                return Marshal.ReadInt32(buffer) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }

    /// <summary>Formats an executable path and argument list into a Windows command line with standard quoting.</summary>
    public static string FormatCommandLine(string exePath, IEnumerable<string> arguments)
    {
        var sb = new StringBuilder();
        AppendQuoted(sb, exePath);
        foreach (string arg in arguments)
        {
            sb.Append(' ');
            AppendQuoted(sb, arg);
        }
        return sb.ToString();
    }

    private static void AppendQuoted(StringBuilder sb, string arg)
    {
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            sb.Append(arg);
            return;
        }
        sb.Append('"');
        int backslashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0) { sb.Append('\\', backslashes); backslashes = 0; }
                sb.Append(c);
            }
        }
        if (backslashes > 0) sb.Append('\\', backslashes * 2);
        sb.Append('"');
    }

    public static DeElevatedProcess LaunchDeElevated(string exePath, string arguments, string? workingDirectory = null)
    {
        if (!File.Exists(exePath)) throw new FileNotFoundException("Executable not found.", exePath);

        IntPtr shell = GetShellWindow();
        if (shell == IntPtr.Zero) throw new InvalidOperationException("No desktop shell is running to take a normal-privilege token from.");
        GetWindowThreadProcessId(shell, out uint shellPid);

        IntPtr process = IntPtr.Zero, shellToken = IntPtr.Zero, token = IntPtr.Zero;
        try
        {
            process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, shellPid);
            if (process == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcess failed.");
            if (!OpenProcessToken(process, TOKEN_DUPLICATE, out shellToken)) throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken failed.");
            if (!DuplicateTokenEx(shellToken, MAXIMUM_ALLOWED, IntPtr.Zero, 2 /* SecurityImpersonation */, 1 /* TokenPrimary */, out token))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateTokenEx failed.");

            var startup = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>() };
            string commandLine = string.IsNullOrEmpty(arguments) ? $"\"{exePath}\"" : $"\"{exePath}\" {arguments}";
            string? cwd = workingDirectory ?? Path.GetDirectoryName(exePath);
            if (!CreateProcessWithTokenW(token, 0, null, commandLine, CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref startup, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessWithTokenW failed.");

            CloseHandle(info.hThread);
            return new DeElevatedProcess(info.dwProcessId, info.hProcess);
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
            if (shellToken != IntPtr.Zero) CloseHandle(shellToken);
            if (process != IntPtr.Zero) CloseHandle(process);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb; public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int tokenInfoClass, IntPtr tokenInfo, int length, out int returnLength);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int impersonationLevel, int tokenType, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string? application, string commandLine, uint creationFlags,
        IntPtr environment, string? currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, TOKEN_DUPLICATE = 0x2, TOKEN_QUERY = 0x0008, MAXIMUM_ALLOWED = 0x02000000;
    private const uint CREATE_NO_WINDOW = 0x08000000;
    private const int TokenElevation = 20;
}
