using System.IO;
using System.Net.Http;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>
/// Keeps the holiday list current: reads <c>data/holidays.json</c> from the MochiDock repository about once a week (while a country's
/// holidays are on) or when asked, and hands a valid, newer list to <see cref="HolidayEngine"/>. The last good file is kept on disk;
/// without one, or offline, the list built into the app is used. Nothing about the user is sent.
/// </summary>
public sealed class HolidayUpdateService : IDisposable
{
    public const string Url = "https://raw.githubusercontent.com/sleepisfun17/MochiDock/main/data/holidays.json";
    public static readonly TimeSpan CheckEvery = TimeSpan.FromDays(7);
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(45), Recheck = TimeSpan.FromHours(6);

    public sealed class Saved
    {
        public DateTimeOffset? LastChecked { get; set; }
        public string? Data { get; set; }
    }

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _path;
    private readonly Func<DateTimeOffset> _now;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Saved _saved = new();
    private volatile string _problem = "";
    private volatile bool _checking;

    public HolidayUpdateService(HttpClient? http = null, string? path = null, Func<DateTimeOffset>? now = null)
    {
        _ownsHttp = http is null;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = HolidayData.MaxBytes };
        _path = path ?? Path.Combine(AppDataPaths.Local, "holidays.json");
        _now = now ?? (() => DateTimeOffset.Now);
    }

    /// <summary>The list or the status changed. Raised on a background thread.</summary>
    public event Action? Changed;

    public bool IsChecking => _checking;
    public DateTimeOffset? LastChecked => _saved.LastChecked;

    public string StatusText
    {
        get
        {
            var data = HolidayEngine.Data;
            string years = $"Japan to {data.JapanThrough}, Indonesia to {data.IndonesiaThrough}.";
            string check = _checking ? "Checking…" : _problem.Length > 0 ? _problem
                : LastChecked is { } last ? $"Last checked {DateDisplay.Short(last.LocalDateTime)}." : "Not checked yet.";
            return years + " " + check;
        }
    }

    /// <summary>Uses the file kept from an earlier check, if it is still valid and not older than the built-in list.</summary>
    public void LoadSaved()
    {
        _saved = AtomicJsonStore.Load(_path, () => new Saved()).Value;
        if (_saved.Data is null) return;
        if (HolidayData.TryParse(_saved.Data, out var data, out var error)) HolidayEngine.Use(data!);
        else AppLog.Warn("Holidays", "The saved holiday list was ignored: " + error);
    }

    /// <summary>Checks shortly after start and then every few hours whether a weekly check is due. <paramref name="enabled"/> is asked each time.</summary>
    public void Start(Func<bool> enabled) => _ = RunAsync(enabled, _stop.Token);

    private async Task RunAsync(Func<bool> enabled, CancellationToken token)
    {
        try
        {
            await Task.Delay(FirstCheck, token).ConfigureAwait(false);
            while (true)
            {
                if (enabled() && IsDue) await CheckAsync(token).ConfigureAwait(false);
                await Task.Delay(Recheck, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Warn("Holidays", ex); }
    }

    /// <summary>No successful check in the last week (or the clock was set back).</summary>
    public bool IsDue => LastChecked is not { } last || _now() - last >= CheckEvery || last > _now();

    /// <summary>Reads the file now. A failed or invalid download leaves the list in use alone.</summary>
    public async Task CheckAsync(CancellationToken token = default)
    {
        if (!await _gate.WaitAsync(0, CancellationToken.None).ConfigureAwait(false)) return;   // a check is already running
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _stop.Token);
            _checking = true;
            _problem = "";
            Changed?.Invoke();
            using var request = new HttpRequestMessage(HttpMethod.Get, Url);
            request.Headers.TryAddWithoutValidation("User-Agent", AppUserAgent.Value);
            using var response = await _http.SendAsync(request, linked.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false);
            if (!HolidayData.TryParse(json, out var data, out var error))
            {
                AppLog.Warn("Holidays", "The downloaded holiday list was rejected: " + error);
                _problem = "The new list could not be used, so the last good one stays.";
                return;
            }
            bool changed = HolidayEngine.Use(data!);
            // An older file than the list in use (for example just after an app update) is not kept.
            _saved = new Saved { LastChecked = _now(), Data = data!.SameAs(HolidayEngine.Data) ? json : _saved.Data };
            AtomicJsonStore.Save(_path, _saved);
            if (changed) AppLog.Info("Holidays", $"Holiday list updated ({data.Updated:yyyy-MM-dd}).");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || _stop.IsCancellationRequested) { }
        catch (Exception ex)
        {
            AppLog.Warn("Holidays", ex);
            _problem = "Could not check for new dates. MochiDock will try again later.";
        }
        finally
        {
            _checking = false;
            _gate.Release();
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (_ownsHttp) _http.Dispose();
    }
}
