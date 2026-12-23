using System.IO;
using System.Text.Json;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Runs <see cref="OtherDisplays"/> for the privacy screen: one job at a time on a worker thread, because every monitor command
/// blocks. What has to be put back is kept in a small file, so the next start can finish what a crash left behind.
/// </summary>
public sealed class OtherDisplaysService : IDisposable
{
    private static readonly TimeSpan TestTime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(4);
    private const int Tries = 16;

    private readonly string _path;
    private readonly IDisplayCommands _commands;
    private readonly OtherDisplays _displays;
    private readonly Func<int> _displayCount;
    private readonly TimeSpan _testTime;
    private readonly object _gate = new();
    private Task _work = Task.CompletedTask;
    private CancellationTokenSource _current = new();

    public OtherDisplaysService() : this(new DdcDisplayCommands(), Path.Combine(AppDataPaths.Local, "privacy-displays.json"),
        () => MultiMonitorHelper.GetAllMonitors().Count, TestTime) { }

    internal OtherDisplaysService(IDisplayCommands commands, string path, Func<int> displayCount, TimeSpan testTime)
    {
        _commands = commands;
        _path = path;
        _displayCount = displayCount;
        _testTime = testTime;
        _displays = new OtherDisplays(commands, Load, Save);
    }

    public void Lock(OtherDisplaysMode mode)
    {
        if (mode != OtherDisplaysMode.Black)
            Next(token => { if (!token.IsCancellationRequested) _displays.Apply(mode); });
    }

    public void Unlock() => RestoreLeftOver(afterRestart: false);

    public void RestoreLeftOver() => RestoreLeftOver(afterRestart: true);

    private void RestoreLeftOver(bool afterRestart)
    {
        Task before;
        lock (_gate) before = _work;
        if (before.IsCompleted && !File.Exists(_path)) return;
        Next(token => Restore(token, afterRestart));
    }

    /// <summary>Applies <paramref name="mode"/> for a few seconds and returns what to tell the user. Locking the screen ends it early.</summary>
    public async Task<string> TestAsync(OtherDisplaysMode mode)
    {
        string text = "";
        await Next(token =>
        {
            int count = _displayCount();
            var results = _displays.Apply(mode);
            if (results.Count > 0) token.WaitHandle.WaitOne(_testTime);
            bool disconnected = _displayCount() < count;
            text = OtherDisplays.TestText(results, disconnected, Restore(token, false) || token.IsCancellationRequested);
        });
        return text;
    }

    private bool Restore(CancellationToken token, bool afterRestart)
    {
        // A monitor that was off needs a few seconds before it answers again.
        for (int i = 0; i < Tries; i++)
        {
            if (_displays.Restore(afterRestart)) return true;
            if (token.WaitHandle.WaitOne(BetweenTries)) return false;
        }
        AppLog.Warn("PrivacyScreen", "A display did not confirm that it is back; the next start tries again.");
        return false;
    }

    /// <summary>Queues a job and tells the running one to finish early.</summary>
    private Task Next(Action<CancellationToken> job)
    {
        lock (_gate)
        {
            _current.Cancel();
            _current = new CancellationTokenSource();
            var token = _current.Token;
            return _work = _work.ContinueWith(_ =>
            {
                try { job(token); }
                catch (Exception ex) { AppLog.Warn("PrivacyScreen", ex); }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    private IReadOnlyList<DisplayChange> Load()
    {
        try
        {
            if (File.Exists(_path)) return JsonSerializer.Deserialize<List<DisplayChange>>(File.ReadAllBytes(_path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { AppLog.Warn("PrivacyScreen", ex); }
        return [];
    }

    private bool Save(IReadOnlyList<DisplayChange> changes)
    {
        try
        {
            if (changes.Count == 0) File.Delete(_path);
            else DpapiProtector.WriteAtomicBytes(_path, JsonSerializer.SerializeToUtf8Bytes(changes));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("PrivacyScreen", ex);
            return false;
        }
    }

    /// <summary>On exit: gives the displays a moment to come back. What is left is done at the next start.</summary>
    public void Dispose()
    {
        Unlock();
        Task work;
        lock (_gate) work = _work;
        if (work.Wait(ExitWait)) (_commands as IDisposable)?.Dispose();
    }
}
