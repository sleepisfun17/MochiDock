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
    DashboardState? _lastSent;
    // Album art cache: encoded once per track and picture, never per state.
    string _thumbKey = "";
    BitmapSource? _thumbSource;
    string? _thumbBase64;
    long _thumbGeneration;
    bool _disposed;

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
            SnapshotOnConnect = _ => _dispatcher.InvokeAsync(() => _disposed ? null : DashboardProtocol.Serialize(BuildState()), DispatcherPriority.Normal).Task,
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
        _lastSent = null;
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
        if (any && !_timer.IsEnabled) { _lastSent = null; _timer.Start(); }
        else if (!any) _timer.Stop();
    }

    void PublishIfChanged()
    {
        if (_disposed || _server is not { ClientCount: > 0 } server) return;
        try
        {
            var state = BuildState();
            if (state == _lastSent) return;
            _lastSent = state;
            server.Publish(DashboardProtocol.Serialize(state));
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
                DashboardProtocol.RoundSeconds(media.Position.TotalSeconds), DashboardProtocol.RoundSeconds(media.Duration.TotalSeconds), thumb.Length > 0 ? thumb : null)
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

        return new DashboardState(mediaDto, system, status);
    }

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
            case DashboardCommandKind.CustomAction: return RunCustomAction(command.ActionId ?? "");
            default: return "unknown cmd";
        }
    }

    string? RunCustomAction(string actionId)
    {
        if (string.Equals(actionId, "clear_media", StringComparison.OrdinalIgnoreCase)) { _viewModel.ClearMedia(); return null; }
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
