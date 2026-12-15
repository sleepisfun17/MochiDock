using System.IO;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// MochiDock runs elevated, but classic Outlook does not, and Windows blocks COM between the two.
/// This host starts MochiDock.OutlookHelper.exe with the user's normal (non-elevated) token, accepts its private pipe
/// connection, and relays new mail and open/mark-read commands.
/// </summary>
public sealed class OutlookHelperHost : IDisposable
{
    static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(20);

    CancellationTokenSource? _cts;
    StreamWriter? _writer;
    int _activeHelperPid;
    readonly object _writeGate = new();

    public event Action<OutlookMailDto>? MailArrived;

    /// <summary>Folder names to watch besides every Inbox (and their subfolders); sent to the helper on connect.</summary>
    public IReadOnlyList<string> TrackedFolders { get; set; } = OutlookFolderPolicy.DefaultTrackedFolders;
    public bool OnlyListedFolders { get; set; }

    /// <summary>The complete helper beside this app, or null. Looked up on every use and never stored.</summary>
    public static string? HelperPath => OutlookHelperLocator.Find(AppContext.BaseDirectory, File.Exists);
    public static bool IsHelperAvailable => HelperPath is not null;

    public const string MissingProblem = "The Outlook helper is missing or incomplete. Reinstall or republish MochiDock.";
    public const string GaveUpProblem = "The Outlook helper kept failing, so it was stopped. Press Check again, or restart MochiDock.";

    volatile string? _problem;

    /// <summary>Why Outlook mail has stopped, or null while the helper is working or being retried.</summary>
    public string? Problem => _problem;

