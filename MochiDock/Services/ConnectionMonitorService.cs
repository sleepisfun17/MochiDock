using System.Net.Http;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Watches whether the internet works: every few seconds it pings the ping hosts (the chosen one, then its backups). When none
/// answers it makes one real request to Windows' own connectivity test page, because some networks block pings and a lost ping is
/// not a lost connection. <see cref="ConnectionHealthTracker"/> decides what is worth announcing; <see cref="Changed"/> is raised on a
/// pool thread. Owned by the view model: started and stopped with the "Network status alerts" setting, stopped on exit.
/// </summary>
public sealed class ConnectionMonitorService : IDisposable
{
    public const string ConnectTestUrl = "http://www.msftconnecttest.com/connecttest.txt";
    private const string ConnectTestBody = "Microsoft Connect Test";
    private static readonly TimeSpan RoundEvery = TimeSpan.FromSeconds(3), ConfirmEvery = TimeSpan.FromSeconds(10);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    private readonly Func<IReadOnlyList<string>> _hosts;
    private readonly Func<IReadOnlyList<string>, Task<PingAnswer?>> _ping;
    private readonly Func<Task<bool>> _confirm;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _gate = new();
    private readonly ConnectionHealthTracker _tracker = new();
    private CancellationTokenSource? _loop;
    private DateTimeOffset _confirmedAt = DateTimeOffset.MinValue;
    private bool _confirmedResult;
    private int _generation;
    private volatile ConnectionState _state = ConnectionState.Unknown;

    public ConnectionMonitorService(Func<IReadOnlyList<string>> hosts, NetworkService? network = null,
        Func<IReadOnlyList<string>, Task<PingAnswer?>>? ping = null, Func<Task<bool>>? confirm = null, Func<DateTimeOffset>? clock = null)
    {
        _hosts = hosts;
        var service = network ?? new NetworkService();
        _ping = ping ?? service.CheckPingAsync;
        _confirm = confirm ?? ConfirmWithWindowsTestAsync;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public ConnectionState State => _state;
    public event Action<ConnectionChange>? Changed;

    public bool IsRunning { get { lock (_gate) return _loop != null; } }

    public void Start()
    {
        lock (_gate)
        {
            if (_loop != null) return;
            _loop = new CancellationTokenSource();
            _ = RunAsync(_loop.Token, ++_generation);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? loop;
        lock (_gate)
        {
            loop = _loop;
            _loop = null;
            _generation++;   // a round still in flight ends without being counted
            _tracker.Reset();
            _state = ConnectionState.Unknown;
        }
        loop?.Cancel();
        loop?.Dispose();
    }

    /// <summary>Forgets the past (after sleep, a lock or a network change) so the first rounds afterwards are never an alarm.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _generation++;
            _tracker.Reset();
            _state = ConnectionState.Unknown;
        }
    }

    private async Task RunAsync(CancellationToken token, int generation)
    {
        using var timer = new PeriodicTimer(RoundEvery);
        try
        {
            do { await RoundAsync(generation).ConfigureAwait(false); }
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("Connection", ex); }
    }

    /// <summary>One probe round and its bookkeeping. Internal so the tests can step through rounds without timers.</summary>
    internal async Task RoundAsync(int? generation = null)
    {
        int started;
        lock (_gate) started = generation ?? _generation;
        bool reached;
        try
        {
            reached = await _ping(_hosts()).ConfigureAwait(false) != null || await ConfirmedAsync().ConfigureAwait(false);
        }
        catch (Exception ex) { AppLog.Warn("Connection", ex); return; }

        ConnectionChange change;
        lock (_gate)
        {
            if (started != _generation) return;   // stopped or reset while the probe was out: the result is stale
            change = _tracker.Observe(_clock(), reached);
            _state = _tracker.State;
        }
        if (change.Kind != ConnectionChangeKind.None) Changed?.Invoke(change);
    }

    // The tie-breaker is asked at most every few seconds however many rounds fail, so a network that blocks pings costs one tiny request
    // per ConfirmEvery, never one per round.
    private async Task<bool> ConfirmedAsync()
    {
        var now = _clock();
        if (now - _confirmedAt < ConfirmEvery) return _confirmedResult;
        bool result = await _confirm().ConfigureAwait(false);
        _confirmedAt = now;
        _confirmedResult = result;
        return result;
    }

    private static async Task<bool> ConfirmWithWindowsTestAsync()
    {
        try
        {
            // The page answers with a fixed text; a captive portal answers with something else, which is not internet either.
            string body = await Http.GetStringAsync(ConnectTestUrl).ConfigureAwait(false);
            return body.Trim() == ConnectTestBody;
        }
        catch { return false; }
    }

    public void Dispose() => Stop();
}
