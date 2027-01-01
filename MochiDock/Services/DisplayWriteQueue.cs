namespace MochiDock.Services;

/// <summary>
/// Runs monitor brightness and contrast writes one batch after another on a worker thread. The view that closes queues its last
/// levels and the closing of its monitor handles here too, so a change made just before closing still reaches the monitor and an
/// older batch can never overwrite a newer one. Called from the UI thread only.
/// </summary>
internal sealed class DisplayWriteQueue(string area)
{
    private Task _last = Task.CompletedTask;

    /// <summary>Completes when everything queued so far has run; never faults.</summary>
    public Task Idle => _last;

    /// <summary>Queues <paramref name="work"/> after everything already queued. A failure is logged and does not stop the next one.</summary>
    public Task Enqueue(Action work) => _last = _last.ContinueWith(_ =>
    {
        try { work(); }
        catch (Exception ex) { AppLog.Warn(area, ex); }
    }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
}
