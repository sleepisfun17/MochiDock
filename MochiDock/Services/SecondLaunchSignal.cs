using System.Runtime.InteropServices;

namespace MochiDock.Services;

/// <summary>
/// Lets a second start of MochiDock ask the running copy to open its dock. The signal belongs to the Windows session, so a copy
/// running for another signed-in user is not reached; the second start then shows its "already running" message.
/// </summary>
public sealed class SecondLaunchSignal : IDisposable
{
    public const string DefaultName = "Local\\MochiDockOpenDockSignal";

    private readonly EventWaitHandle _signal;
    private readonly ManualResetEvent _stop = new(false);
    private Thread? _listener;

    /// <summary>Created early in startup: a signal that arrives before <see cref="Listen"/> is kept until then.</summary>
    public SecondLaunchSignal(string name = DefaultName) => _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);

    /// <summary>Calls <paramref name="opened"/> on a background thread for every second start. It must return quickly.</summary>
    public void Listen(Action opened)
    {
        if (_listener != null) return;
        // An own thread, not the thread pool: the pool keeps the event open for a moment after it was told to let go.
        _listener = new Thread(() =>
        {
            var handles = new WaitHandle[] { _stop, _signal };
            while (WaitHandle.WaitAny(handles) == 1) opened();
        }, 128 * 1024) { IsBackground = true, Name = "Second launch signal" };
        _listener.Start();
    }

    /// <summary>In the second copy: signals the running one. False when there is none in this session.</summary>
    public static bool TrySend(string name = DefaultName)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(name, out var signal)) return false;
            using (signal)
            {
                AllowSetForegroundWindow(-1);   // Windows lets only the program the user just started hand over the keyboard
                return signal.Set();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException) { return false; }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>Returns once the signal is gone, so a start during shutdown is not sent to a copy that can no longer answer.</summary>
    public void Dispose()
    {
        _stop.Set();
        _listener?.Join(TimeSpan.FromSeconds(2));
        _signal.Dispose();
        _stop.Dispose();
    }
}
