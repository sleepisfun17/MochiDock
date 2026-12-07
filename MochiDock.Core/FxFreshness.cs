using System.Globalization;

namespace MochiDock.Core;

/// <summary>What the FX card's footer should say about the selected quote's age.</summary>
/// <param name="Stale">Checks have stopped bringing this quote up to date.</param>
/// <param name="ShowRateTime">Checks work, but the source has not published a new rate for a while: say when it is from.</param>
public readonly record struct FxAge(bool Stale, bool ShowRateTime);

/// <summary>
/// Age rules and time texts for FX quotes. "Stale" is about fetching, never about the source time: a market that is
/// closed or publishes slowly (IDR in the Jakarta afternoon, any pair at the weekend) is not a failure.
/// </summary>
public static class FxFreshness
{
    /// <summary>The card checks every 5 minutes while shown and every 30 while hidden, on a 1-minute timer.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(35);

    public static FxAge Judge(DateTimeOffset sourceAt, DateTimeOffset fetchedAt, DateTimeOffset now, string provider)
    {
        var stale = now - fetchedAt > StaleAfter;
        var oldAfter = provider == "Yahoo Finance" ? TimeSpan.FromHours(2) : TimeSpan.FromHours(48);
        return new(stale, !stale && now - sourceAt > oldAfter);
    }

    /// <summary>
    /// Whether a daily fallback quote takes the cached quote's place: only when its rate is newer, or when the same
    /// provider confirms the same rate (which records that the check worked).
    /// </summary>
    public static bool FallbackReplaces(DateTimeOffset cachedSourceAt, string cachedProvider,
        DateTimeOffset fallbackSourceAt, string fallbackProvider) =>
        fallbackSourceAt > cachedSourceAt || fallbackSourceAt == cachedSourceAt && fallbackProvider == cachedProvider;

    /// <summary>Footer time in the given zone: "22:05", or "7 Dec 22:05" (in the chosen date style) with the date.</summary>
    public static string ShortTime(DateTimeOffset at, TimeZoneInfo zone, bool withDate)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone).DateTime;
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return withDate ? DateDisplay.Short(local) + " " + time : time;
    }

    /// <summary>Tooltip time: "2026-12-07 17:05 (local, UTC+07:00) · 10:05 UTC" (the UTC date is added when it differs).</summary>
    public static string LocalAndUtc(DateTimeOffset at, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var utc = at.ToUniversalTime();
        var utcFormat = utc.Date == local.Date ? "HH:mm" : "yyyy-MM-dd HH:mm";
        return string.Create(CultureInfo.InvariantCulture,
            $"{local:yyyy-MM-dd HH:mm} (local, UTC{local:zzz}) · {utc.ToString(utcFormat, CultureInfo.InvariantCulture)} UTC");
    }
}

/// <summary>Keeps a repeating failure from flooding the log: one line per key until the error changes or an hour passes.</summary>
public sealed class FxLogThrottle
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromHours(1);
    readonly Dictionary<string, (string Error, DateTimeOffset At)> last = new();

    public bool ShouldLog(string key, string error, DateTimeOffset now)
    {
        lock (last)
        {
            if (last.TryGetValue(key, out var prior) && prior.Error == error && now - prior.At < Cooldown) return false;
            last[key] = (error, now);
            return true;
        }
    }

    /// <summary>A success: the next failure of this key is news again.</summary>
    public void Clear(string key) { lock (last) last.Remove(key); }

    /// <summary>The failure as a log word: the HTTP status when there is one, else the exception type.</summary>
    public static string Describe(Exception error) => error switch
    {
        System.Net.Http.HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        OperationCanceledException => "timeout",
        _ => error.GetType().Name
    };
}
