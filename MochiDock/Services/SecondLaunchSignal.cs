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
    private RegisteredWaitHandle? _wait;

    /// <summary>Created early in startup: a signal that arrives before <see cref="Listen"/> is kept until then.</summary>
    public SecondLaunchSignal(string name = DefaultName) => _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);

    /// <summary>Calls <paramref name="opened"/> on a pool thread for every second start.</summary>
    public void Listen(Action opened) => _wait ??= ThreadPool.RegisterWaitForSingleObject(_signal, (_, timedOut) =>
    {
        if (!timedOut) opened();
    }, null, Timeout.Infinite, executeOnlyOnce: false);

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

    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
    }
}
