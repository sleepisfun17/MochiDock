using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// "Rain soon": after each weather refresh, a short capsule notice (the timed hardware-notice slot) when rain, snow or a
/// thunderstorm is expected within the hour. <see cref="RainSoonPolicy"/> decides; tapping the notice opens Weather.
/// </summary>
public partial class MainViewModel
{
    private static readonly TimeSpan WeatherPollNormal = TimeSpan.FromMinutes(20), WeatherPollRainExpected = TimeSpan.FromMinutes(10);
    private readonly RainSoonPolicy _rainSoon = new();

    public bool RainSoonNotice
    {
        get => _settings?.RainSoonNotice ?? true;
        set
        {
            if (_settings == null || _settings.RainSoonNotice == value) return;
            UpdateSettings(s => s.RainSoonNotice = value, SettingsApply.None);
            OnPropertyChanged();
        }
    }

    private readonly AirAndUvNotice _airAndUv = new();

    public bool AirAndUvNotice
    {
        get => _settings?.AirAndUvNotice ?? false;
        set
        {
            if (_settings == null || _settings.AirAndUvNotice == value) return;
            UpdateSettings(s => s.AirAndUvNotice = value, SettingsApply.None);
            OnPropertyChanged();
        }
    }

    // After the rain check, which goes first: a warning that finds the capsule taken waits for the next refresh.
    private void CheckAirAndUv(WeatherInfo weather)
    {
        if (!AirAndUvNotice || IsHardwareNoticeVisible || !CanShowWeatherNotice()) return;
        if (_airAndUv.Evaluate(DateTime.Today, weather.Uv, weather.AirQuality) is not { } text) return;
        ShowCapsuleNotice(CapsuleNoticeKind.Weather, text);
        _noticeTone = NoticeTone.Attention;
        NotifyHardwareNotice();
    }

    private bool CanShowWeatherNotice() => CanShowCapsuleNotice() && ShouldShowNotification("Hardware");

    /// <summary>The capsule is free for a notice: no game, lock screen, message or prayer notice has it.</summary>
    private bool CanShowCapsuleNotice() =>
        !(_hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
          IsNotificationInMainPill || IsPrayerArrivalVisible || IsPrayerReminderVisible);

    /// <summary>Called on the UI thread after each weather poll.</summary>
    private void CheckRainSoon(WeatherInfo? weather)
    {
        var slots = weather?.Next15 ?? new List<PrecipitationSlot>();
        var now = DateTimeOffset.UtcNow;
        // Poll more often while rain is due in the next two hours, so the notice is not up to 20 minutes late.
        bool rainAhead = slots.Any(s => s.Start > now && RainSoonPolicy.KindOf(s.WeatherCode, s.Millimetres) != RainSoonKind.None);
        var interval = rainAhead ? WeatherPollRainExpected : WeatherPollNormal;
        if (_weatherPollTimer.Interval != interval) _weatherPollTimer.Interval = interval;

        var notice = _rainSoon.Evaluate(now, slots);   // always evaluated, so the policy tracks dry and wet spells even while muted
        if (notice is not { } rain || !RainSoonNotice) return;
        if (!CanShowWeatherNotice()) return;
        AppLog.Info("Weather", $"Rain soon notice: {rain.Text}.");
        ShowTwoLineNotice(CapsuleNoticeKind.Weather, rain.Text, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Around {DateTime.Now.AddMinutes(rain.Minutes):HH:mm}"));
        NotifyHardwareNotice();
    }

    // The weather is already shown; the air quality joins it, and then both can be judged.
    private async Task AddAirQualityAsync(WeatherInfo weather)
    {
        if (weather.AirQualityRequest is { } request) weather.AirQuality = await request;
        if (ReferenceEquals(weather, _weatherInfo)) CheckAirAndUv(weather);
    }

    private int _weatherPollGeneration;
    private CancellationTokenSource? _weatherPollCts;

    public Task<LocationGeocodeResult> ResolveLocationAsync(string query, CancellationToken cancellationToken = default) =>
        _weatherService.ResolveLocationAsync(query, cancellationToken);

    public async Task PollWeatherAsync(bool throwOnError = false)
    {
        int generation = ++_weatherPollGeneration;
        _weatherPollCts?.Cancel();
        _weatherPollCts?.Dispose();
        var cts = new CancellationTokenSource();
        _weatherPollCts = cts;

        string city = string.IsNullOrWhiteSpace(_settings?.WeatherCity) ? "Tokyo" : _settings!.WeatherCity.Trim();
        bool cityChanged = !string.Equals(_currentWeatherCity, city, StringComparison.OrdinalIgnoreCase);

        App.BeginOnUI(() =>
        {
            IsWeatherLoading = true;
            if (cityChanged) WeatherInfo = null;
            OnPropertyChanged(nameof(WeatherDisplayText));
            OnPropertyChanged(nameof(WeatherConditionText));
            OnPropertyChanged(nameof(WeatherCityDisplay));
            OnPropertyChanged(nameof(CompactCapsuleText));
        });

        WeatherInfo? weather = null;
        Exception? failure = null;
        try
        {
            weather = await _weatherService.GetWeatherAsync(city, cts.Token);
            if (weather == null) failure = new InvalidOperationException("Could not load weather data.");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Weather", ex);
            failure = ex;
        }
        finally
        {
            App.BeginOnUI(() =>
            {
                if (generation != _weatherPollGeneration) return;
                string activeCity = string.IsNullOrWhiteSpace(_settings?.WeatherCity) ? "Tokyo" : _settings!.WeatherCity.Trim();
                if (!string.Equals(city, activeCity, StringComparison.OrdinalIgnoreCase)) return;
                IsWeatherLoading = false;
                if (weather != null)
                {
                    if (weather.AirQualityRequest != null && string.Equals(_currentWeatherCity, city, StringComparison.OrdinalIgnoreCase))
                        weather.AirQuality = _weatherInfo?.AirQuality;   // the last one stays until the new one arrives
                    WeatherInfo = weather;
                    _currentWeatherCity = city;
                    CheckRainSoon(weather);
                    UiAsync.Fire(() => AddAirQualityAsync(weather), "Weather");
                }
                OnPropertyChanged(nameof(WeatherDisplayText));
                OnPropertyChanged(nameof(WeatherConditionText));
                OnPropertyChanged(nameof(WeatherCityDisplay));
                OnPropertyChanged(nameof(CompactCapsuleText));
            });
        }
        if (throwOnError && failure != null) throw failure;
    }

    public async Task RefreshWeatherAsync()
    {
        await PollWeatherAsync(throwOnError: true);
    }
}
