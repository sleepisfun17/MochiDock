using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.ViewModels;

namespace MochiDock.Services;

/// <summary>
/// Connects <see cref="DashboardPipeServer"/> to the dock: reads media, hardware and capsule state from <see cref="MainViewModel"/>
/// on the UI dispatcher, publishes it as JSON when it changes, and runs the client's commands through the dock's own handlers.
///
/// Opt-in: the pipe exists only while <c>AppSettings.EnableDashboardPipe</c> is on (off by default), and follows the setting live.
/// Even then it costs nothing while no client is connected: the sampling timer only runs with at least one client, and only then
/// does the view model keep hardware readings coming (<see cref="MainViewModel.HasExternalStatsConsumer"/>).
/// </summary>
public sealed class DashboardBridge : IDisposable
{
    readonly MainViewModel _viewModel;
    readonly AudioEndpointService _audio;
    readonly Dispatcher _dispatcher;
    readonly string? _pipeName;
    DashboardPipeServer? _server;
    readonly DispatcherTimer _timer;
    readonly object _volumeGate = new();
    int? _volumePercent;
    bool? _muted;
    string? _lastSent;   // the last state sent, without its album art (artId stands for it); compared as text because records compare their lists by reference
    // Album art cache: encoded once per track and picture, never per state.
    string _thumbKey = "";
    BitmapSource? _thumbSource;
    string? _thumbBase64;
    long _thumbGeneration;
    bool _disposed;
    // The FX history a dashboard asked for ("fx:chart:<pair>:<span>"); empty when none. Re-asked every few minutes.
    string _chartPair = "", _chartSpan = "";
    DateTime _chartAskedUtc;

    public DashboardBridge(MainViewModel viewModel, AudioEndpointService audio, Dispatcher dispatcher, string? pipeName = null)
    {
        _viewModel = viewModel;
        _audio = audio;
        _dispatcher = dispatcher;
        _pipeName = pipeName;
        _timer = new DispatcherTimer(DashboardProtocol.MinSendInterval, DispatcherPriority.Background, (_, _) => PublishIfChanged(), dispatcher);
    }

    /// <summary>UI thread. Opens the pipe if the setting is on, and from then on follows every settings change (imports included).</summary>
    public void Start()
    {
        _viewModel.SettingsChanged += OnSettingsChanged;
        ApplySetting();
    }

    void OnSettingsChanged(SettingsApply _) => ApplySetting();

    void ApplySetting()
    {
        if (_disposed) return;
        bool wanted = _viewModel.Settings.EnableDashboardPipe;
        if (wanted && _server == null) OpenPipe();
        else if (!wanted && _server != null) ClosePipe();
    }

    void OpenPipe()
    {
        var server = new DashboardPipeServer(_pipeName)
        {
            SnapshotOnConnect = _ => _dispatcher.InvokeAsync(() => _disposed ? null : new DashboardLine(BuildState()), DispatcherPriority.Normal).Task,
            CommandHandler = command => _dispatcher.InvokeAsync(() => RunCommandAsync(command), DispatcherPriority.Normal).Task.Unwrap(),
        };
        // Counts from a pipe that was closed in the meantime are ignored.
        server.ClientCountChanged += count => _dispatcher.BeginInvoke(() => { if (ReferenceEquals(server, _server)) OnClientCountChanged(count); });
        _server = server;
        _audio.MasterVolumeChanged += OnMasterVolumeChanged;
        // The first level is read off the UI thread; later levels arrive through MasterVolumeChanged.
        _ = Task.Run(() =>
        {
            try { RecordVolume(_audio.GetMasterVolume(), _audio.IsMuted()); }
            catch (Exception ex) { AppLog.Warn("Dashboard", ex); }
        });
        server.Start();
    }

    /// <summary>UI thread. Stops sampling, unhooks the audio event and closes the pipe (clients see end of stream).</summary>
    void ClosePipe()
    {
        var server = _server;
        _server = null;
        _timer.Stop();
        _audio.MasterVolumeChanged -= OnMasterVolumeChanged;
        _viewModel.HasExternalStatsConsumer = false;
        _viewModel.AiUsageService.HasExternalConsumer = false;
        _viewModel.HasExternalAgentsConsumer = false;
        _lastSent = null;
        _chartPair = ""; _chartSpan = "";
        _thumbKey = ""; _thumbSource = null; _thumbBase64 = null; _thumbGeneration++;
        server?.Stop(TimeSpan.FromSeconds(1));
    }

