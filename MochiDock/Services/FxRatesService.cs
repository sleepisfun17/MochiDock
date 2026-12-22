using MochiDock.Core;

namespace MochiDock.Services;

public sealed class FxCache
{
    public int Version { get; set; }
    public Dictionary<string, MarketQuote> Markets { get; set; } = new();
    public FxQuote? Latest { get; set; }
    public DateTimeOffset RetryUntil { get; set; }
    public List<FxQuote> Hourly { get; set; } = new();
    public List<FxQuote> Daily { get; set; } = new();
    public List<DateTimeOffset> Requests { get; set; } = new();
    public DateTimeOffset NextCheck { get; set; }
    public DateTimeOffset LastManual { get; set; }
    public DateTimeOffset? LastChecked { get; set; }
    public DateTimeOffset? CollectionStarted { get; set; }
    public string HistoryError { get; set; } = "";
}

public sealed record FxViewState(FxQuote? Latest, FxQuote[] Hourly, FxQuote[] Daily, string Status,
    string HistoryError, DateTimeOffset? Checked, DateTimeOffset NextCheck, DateTimeOffset? CollectionStarted = null);

public sealed class FxRatesService : IDisposable
{
    readonly KeylessFxProvider keyless;
    readonly string path;
    readonly Func<DateTimeOffset> clock;
    readonly TimeSpan requestTimeout = TimeSpan.FromSeconds(8);
    readonly SemaphoreSlim gate = new(1, 1);
    readonly object configurationLock = new();
    readonly CancellationTokenSource lifetime = new();
    readonly FxLogThrottle log = new();
    CancellationTokenSource configuration = new();
    readonly List<CancellationTokenSource> retired = new();
    readonly System.Threading.Timer timer;

    string[] pairs;
    FxCache cache = new();
    bool enabled = true, suspended, disposed, visible;
    int generation;
    Task? stopTask;
    IReadOnlyDictionary<string, MarketQuote> publishedMarkets = new Dictionary<string, MarketQuote>();

    /// <summary>The three pairs the card shows (always normalized, always three).</summary>
    public IReadOnlyList<string> Pairs => pairs;
    public string SelectedPair { get; private set; }
    public string SelectedSpan { get; private set; } = "7D";
    public bool Hourly => SelectedSpan == "7D";
    public IReadOnlyDictionary<string, MarketQuote> Markets => publishedMarkets;
    public FxViewState State { get; private set; } = new(null, [], [], "Loading", "", null, default);
    public event Action? Changed;

