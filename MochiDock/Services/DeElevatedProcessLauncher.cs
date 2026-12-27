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

    internal DeElevatedProcess(int processId, IntPtr processHandle, StreamReader? standardOutput = null, StreamReader? standardError = null)
    {
        ProcessId = processId;
        _processHandle = new SafeWaitHandle(processHandle, ownsHandle: true);
        StandardOutput = standardOutput;
        StandardError = standardError;
    }

    public int ProcessId { get; }
    public StreamReader? StandardOutput { get; }
    public StreamReader? StandardError { get; }

    public bool TryGetExitCode(out int exitCode)
    {
        if (_processHandle.IsInvalid || _processHandle.IsClosed)
        {
            exitCode = -1;
            return false;
        }
        if (GetExitCodeProcess(_processHandle, out uint code) && code != 259 /* STILL_ACTIVE */)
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
        bool addedRef = false;
        _processHandle.DangerousAddRef(ref addedRef);
        try
        {
            using var waitHandle = new BorrowedWaitHandle(_processHandle);
            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reg = ThreadPool.RegisterWaitForSingleObject(waitHandle, (state, _) => ((TaskCompletionSource)state!).TrySetResult(), tcs, -1, executeOnlyOnce: true);
            using var ctr = ct.Register(() => tcs.TrySetCanceled(ct));
            using var unregistered = new ManualResetEvent(false);
            try
            {
                await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                if (!reg.Unregister(unregistered))
                    unregistered.WaitOne(TimeSpan.FromSeconds(5));
            }
            return TryGetExitCode(out int code) ? code : -1;
        }
        finally
        {
            if (addedRef) _processHandle.DangerousRelease();
        }
    }

    public void Kill()
    {
        if (_processHandle.IsInvalid || _processHandle.IsClosed) return;
        try
        {
            if (!TryGetExitCode(out _))
                TerminateProcess(_processHandle, 1);
        }
        catch { }
    }

    public void Dispose()
    {
        StandardOutput?.Dispose();
        StandardError?.Dispose();
        _processHandle.Dispose();
    }

    private sealed class BorrowedWaitHandle : WaitHandle
    {
        public BorrowedWaitHandle(SafeWaitHandle handle)
        {
            SafeWaitHandle = new SafeWaitHandle(handle.DangerousGetHandle(), ownsHandle: false);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(SafeWaitHandle hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(SafeWaitHandle hProcess, uint uExitCode);
}

/// <summary>
/// Launches child processes with the desktop shell's normal (medium-integrity) user token from an elevated MochiDock process,
/// preventing user-writable binaries (Outlook helper, GOWA, yt-dlp) from running at Administrator privilege.
/// Uses pure Win32 P/Invoke so it compiles on both net10.0-windows and the net10.0 tests.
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
                return true;
            int size = sizeof(int);
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (!GetTokenInformation(token, TokenElevation, buffer, size, out _))
                    return true;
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

    /// <param name="showConsole">Gives a console program a window. Without it such a program runs unseen, which suits the helpers MochiDock starts.</param>
    public static DeElevatedProcess LaunchDeElevated(string exePath, string arguments, string? workingDirectory = null, bool showConsole = false)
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
            char[] cmdBuffer = (commandLine + '\0').ToCharArray();
            string? cwd = workingDirectory ?? Path.GetDirectoryName(exePath);
            if (!CreateProcessWithTokenW(token, 0, exePath, cmdBuffer, showConsole ? CREATE_NEW_CONSOLE : CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref startup, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessWithTokenW failed.");

            if (info.hThread != IntPtr.Zero) CloseHandle(info.hThread);
            return new DeElevatedProcess(info.dwProcessId, info.hProcess);
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
            if (shellToken != IntPtr.Zero) CloseHandle(shellToken);
            if (process != IntPtr.Zero) CloseHandle(process);
        }
    }

    /// <summary>
    /// Launches a de-elevated child process by parenting it to the desktop shell (<c>explorer.exe</c>) with redirected
    /// standard output and error pipes so live progress can be streamed back to MochiDock.
    /// </summary>
    public static DeElevatedProcess LaunchDeElevatedWithOutput(string exePath, string arguments, string? workingDirectory = null)
    {
        if (!File.Exists(exePath)) throw new FileNotFoundException("Executable not found.", exePath);

        IntPtr shell = GetShellWindow();
        if (shell == IntPtr.Zero) throw new InvalidOperationException("No desktop shell is running to take a normal-privilege token from.");
        GetWindowThreadProcessId(shell, out uint shellPid);

        IntPtr hExplorer = IntPtr.Zero;
        IntPtr outRead = IntPtr.Zero, outWrite = IntPtr.Zero;
        IntPtr errRead = IntPtr.Zero, errWrite = IntPtr.Zero;
        IntPtr dupOutWrite = IntPtr.Zero, dupErrWrite = IntPtr.Zero;
        IntPtr attrList = IntPtr.Zero, parentPtrBuf = IntPtr.Zero, handleListBuf = IntPtr.Zero;
        bool attrListInitialized = false;
        bool succeeded = false;

        try
        {
            var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), bInheritHandle = true };
            if (!CreatePipe(out outRead, out outWrite, ref sa, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe (stdout) failed.");
            if (!CreatePipe(out errRead, out errWrite, ref sa, 0))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe (stderr) failed.");

            SetHandleInformation(outRead, HANDLE_FLAG_INHERIT, 0);
            SetHandleInformation(errRead, HANDLE_FLAG_INHERIT, 0);

            hExplorer = OpenProcess(PROCESS_CREATE_PROCESS | PROCESS_DUP_HANDLE, false, shellPid);
            if (hExplorer == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcess (explorer) failed.");

            IntPtr self = GetCurrentProcess();
            if (!DuplicateHandle(self, outWrite, hExplorer, out dupOutWrite, 0, true, DUPLICATE_SAME_ACCESS))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateHandle (stdout) failed.");
            if (!DuplicateHandle(self, errWrite, hExplorer, out dupErrWrite, 0, true, DUPLICATE_SAME_ACCESS))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "DuplicateHandle (stderr) failed.");

            IntPtr listSize = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 2, 0, ref listSize);
            if (listSize == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList (size) failed.");
            attrList = Marshal.AllocHGlobal(listSize);
            if (!InitializeProcThreadAttributeList(attrList, 2, 0, ref listSize))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList failed.");
            attrListInitialized = true;

            parentPtrBuf = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(parentPtrBuf, hExplorer);
            if (!UpdateProcThreadAttribute(attrList, 0, (IntPtr)PROC_THREAD_ATTRIBUTE_PARENT_PROCESS, parentPtrBuf, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute (parent) failed.");

            handleListBuf = Marshal.AllocHGlobal(IntPtr.Size * 2);
            Marshal.WriteIntPtr(handleListBuf, 0, dupOutWrite);
            Marshal.WriteIntPtr(handleListBuf, IntPtr.Size, dupErrWrite);
            if (!UpdateProcThreadAttribute(attrList, 0, (IntPtr)PROC_THREAD_ATTRIBUTE_HANDLE_LIST, handleListBuf, (IntPtr)(IntPtr.Size * 2), IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute (handles) failed.");

            var startupEx = new STARTUPINFOEX
            {
                StartupInfo = new STARTUPINFO
                {
                    cb = Marshal.SizeOf<STARTUPINFOEX>(),
                    dwFlags = STARTF_USESTDHANDLES | STARTF_USESHOWWINDOW,
                    wShowWindow = SW_HIDE,
                    hStdOutput = dupOutWrite,
                    hStdError = dupErrWrite
                },
                lpAttributeList = attrList
            };

            string commandLine = string.IsNullOrEmpty(arguments) ? $"\"{exePath}\"" : $"\"{exePath}\" {arguments}";
            char[] cmdBuffer = (commandLine + '\0').ToCharArray();
            string? cwd = workingDirectory ?? Path.GetDirectoryName(exePath);
            if (!CreateProcessW(exePath, cmdBuffer, IntPtr.Zero, IntPtr.Zero, true, EXTENDED_STARTUPINFO_PRESENT | CREATE_NO_WINDOW, IntPtr.Zero, cwd, ref startupEx, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessW failed.");

            if (info.hThread != IntPtr.Zero) CloseHandle(info.hThread);

            FileStream? outStream = null, errStream = null;
            try
            {
                outStream = new FileStream(new SafeFileHandle(outRead, ownsHandle: true), FileAccess.Read);
                outRead = IntPtr.Zero;
                errStream = new FileStream(new SafeFileHandle(errRead, ownsHandle: true), FileAccess.Read);
                errRead = IntPtr.Zero;

                var stdoutReader = new StreamReader(outStream, Encoding.UTF8);
                var stderrReader = new StreamReader(errStream, Encoding.UTF8);
                succeeded = true;
                return new DeElevatedProcess(info.dwProcessId, info.hProcess, stdoutReader, stderrReader);
            }
            catch
            {
                outStream?.Dispose();
                errStream?.Dispose();
                if (info.hProcess != IntPtr.Zero) CloseHandle(info.hProcess);
                throw;
            }
        }
        finally
        {
            if (attrListInitialized) DeleteProcThreadAttributeList(attrList);
            if (attrList != IntPtr.Zero) Marshal.FreeHGlobal(attrList);
            if (parentPtrBuf != IntPtr.Zero) Marshal.FreeHGlobal(parentPtrBuf);
            if (handleListBuf != IntPtr.Zero) Marshal.FreeHGlobal(handleListBuf);

            if (outWrite != IntPtr.Zero) CloseHandle(outWrite);
            if (errWrite != IntPtr.Zero) CloseHandle(errWrite);
            if (hExplorer != IntPtr.Zero)
            {
                if (dupOutWrite != IntPtr.Zero) DuplicateHandle(hExplorer, dupOutWrite, IntPtr.Zero, out _, 0, false, DUPLICATE_CLOSE_SOURCE);
                if (dupErrWrite != IntPtr.Zero) DuplicateHandle(hExplorer, dupErrWrite, IntPtr.Zero, out _, 0, false, DUPLICATE_CLOSE_SOURCE);
                CloseHandle(hExplorer);
            }
            if (!succeeded)
            {
                if (outRead != IntPtr.Zero) CloseHandle(outRead);
                if (errRead != IntPtr.Zero) CloseHandle(errRead);
            }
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
    private struct STARTUPINFOEX
    {
        public STARTUPINFO StartupInfo;
        public IntPtr lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bInheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CreatePipe(out IntPtr hReadPipe, out IntPtr hWritePipe, ref SECURITY_ATTRIBUTES lpPipeAttributes, uint nSize);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetHandleInformation(IntPtr hObject, uint dwMask, uint dwFlags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DuplicateHandle(IntPtr hSourceProcessHandle, IntPtr hSourceHandle, IntPtr hTargetProcessHandle, out IntPtr lpTargetHandle, uint dwDesiredAccess, bool bInheritHandle, uint dwOptions);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr attribute, IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);
    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(string? lpApplicationName, [In, Out] char[] lpCommandLine, IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFOEX lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int tokenInfoClass, IntPtr tokenInfo, int length, out int returnLength);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int impersonationLevel, int tokenType, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags, string? application, [In, Out] char[] commandLine, uint creationFlags,
        IntPtr environment, string? currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, PROCESS_CREATE_PROCESS = 0x0080, PROCESS_DUP_HANDLE = 0x0040;
    private const uint TOKEN_DUPLICATE = 0x2, TOKEN_QUERY = 0x0008, MAXIMUM_ALLOWED = 0x02000000;
    private const uint CREATE_NO_WINDOW = 0x08000000, CREATE_NEW_CONSOLE = 0x00000010, EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    private const uint HANDLE_FLAG_INHERIT = 0x00000001, DUPLICATE_CLOSE_SOURCE = 0x00000001, DUPLICATE_SAME_ACCESS = 0x00000002;
    private const int STARTF_USESHOWWINDOW = 0x00000001, STARTF_USESTDHANDLES = 0x00000100;
    private const short SW_HIDE = 0;
    private const int PROC_THREAD_ATTRIBUTE_PARENT_PROCESS = 0x00020000, PROC_THREAD_ATTRIBUTE_HANDLE_LIST = 0x00020002;
    private const int TokenElevation = 20;
}