    void OnMasterVolumeChanged(float percent, bool muted) => RecordVolume(percent, muted);

    void RecordVolume(float percent, bool muted)
    {
        lock (_volumeGate)
        {
            _volumePercent = (int)Math.Round(Math.Clamp(percent, 0f, 100f));
            _muted = muted;
        }
    }

    void OnClientCountChanged(int count)
    {
        if (_disposed) return;
        bool any = count > 0;
        _viewModel.HasExternalStatsConsumer = any;
        _viewModel.AiUsageService.HasExternalConsumer = any;
        _viewModel.HasExternalAgentsConsumer = any;
        if (any && !_timer.IsEnabled) { _lastSent = null; _timer.Start(); }
        else if (!any) _timer.Stop();
    }

    void PublishIfChanged()
    {
        if (_disposed || _server is not { ClientCount: > 0 } server) return;
        try
        {
            var line = new DashboardLine(BuildState());
            if (line.WithoutArt == _lastSent) return;
            _lastSent = line.WithoutArt;
            server.Publish(line);
        }
        catch (Exception ex) { AppLog.Warn("Dashboard", ex); }
    }

    /// <summary>UI thread only.</summary>
    DashboardState BuildState()
    {
        var media = _viewModel.CurrentMedia;
        // The idle placeholder ("Mochi Dock" / "Ready") has no session; report it as no media rather than as a track.
        bool hasMedia = !string.IsNullOrEmpty(media.SessionIdentity);
        string thumb = hasMedia ? ThumbnailFor(media.SessionIdentity, media.Title, media.Artist, media.Album, media.AlbumArt) ?? "" : "";
        var mediaDto = hasMedia
            ? new DashboardMedia(media.IsPlaying, media.Title ?? "", media.Artist ?? "", media.Album ?? "",
                DashboardProtocol.RoundSeconds(media.Position.TotalSeconds), DashboardProtocol.RoundSeconds(media.Duration.TotalSeconds), thumb.Length > 0 ? thumb : null,
                thumb.Length > 0 ? _thumbGeneration.ToString(CultureInfo.InvariantCulture) : null)
            : new DashboardMedia(false, "", "", "", 0, 0, null);

        var stats = _viewModel.HardwareStats;
        int? volume; bool? muted;
        lock (_volumeGate) { volume = _volumePercent; muted = _muted; }
        var system = new DashboardSystem(
            CpuPercent: DashboardProtocol.RoundOne(stats.CpuUsageReading?.Value),
            GpuPercent: DashboardProtocol.RoundOne(stats.GpuUsageReading?.Value),
            RamUsedGb: stats.TotalRamGb > 0 ? DashboardProtocol.RoundOne(stats.UsedRamGb) : null,
            RamTotalGb: stats.TotalRamGb > 0 ? DashboardProtocol.RoundOne(stats.TotalRamGb) : null,
            VolumePercent: volume,
            IsMuted: muted);

        var status = new DashboardStatus(
            ActiveMode: _viewModel.IsGamingSessionActive ? "Gaming" : _viewModel.ActiveCardType.ToString(),
            NotificationCount: _viewModel.NotificationCount,
            HeadlineText: _viewModel.CompactCapsuleText ?? "");

        var w = _viewModel.WeatherInfo;
        var weather = new DashboardWeather(
            TempC: w != null ? DashboardProtocol.RoundOne(w.Temperature) : null,
            Condition: w?.Condition ?? "",
            IconKind: w?.IconKind ?? "Clear",
            City: _viewModel.WeatherCityDisplay);

        // Live quotes live per pair in FxRatesService.Markets (the legacy State.Latest is no longer filled).
        var fxService = _viewModel.Fx;
        var markets = fxService?.Markets;
        var fxPairs = (fxService?.Pairs ?? Array.Empty<string>()).Select(pair =>
        {
            if (markets == null || !markets.TryGetValue(pair, out var quote) || quote.Value <= 0)
                return new DashboardFxPair(pair, null, null);
            decimal? change = FxRatesService.Delta24h(quote.Value, pair, markets);
            return new DashboardFxPair(pair, RoundFx((double)quote.Value),
                change is { } c ? Math.Round((double)c, 2) : null);
        }).ToList();
        var fx = new DashboardFx(SelectedPair: fxService?.SelectedPair ?? "", Pairs: fxPairs, Chart: BuildFxChart(fxService));

        var ps = _viewModel.CurrentPrayerSchedule;
        int? minsLeft = ps?.NextPrayerInstant is { } nextAt
            ? Math.Max(0, MochiDock.Core.PrayerCountdownState.Minutes(nextAt, ps.NowUtc))
            : null;
        var prayer = new DashboardPrayer(
            NextName: _viewModel.NextPrayerLabel,
            NextTime: ps?.NextPrayer?.FormattedTime ?? "",
            MinutesLeft: minsLeft,
            City: _viewModel.WeatherCityDisplay);

        var now = DateTime.Now;
        var todayEnd = DateTime.Today.AddDays(1);
        var upcoming = (_viewModel.CalendarFeed?.Events ?? Array.Empty<AgendaEvent>())
            .Where(e => e.End > now && e.Start < todayEnd)
            .OrderBy(e => e.Start)
            .ToList();
        var e1 = upcoming.Count > 0 ? upcoming[0] : null;
        var e2 = upcoming.Count > 1 ? upcoming[1] : null;
        var today = new DashboardToday(
            TotalCount: upcoming.Count,
            NextTime: e1 == null ? null : e1.AllDay ? "All day" : e1.Start.ToString("HH:mm"),
            NextTitle: e1?.Title,
            SecondTime: e2 == null ? null : e2.AllDay ? "All day" : e2.Start.ToString("HH:mm"),
            SecondTitle: e2?.Title);

        // AI usage: the AI card's providers (most headroom first). Reads continue while a dashboard is connected.
        var aiService = _viewModel.AiUsageService;
        var ai = new DashboardAi(
            Updated: aiService.LastUpdatedText ?? "",
            Providers: aiService.Snapshots.Take(6).Select(s => new DashboardAiProvider(
                Name: s.ProviderName,
                Plan: s.Plan ?? "",
                State: s.State.ToString(),
                Windows: (s.Windows ?? new List<AiUsageWindow>()).Take(4)
                    .Select(w => new DashboardAiWindow(w.Label, Math.Round(Math.Clamp(w.UsedRatio, 0, 1), 3), w.ResetsInText ?? ""))
                    .ToList())).ToList());

        var (phase, remaining, total) = _viewModel.PomodoroReading;
        var pomodoro = new DashboardPomodoro(
            Phase: phase.ToString(),
            RemainingSec: (int)Math.Max(0, Math.Ceiling(remaining.TotalSeconds)),
            TotalSec: (int)Math.Max(0, Math.Round(total.TotalSeconds)));

        return new DashboardState(mediaDto, system, status, weather, fx, prayer, today, ai, pomodoro, _viewModel.AgentsForDashboard());
    }

