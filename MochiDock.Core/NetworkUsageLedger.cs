using System.Globalization;
using System.Text.Json.Serialization;

namespace MochiDock.Core;

/// <summary>One local calendar day of network traffic: <see cref="D"/> is "yyyy-MM-dd" in the PC's local time, bytes received and sent.</summary>
public sealed class NetworkUsageDay
{
    [JsonPropertyName("d")] public string D { get; set; } = "";
    [JsonPropertyName("rx")] public long Rx { get; set; }
    [JsonPropertyName("tx")] public long Tx { get; set; }
}

/// <summary>Bytes received and sent over some period.</summary>
public readonly record struct NetworkUsageTotal(long Received, long Sent);

/// <summary>What <see cref="NetworkUsageLedger.Observe"/> did with a counter reading.</summary>
public enum NetworkUsageObservation
{
    /// <summary>First reading, or the adapter or counters changed: a new baseline, nothing added.</summary>
    Baseline,
    /// <summary>The difference to the last reading was added to the day.</summary>
    Counted,
    /// <summary>The difference was faster than the link can carry: nothing added and a new baseline.</summary>
    Rejected,
}

/// <summary>
/// Network usage kept per local day, forever (one small row a day). Pure: callers pass the date and the time. Totals for today, this
/// month, this year and all time come from the days. <see cref="Observe"/> turns raw counter readings of ONE adapter into added bytes; the
/// baseline lives only in memory, so after a restart, a reboot or an adapter change the first reading adds nothing, and a long pause
/// with the same adapter (locked, screen off, asleep) is counted as one gap. Traffic while MochiDock is not running is never counted.
/// </summary>
public sealed class NetworkUsageLedger
{
    private readonly SortedDictionary<string, NetworkUsageDay> _days = new(StringComparer.Ordinal);
    private string? _adapterId;
    private long _rawRx, _rawTx;
    private DateTimeOffset _lastAt;

    public NetworkUsageLedger(IEnumerable<NetworkUsageDay>? days = null)
    {
        foreach (var day in days ?? Enumerable.Empty<NetworkUsageDay>())
        {
            if (day is null || !TryParseDay(day.D, out _) || day.Rx < 0 || day.Tx < 0) continue;   // an unreadable row is skipped, not fatal
            if (_days.TryGetValue(day.D, out var existing)) { existing.Rx += day.Rx; existing.Tx += day.Tx; }
            else _days[day.D] = new NetworkUsageDay { D = day.D, Rx = day.Rx, Tx = day.Tx };
        }
    }

    public IReadOnlyList<NetworkUsageDay> Days => _days.Values.ToList();
    public int Count => _days.Count;

    public static string Key(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool TryParseDay(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Adds bytes to a day. Negative amounts are ignored.</summary>
    public void Add(DateOnly date, long received, long sent)
    {
        if (received < 0) received = 0;
        if (sent < 0) sent = 0;
        if (received == 0 && sent == 0) return;
        string key = Key(date);
        if (!_days.TryGetValue(key, out var day)) _days[key] = day = new NetworkUsageDay { D = key };
        day.Rx += received;
        day.Tx += sent;
    }

    /// <summary>
    /// Feeds one reading of the primary adapter's byte counters. <paramref name="maxBytesPerSecond"/> is the link's capacity with some
    /// headroom (0 or less means unknown, no check): a difference above it for the elapsed time is rejected.
    /// </summary>
    public NetworkUsageObservation Observe(string adapterId, long rawReceived, long rawSent, DateTimeOffset now, DateOnly localDate, double maxBytesPerSecond = 0)
    {
        bool sameAdapter = _adapterId == adapterId && rawReceived >= _rawRx && rawSent >= _rawTx && now >= _lastAt;
        long rx = rawReceived - _rawRx, tx = rawSent - _rawTx;
        double elapsed = (now - _lastAt).TotalSeconds;
        _adapterId = adapterId; _rawRx = rawReceived; _rawTx = rawSent; _lastAt = now;

        if (!sameAdapter) return NetworkUsageObservation.Baseline;
        if (maxBytesPerSecond > 0 && elapsed > 0 && (rx > maxBytesPerSecond * elapsed || tx > maxBytesPerSecond * elapsed))
            return NetworkUsageObservation.Rejected;
        Add(localDate, rx, tx);
        return NetworkUsageObservation.Counted;
    }

    /// <summary>Forgets the last reading, so the next one is a new baseline (the totals stay).</summary>
    public void ResetBaseline() => _adapterId = null;

    public NetworkUsageTotal Today(DateOnly today) => Sum(key => key == Key(today));
    public NetworkUsageTotal Month(DateOnly today) { string prefix = today.ToString("yyyy-MM", CultureInfo.InvariantCulture); return Sum(key => key.StartsWith(prefix, StringComparison.Ordinal)); }
    public NetworkUsageTotal Year(DateOnly today) { string prefix = today.ToString("yyyy", CultureInfo.InvariantCulture); return Sum(key => key.StartsWith(prefix, StringComparison.Ordinal)); }
    public NetworkUsageTotal AllTime() => Sum(_ => true);

    /// <summary>The first day that has traffic, or null when nothing was recorded.</summary>
    public DateOnly? Since
    {
        get
        {
            foreach (var key in _days.Keys) if (TryParseDay(key, out var d)) return d;
            return null;
        }
    }

    /// <summary>Drops every day (the user's reset). The baseline stays, so counting carries on from now.</summary>
    public void Clear() => _days.Clear();

    private NetworkUsageTotal Sum(Func<string, bool> include)
    {
        long rx = 0, tx = 0;
        foreach (var (key, day) in _days) if (include(key)) { rx += day.Rx; tx += day.Tx; }
        return new(rx, tx);
    }
}

/// <summary>Byte amounts and link limits for the network readouts.</summary>
public static class NetworkUsageFormat
{
    /// <summary>"512 MB", "3.4 GB" or "1.25 TB" (binary units); under 1 MB shows "0 MB" rounded like the Session row.</summary>
    public static string Bytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        const double mb = 1024.0 * 1024, gb = mb * 1024, tb = gb * 1024;
        // Switch at 999.95 GB so "1000.0 GB" and "1023.9 GB" never appear: it is wider than the row in the Network page can hold.
        if (bytes >= 999.95 * gb) return string.Create(CultureInfo.CurrentCulture, $"{bytes / tb:0.00} TB");
        if (bytes >= gb) return string.Create(CultureInfo.CurrentCulture, $"{bytes / gb:0.0} GB");
        return string.Create(CultureInfo.CurrentCulture, $"{bytes / mb:0.#} MB");
    }

    /// <summary>"↓ 3.4 GB · ↑ 512 MB".</summary>
    public static string Pair(NetworkUsageTotal total) => $"↓ {Bytes(total.Received)} · ↑ {Bytes(total.Sent)}";
}

/// <summary>The link-speed sanity check on a measured network rate.</summary>
public static class NetworkRateGuard
{
    public const double Headroom = 1.1;

    /// <summary>The fastest believable rate in bytes per second for a link of <paramref name="linkBitsPerSecond"/> (the adapter's Speed); null when the speed is unknown (zero or less).</summary>
    public static double? MaxBytesPerSecond(long linkBitsPerSecond) => linkBitsPerSecond > 0 ? linkBitsPerSecond / 8.0 * Headroom : null;

    /// <summary>True when either rate is above the link limit; always false without a limit.</summary>
    public static bool Exceeds(double downBytesPerSecond, double upBytesPerSecond, double? max) =>
        max is { } m && (downBytesPerSecond > m || upBytesPerSecond > m);
}
