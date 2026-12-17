namespace MochiDock.Core;

public enum ConnectionState { Unknown, Online, Unstable, Offline }

public enum ConnectionChangeKind
{
    None,
    /// <summary>The probes failed several times in a row: the connection is lost.</summary>
    Lost,
    /// <summary>The probes work again after a <see cref="Lost"/>; <see cref="ConnectionChange.Downtime"/> says for how long.</summary>
    Restored,
    /// <summary>Probes keep timing out here and there although the connection is not lost.</summary>
    Unstable,
}

public readonly record struct ConnectionChange(ConnectionChangeKind Kind, TimeSpan Downtime = default)
{
    public static readonly ConnectionChange None = new(ConnectionChangeKind.None);
}

/// <summary>
/// Turns the stream of probe results (one per round, reached or not) into the few moments worth telling a person about. Pure, so it is
/// unit-tested; the service that probes feeds it. A short blip never alerts: it takes <see cref="OfflineAfter"/> failed rounds in a row to
/// be lost and <see cref="RestoreAfter"/> good rounds in a row to be back, and an unstable warning has a cooldown.
/// </summary>
public sealed class ConnectionHealthTracker
{
    public const int OfflineAfter = 3;
    public const int RestoreAfter = 3;
    public const int Window = 12;
    public const int UnstableFailures = 4;
    private const int ClearWindow = 8, ClearFailures = 1;
    public static readonly TimeSpan UnstableCooldown = TimeSpan.FromMinutes(10);

    private readonly Queue<bool> _recent = new();   // true = a failed round
    private int _failedInARow, _reachedInARow;
    private DateTimeOffset _failingSince;
    private DateTimeOffset _lastUnstable = DateTimeOffset.MinValue;
    private bool _seenOnline, _lostAnnounced;

    public ConnectionState State { get; private set; } = ConnectionState.Unknown;

    /// <summary>Forgets what was seen (after sleep, a lock or a network change), so the first rounds afterwards never count as a lost connection.</summary>
    public void Reset()
    {
        _recent.Clear();
        _failedInARow = _reachedInARow = 0;
        _seenOnline = _lostAnnounced = false;
        State = ConnectionState.Unknown;
    }

    /// <summary>Adds one round and returns what changed, if anything worth announcing.</summary>
    public ConnectionChange Observe(DateTimeOffset now, bool reached)
    {
        if (reached)
        {
            _failedInARow = 0;
            _reachedInARow++;
        }
        else
        {
            if (_failedInARow == 0) _failingSince = now;
            _failedInARow++;
            _reachedInARow = 0;
        }

        if (State == ConnectionState.Offline)
        {
            if (_reachedInARow < RestoreAfter) return ConnectionChange.None;
            var downtime = now - _failingSince;
            bool announce = _lostAnnounced;
            _lostAnnounced = false;
            _recent.Clear();   // the outage's failures must not make the connection look unstable right after
            State = ConnectionState.Online;
            return announce ? new ConnectionChange(ConnectionChangeKind.Restored, downtime) : ConnectionChange.None;
        }

        if (!reached && _failedInARow >= OfflineAfter)
        {
            State = ConnectionState.Offline;
            _recent.Clear();
            if (!_seenOnline) return ConnectionChange.None;   // offline since the app started: nothing was lost
            _lostAnnounced = true;
            return new ConnectionChange(ConnectionChangeKind.Lost);
        }

        if (reached) _seenOnline = true;
        _recent.Enqueue(!reached);
        while (_recent.Count > Window) _recent.Dequeue();
        if (State == ConnectionState.Unknown && reached) State = ConnectionState.Online;

        int failures = _recent.Count(failed => failed);
        if (State == ConnectionState.Online && failures >= UnstableFailures)
        {
            State = ConnectionState.Unstable;
            if (now - _lastUnstable < UnstableCooldown) return ConnectionChange.None;
            _lastUnstable = now;
            return new ConnectionChange(ConnectionChangeKind.Unstable);
        }
        if (State == ConnectionState.Unstable && _recent.Reverse().Take(ClearWindow).Count(failed => failed) <= ClearFailures)
            State = ConnectionState.Online;
        return ConnectionChange.None;
    }
}

/// <summary>The words of the connection notices.</summary>
public static class ConnectionNotices
{
    public static string Text(ConnectionChange change) => change.Kind switch
    {
        ConnectionChangeKind.Lost => "Internet connection lost",
        ConnectionChangeKind.Restored => $"Back online · was down {Duration(change.Downtime)}",
        ConnectionChangeKind.Unstable => "Connection unstable · pings are timing out",
        _ => "",
    };

    public static string Duration(TimeSpan span)
    {
        int seconds = (int)Math.Round(Math.Max(0, span.TotalSeconds));
        if (seconds < 60) return $"{seconds} s";
        if (seconds < 3600) return seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds / 60} min {seconds % 60} s";
        return $"{seconds / 3600} h {seconds % 3600 / 60} min";
    }

    /// <summary>The Network page's status line.</summary>
    public static string StatusText(bool adapterOnline, ConnectionState state) =>
        !adapterOnline ? "Offline" : state switch { ConnectionState.Offline => "No internet", ConnectionState.Unstable => "Unstable", _ => "Connected" };
}