    /// <summary>The history a dashboard asked for, downsampled to at most MaxChartPoints values; null until it has been fetched.</summary>
    DashboardFxChart? BuildFxChart(FxRatesService? fxService)
    {
        if (fxService == null || _chartPair.Length == 0) return null;
        if (DateTime.UtcNow - _chartAskedUtc > TimeSpan.FromMinutes(5)) RequestChart();
        if (!fxService.Markets.TryGetValue(_chartPair + ":" + _chartSpan, out var quote) || quote.Bars is not { Length: >= 2 } bars)
            return null;
        var values = bars.Where(b => b.Value > 0).Select(b => RoundFx((double)b.Value)).ToList();
        if (values.Count < 2) return null;
        var sampled = DashboardProtocol.Downsample(values, DashboardProtocol.MaxChartPoints);
        // Low / average / high from every bar, so the figures match the FX card.
        var exact = bars.Where(b => b.Value > 0).Select(b => b.Value).ToList();
        return new DashboardFxChart(_chartPair, _chartSpan, sampled,
            bars[0].At.ToString("o", CultureInfo.InvariantCulture), bars[^1].At.ToString("o", CultureInfo.InvariantCulture),
            RoundFx((double)exact.Min()), RoundFx((double)exact.Average()), RoundFx((double)exact.Max()));
    }

    void RequestChart()
    {
        _chartAskedUtc = DateTime.UtcNow;
        var fxService = _viewModel.Fx;
        string pair = _chartPair, span = _chartSpan;
        if (fxService == null || pair.Length == 0) return;
        _ = Task.Run(async () =>
        {
            try { await fxService.FetchChartAsync(pair, span); }
            catch (Exception ex) { AppLog.Warn("Dashboard", ex); }
        });
    }

    /// <summary>Whole numbers from 1000, 2 decimals from 100, else 3, so USD/IDR (16,000) and JPY/IDR (105.94) both stay readable and stable.</summary>
    static double RoundFx(double value) => value >= 1000 ? Math.Round(value) : value >= 100 ? Math.Round(value, 2) : Math.Round(value, 3);