    /// <summary>True when this process runs with an elevated (administrator) token.</summary>
    public static bool IsElevated() => DeElevatedProcessLauncher.IsElevated();

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        _problem = null;
        var token = _cts.Token;
        Task.Run(() => RunAsync(token));
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        if (cts is null) return;
        int pid = Volatile.Read(ref _activeHelperPid);
        Send(OutlookPipeMessage.Stop());
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
        cts.Dispose();
        WaitOrKillHelper(pid, 2000);
    }

    /// <summary>Sends a new folder list to a running helper (it rebuilds its watched folders).</summary>
    public void SendTrackedFolders(IReadOnlyList<string> names, bool onlyListed)
    {
        TrackedFolders = names;
        OnlyListedFolders = onlyListed;
        Send(OutlookPipeMessage.Config(OutlookFolderPolicy.Join(names), onlyListed));
    }

    public void Open(string? entryId) => Send(OutlookPipeMessage.Open(entryId ?? ""));
    public void MarkRead(string? entryId) { if (!string.IsNullOrEmpty(entryId)) Send(OutlookPipeMessage.MarkRead(entryId)); }

    void Send(OutlookPipeMessage message)
    {
        lock (_writeGate)
        {
            try { _writer?.WriteLine(message.Encode()); }
            catch (Exception ex) { AppLog.Warn("Outlook", "Helper write failed: " + ex.Message); }
        }
    }

    // Without classic Outlook the helper can never connect, so it is not started; installing Outlook later is noticed on the next look.
    static readonly TimeSpan OutlookMissingRecheck = TimeSpan.FromMinutes(10);

    async Task RunAsync(CancellationToken token)
    {
        var restarts = new HelperRestartPolicy();
        bool outlookMissingLogged = false;
        while (!token.IsCancellationRequested)
        {
            // Same test as the helper (the Outlook.Application ProgID, which only classic desktop Outlook registers). Without it the
            // helper never completed its handshake and was started and stopped every minute.
            if (!OutlookComReader.IsInstalled)
            {
                if (!outlookMissingLogged)
                {
                    AppLog.Warn("Outlook", "Classic Outlook is not installed, so the Outlook helper is not started (checked again every 10 minutes).");
                    outlookMissingLogged = true;
                }
                try { await Task.Delay(OutlookMissingRecheck, token); }
                catch (OperationCanceledException) { break; }
                continue;
            }
            if (outlookMissingLogged)
            {
                AppLog.Warn("Outlook", "Classic Outlook found; starting the Outlook helper.");
                outlookMissingLogged = false;
                restarts.Reset();
            }

            int helperPid = 0;
            long? connectedAt = null;
            try
            {
                string pipeName = "MochiDock.Outlook." + Guid.NewGuid().ToString("N");
                string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                using var server = CreateServer(pipeName);

                // Checked before every start: files can disappear while the app runs (a republish over the same folder).
                string helperPath = HelperPath ?? throw new FileNotFoundException(MissingProblem);
                using var helperProcess = DeElevatedProcessLauncher.LaunchDeElevated(helperPath, $"{pipeName} {secret}");
                helperPid = helperProcess.ProcessId;
                Volatile.Write(ref _activeHelperPid, helperPid);
                AppLog.Warn("Outlook", "Started the non-elevated Outlook helper.");

                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    connectCts.CancelAfter(ConnectTimeout);
                    await server.WaitForConnectionAsync(connectCts.Token);
                }

                if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out uint clientPid) || clientPid != (uint)helperPid)
                    throw new InvalidOperationException("Unexpected process connected to the Outlook helper pipe.");

                var utf8 = new UTF8Encoding(false);
                using var reader = new StreamReader(server, utf8);
                using var writer = new StreamWriter(server, utf8) { AutoFlush = true };

                using var helloCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                helloCts.CancelAfter(TimeSpan.FromSeconds(10));
                var hello = OutlookPipeMessage.TryDecode(await ReadLineBoundedAsync(reader, 262_144, helloCts.Token));
                if (hello?.T != "hello" || hello.Secret is null
                    || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(hello.Secret), Encoding.UTF8.GetBytes(secret)))
                {
                    throw new InvalidOperationException("The helper did not present the expected secret.");
                }

                lock (_writeGate) _writer = writer;
                Send(OutlookPipeMessage.Config(OutlookFolderPolicy.Join(TrackedFolders), OnlyListedFolders));
                connectedAt = Stopwatch.GetTimestamp();

                string? line;
                while ((line = await ReadLineBoundedAsync(reader, 262_144, token)) != null)
                {
                    var message = OutlookPipeMessage.TryDecode(line);
                    if (message is null) continue;
                    if (message.T == "mail" && message.Mail is { } mail) MailArrived?.Invoke(mail);
                    else if (message.T == "log" && !string.IsNullOrEmpty(message.Msg)) AppLog.Warn("Outlook", message.Msg);
                }
                AppLog.Warn("Outlook", "The Outlook helper disconnected.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex) { AppLog.Warn("Outlook", "Outlook helper: " + ex.Message); }
            finally
            {
                Volatile.Write(ref _activeHelperPid, 0);
                lock (_writeGate) _writer = null;
                KillHelper(helperPid);
            }

            if (token.IsCancellationRequested) break;
            TimeSpan? delay = restarts.RecordExit(connectedAt is { } since ? Stopwatch.GetElapsedTime(since) : null);
            if (delay is null)
            {
                _problem = IsHelperAvailable ? GaveUpProblem : MissingProblem;
                AppLog.Warn("Outlook", $"The Outlook helper failed {restarts.Failures} times in a row and will not be started again. {_problem}");
                return;
            }

            try { await Task.Delay(delay.Value, token); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>A pipe only this user can open, so another account on the PC cannot connect to it.</summary>
    static NamedPipeServerStream CreateServer(string name)
    {
        var security = new PipeSecurity();
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("No current user SID.");
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    static async Task<string?> ReadLineBoundedAsync(StreamReader reader, int maxChars, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var buf = new char[1];
        while (true)
        {
            int read = await reader.ReadAsync(buf.AsMemory(), ct);
            if (read == 0) return sb.Length > 0 ? sb.ToString() : null;
            char ch = buf[0];
            if (ch == '\n')
            {
                if (sb.Length > 0 && sb[^1] == '\r') sb.Length--;
                return sb.ToString();
            }
            if (sb.Length >= maxChars) throw new InvalidDataException("Outlook helper pipe message exceeded maximum length.");
            sb.Append(ch);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle Pipe, out uint ClientProcessId);

    static void KillHelper(int pid)
    {
        if (pid <= 0) return;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit(2000);
            }
        }
        catch { /* already gone */ }
    }

    static void WaitOrKillHelper(int pid, int timeoutMs)
    {
        if (pid <= 0) return;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.HasExited && !process.WaitForExit(timeoutMs))
            {
                process.Kill();
                process.WaitForExit(timeoutMs);
            }
        }
        catch { /* already gone */ }
    }

    public void Dispose() => Stop();
}