    public FxRatesService(KeylessFxProvider provider, string? directory = null, Func<DateTimeOffset>? clock = null, IEnumerable<string>? initialPairs = null)
    {
        keyless = provider ?? throw new ArgumentNullException(nameof(provider));
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        path = System.IO.Path.Combine(directory ?? System.IO.Path.Combine(AppDataPaths.Local, "FxRates"), "rates.json");
        pairs = FxPairPolicy.Normalize(initialPairs);
        SelectedPair = pairs[2];
        timer = new(_ => { _ = RefreshAsync(); }, null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>
    /// Replaces the shown pairs: keeps the selection on a selected pair, drops cached quotes and history of pairs
    /// that are no longer shown, and refreshes.
    /// </summary>
    public void SetPairs(IEnumerable<string>? requested)
    {
        var next = FxPairPolicy.Normalize(requested);
        if (next.SequenceEqual(pairs)) return;
        CancellationToken token;
        lock (configurationLock)
        {
            if (disposed) return;
            pairs = next;
            if (!next.Contains(SelectedPair)) SelectedPair = next[2];
            Invalidate();   // an in-flight refresh was for the old pairs
            token = configuration.Token;
        }
        _ = ApplyPairsAsync(next, token);
    }

    async Task ApplyPairsAsync(string[] next, CancellationToken token)
    {
        try
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (token.IsCancellationRequested) return;   // a newer change or shutdown took over
                foreach (var key in cache.Markets.Keys.Where(k => !next.Contains(k.Split(':')[0])).ToList()) cache.Markets.Remove(key);
                cache.NextCheck = default;
                Publish(State.Status);   // Changed handlers marshal to their own dispatcher
            }
            finally { gate.Release(); }
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    public void SelectMarket(string pair, bool hourly) { SelectedPair = pair; SelectedSpan = hourly ? "7D" : "1M"; _ = RefreshAsync(); }
    public void SelectSpan(string span) { SelectedSpan = span; _ = RefreshAsync(); }

    /// <summary>The selected pair's 24-hour change in percent (the figure the FX card's header shows), or null when unknown.</summary>
    public decimal? SelectedChangePercent() =>
        Markets.TryGetValue(SelectedPair, out var quote) ? Delta24h(quote.Value, SelectedPair, Markets) : null;

    /// <summary>
    /// A pair's 24-hour change from timestamped hourly history bars within the allowed gap limit; null when unavailable.
    /// Multi-day/month/year chartPreviousClose values are never presented as a 24-hour change.
    /// </summary>
    public static decimal? Delta24h(decimal currentValue, string pairName, IReadOnlyDictionary<string, MarketQuote> markets)
    {
        foreach (var key in new[] { pairName + ":7D", pairName + ":1h", pairName })
        {
            if (!markets.TryGetValue(key, out var history) || history.Bars is not { Length: >= 2 } bars) continue;
            var now = history.SourceAt > DateTimeOffset.MinValue ? history.SourceAt : DateTimeOffset.UtcNow;
            var delta = FxMath.Calculate24hDelta(currentValue, bars.Select(b => (b.At, b.Value)), now);
            if (delta.HasValue) return delta;
        }
        return null;
    }

    public void SetVisible(bool value) { visible = value; if (value) { cache.NextCheck = default; _ = RefreshAsync(); } }

    public async Task StartAsync(bool isEnabled, bool runTimer = true)
    {
        await gate.WaitAsync();
        try
        {
            if (disposed) return;
            enabled = isEnabled;
            var loaded = await Task.Run(() => AtomicJsonStore.Load(path, () => new FxCache()), lifetime.Token).ConfigureAwait(false);
            cache = loaded.Value;
            cache.Markets ??= new();
            cache.Markets = cache.Markets
                .Where(p => p.Value is { Value: > 0 } q && q.SourceAt > DateTimeOffset.UnixEpoch && q.SourceAt <= clock().AddMinutes(5) && q.Bars is not null && pairs.Contains(p.Key.Split(':')[0]))
                .ToDictionary(p => p.Key, p => p.Value);
            if (cache.Version < 2)
            {
                if (System.IO.File.Exists(path) && !System.IO.File.Exists(path + ".v1.bak")) System.IO.File.Copy(path, path + ".v1.bak");
                cache.Version = 2;
            }
            Publish(!enabled ? "Disabled — cached data retained." : loaded.CanWrite ? "Cached — checking configuration…" : "Failed to read cache; writes are blocked.");
            if (runTimer && !disposed) timer.Change(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        }
        catch (OperationCanceledException) { }
        catch { Publish("Failed to read cached FX data."); }
        finally { gate.Release(); }
        if (runTimer) await RefreshAsync().ConfigureAwait(false);
    }

    void Publish(string status)
    {
        publishedMarkets = new Dictionary<string, MarketQuote>(cache.Markets);
        State = new(cache.Latest, [], [], status, cache.HistoryError, cache.LastChecked, cache.NextCheck, cache.CollectionStarted);
        Changed?.Invoke();
    }

    Task Save(CancellationToken token) => Task.Run(() => AtomicJsonStore.Save(path, cache), token);

    void Invalidate()
    {
        generation++;
        configuration.Cancel();
        retired.Add(configuration);
        configuration = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
    }

    public void Configure(bool isEnabled, bool isSuspended)
    {
        CancellationToken token;
        lock (configurationLock)
        {
            if (disposed || enabled == isEnabled && suspended == isSuspended) return;
            enabled = isEnabled; suspended = isSuspended;
            Invalidate(); token = configuration.Token;
        }
        _ = ApplyConfigurationAsync(token);
    }

    async Task ApplyConfigurationAsync(CancellationToken token)
    {
        try
        {
            // A cancelled old request must finish before a resumed configuration refreshes.
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (token.IsCancellationRequested) return;
                if (!enabled) Publish("Disabled — cached data retained.");
                else if (suspended) Publish("Paused — cached data retained.");
            }
            finally { gate.Release(); }
            if (enabled && !suspended) await RefreshAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    public async Task RefreshAsync(bool manual = false)
    {
        CancellationToken token; int version;
        lock (configurationLock) { if (disposed || suspended || !enabled) return; token = configuration.Token; version = generation; }
        if (!await gate.WaitAsync(0)) return;
        bool Current() => !disposed && !token.IsCancellationRequested && version == generation;
        try
        {
            var now = clock();
            if (manual && now - cache.LastManual < TimeSpan.FromMinutes(1)) { Publish("Checked recently — refresh available every minute."); return; }
            if (manual) cache.LastManual = now;
            var span = SelectedSpan;
            var chartKey = SelectedPair + ":" + span;
            var ttl = span switch { "1Y" => TimeSpan.FromHours(6), "1M" => TimeSpan.FromMinutes(30), _ => TimeSpan.FromMinutes(15) };
            var chartDue = !cache.Markets.TryGetValue(chartKey, out var chart) || now - chart.FetchedAt >= ttl;
            bool latestDue = manual || now >= cache.NextCheck;
            if (!latestDue && !chartDue) return;
            bool failed = false, chartFetched = false;
            if (latestDue)
            {
                cache.NextCheck = now + (visible ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(30));
                var shown = pairs;
                var unfetched = new List<string>();
                foreach (var pair in shown)
                {
                    try
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(requestTimeout);
                        var quote = await keyless.Yahoo(pair, span, timeout.Token);
                        if (!Current()) return;
                        log.Clear(pair);
                        // An older answer never replaces a newer rate, but it still counts as a successful check.
                        cache.Markets[pair] = !cache.Markets.TryGetValue(pair, out var prior) || quote.SourceAt >= prior.SourceAt
                            ? quote : prior with { FetchedAt = quote.FetchedAt };
                        cache.Markets[pair + ":" + span] = quote;
                        if (pair + ":" + span == chartKey) chartFetched = true;
                        if (span is "7D" or "1M") cache.Markets[pair + ":1h"] = quote;   // both are hourly: the 24-hour change reads this
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception e) { failed = true; unfetched.Add(pair); LogFailure(pair, e); }
                }
                if (unfetched.Count > 0)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(24));
                    try
                    {
                        foreach (var quote in await keyless.Fallback(unfetched, timeout.Token))
                        {
                            if (!Current()) return;
                            if (!cache.Markets.TryGetValue(quote.Pair, out var old) || FxFreshness.FallbackReplaces(old.SourceAt, old.Provider, quote.SourceAt, quote.Provider))
                                cache.Markets[quote.Pair] = quote;
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception e)
                    {
                        if (log.ShouldLog("fallback", FxLogThrottle.Describe(e), clock()))
                            AppLog.Warn("FX", $"{string.Join(", ", unfetched)}: daily fallback failed ({FxLogThrottle.Describe(e)})");
                    }
                }
                cache.LastChecked = now;
            }
            if ((chartDue || manual) && !chartFetched)   // the latest-rate pass above already fetched the selected chart
            {
                var pair = SelectedPair;
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(requestTimeout);
                    var quote = await keyless.Yahoo(pair, span, timeout.Token);
                    if (!Current()) return;
                    cache.Markets[pair + ":" + span] = quote;
                    if (span is "7D" or "1M") cache.Markets[pair + ":1h"] = quote;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception e) { failed = true; LogFailure(pair, e); }
            }
            if (!Current()) return;
            await Save(token);
            if (Current()) Publish(failed ? "Some sources unavailable — cached data retained." : "Ready");
        }
        catch (OperationCanceledException) { }
        catch { if (Current()) Publish("FX unavailable — cached data retained."); }
        finally { gate.Release(); }
    }

    static TimeSpan ChartTtl(string span) =>
        span switch { "1Y" => TimeSpan.FromHours(6), "1M" => TimeSpan.FromMinutes(30), _ => TimeSpan.FromMinutes(15) };

    public static string NormalizeSpan(string? span) =>
        span?.ToUpperInvariant() switch { "1M" => "1M", "1Y" => "1Y", _ => "7D" };

    /// <summary>
    /// Fetches one pair's history for an outside viewer (the dashboard) without touching the card's selection.
    /// Cached charts younger than their span's TTL are left alone; waits for a running refresh instead of skipping.
    /// </summary>
    public async Task FetchChartAsync(string pair, string span)
    {
        span = NormalizeSpan(span);
        if (!pairs.Contains(pair)) return;
        CancellationToken token; int version;
        lock (configurationLock) { if (disposed || suspended || !enabled) return; token = configuration.Token; version = generation; }
        if (publishedMarkets.TryGetValue(pair + ":" + span, out var known) && clock() - known.FetchedAt < ChartTtl(span)) return;
        try { await gate.WaitAsync(token); }
        catch (OperationCanceledException) { return; }
        bool Current() => !disposed && !token.IsCancellationRequested && version == generation;
        try
        {
            if (!Current()) return;
            if (cache.Markets.TryGetValue(pair + ":" + span, out var chart) && clock() - chart.FetchedAt < ChartTtl(span)) return;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(requestTimeout);
                var quote = await keyless.Yahoo(pair, span, timeout.Token);
                if (!Current()) return;
                cache.Markets[pair + ":" + span] = quote;
                if (span is "7D" or "1M") cache.Markets[pair + ":1h"] = quote;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception e) { LogFailure(pair, e); return; }
            await Save(token);
            if (Current()) Publish(State.Status);
        }
        catch (OperationCanceledException) { }
        catch { }
        finally { gate.Release(); }
    }

    void LogFailure(string pair, Exception error)
    {
        if (error is FxCoolingDownException) return;   // no request was made; the failure that started it is logged
        var what = FxLogThrottle.Describe(error);
        if (log.ShouldLog(pair, what, clock())) AppLog.Warn("FX", $"{pair}: Yahoo Finance failed ({what})");
    }

    public Task StopAsync()
    {
        lock (configurationLock)
        {
            if (stopTask is not null) return stopTask;
            disposed = true; generation++;
            timer.Dispose(); configuration.Cancel(); lifetime.Cancel();
            return stopTask = DrainAsync();
        }
    }

    async Task DrainAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            configuration.Dispose();
            foreach (var c in retired) c.Dispose();
            retired.Clear();
        }
        finally { gate.Release(); }
    }

    public void Dispose() { _ = StopAsync(); }
}