    /// <summary>The cached Base64 thumbnail for this track, or null while it is still being encoded (or there is no art).</summary>
    string? ThumbnailFor(string session, string title, string artist, string album, BitmapSource? art)
    {
        string key = string.Join('\u001f', session, title, artist, album);
        if (key == _thumbKey && ReferenceEquals(art, _thumbSource)) return _thumbBase64;
        _thumbKey = key;
        _thumbSource = art;
        _thumbBase64 = null;
        long generation = ++_thumbGeneration;
        if (art == null) return null;
        if (!art.IsFrozen)
        {
            // A picture that cannot cross threads is encoded here; MediaService freezes its art, so this is the rare path.
            _thumbBase64 = EncodeThumbnail(art);
            return _thumbBase64;
        }
        _ = Task.Run(() => EncodeThumbnail(art)).ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully && t.Result != null)
                _dispatcher.BeginInvoke(() => { if (!_disposed && generation == _thumbGeneration) _thumbBase64 = t.Result; });
        }, TaskScheduler.Default);
        return null;
    }

    /// <summary>Scales the art to at most 160 x 160 and encodes it as JPEG (quality 85), returning Base64.</summary>
    static string? EncodeThumbnail(BitmapSource art)
    {
        try
        {
            int edge = Math.Max(art.PixelWidth, art.PixelHeight);
            if (edge <= 0) return null;
            BitmapSource source = art;
            double scale = Math.Min(1.0, DashboardProtocol.ThumbnailMaxEdge / (double)edge);
            if (scale < 1.0)
            {
                var scaled = new TransformedBitmap(art, new ScaleTransform(scale, scale));
                scaled.Freeze();
                source = scaled;
            }
            var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
        }
        catch (Exception ex) { AppLog.Warn("Dashboard", $"Thumbnail encode failed: {ex.GetType().Name}"); return null; }
    }

    /// <summary>UI thread. Returns null on success or the error text for the ack.</summary>
    async Task<string?> RunCommandAsync(DashboardCommand command)
    {
        if (_disposed) return "shutting down";
        switch (command.Kind)
        {
            case DashboardCommandKind.PlayPause: await _viewModel.TogglePlayPauseAsync(); return null;
            case DashboardCommandKind.NextTrack: await _viewModel.SkipNextAsync(); return null;
            case DashboardCommandKind.PrevTrack: await _viewModel.SkipPreviousAsync(); return null;
            case DashboardCommandKind.ToggleMute: _audio.ToggleMute(); return null;
            case DashboardCommandKind.SetVolume: _audio.SetMasterVolume(command.Value ?? 0); return null;
            case DashboardCommandKind.CustomAction when DashboardAgentList.Target(command.ActionId ?? "") is { } agent:
                return await _viewModel.RunAgentActionAsync(agent.Open, agent.Id);
            case DashboardCommandKind.CustomAction: return RunCustomAction(command.ActionId ?? "");
            default: return "unknown cmd";
        }
    }

    string? RunCustomAction(string actionId)
    {
        if (string.Equals(actionId, "clear_media", StringComparison.OrdinalIgnoreCase)) { _viewModel.ClearMedia(); return null; }
        if (string.Equals(actionId, "pomodoro:toggle", StringComparison.OrdinalIgnoreCase)) { _viewModel.TogglePomodoro(); return null; }
        if (string.Equals(actionId, "pomodoro:reset", StringComparison.OrdinalIgnoreCase)) { _viewModel.ResetPomodoro(); return null; }
        if (DashboardProtocol.FxChartTarget(actionId) is { } chart)
        {
            if (chart.Pair.Length > 0 && _viewModel.Fx?.Pairs.Contains(chart.Pair) != true) return "unknown pair";
            (_chartPair, _chartSpan) = chart;
            RequestChart();
            return null;
        }
        if (DashboardProtocol.ShowCardTarget(actionId) is { } card)
        {
            if (!Enum.TryParse<IslandCardType>(card, ignoreCase: true, out var type) || !Enum.IsDefined(type) || int.TryParse(card, out _))
                return "unknown card";
            _viewModel.NavigateManually(type);
            return null;
        }
        return "unknown actionId";
    }

    /// <summary>UI thread. Stops following the setting and closes the pipe if it is open.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _viewModel.SettingsChanged -= OnSettingsChanged;
        ClosePipe();
        _disposed = true;
    }
}
