using System.Collections.ObjectModel;

namespace MochiDock.Models;

public class HourlyForecast
{
    public DateTime Time { get; set; }
    public float Temp { get; set; }
    public string IconKind { get; set; } = "Clear";
    public int RainProbability { get; set; }

    public string DisplayTime => MochiDock.Core.DateDisplay.HourLabel(Time);
    public string DisplayTemp => $"{Temp:0}°";
    /// <summary>Null when the provider gave none.</summary>
    public MochiDock.Core.Wind? Wind { get; set; }
}

public class DailyForecast
{
    public string DayName { get; set; } = "Today";
    public float MaxTemp { get; set; }
    public float MinTemp { get; set; }
    public string IconKind { get; set; } = "Clear";
    public int RainProbability { get; set; }

    public string TempRange => $"{MaxTemp:0}° / {MinTemp:0}°";
    /// <summary>The day's strongest wind and gusts, and its usual direction; null when the provider gave none.</summary>
    public MochiDock.Core.Wind? Wind { get; set; }
}

public class WeatherInfo : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public float Temperature { get; set; }
    public float WindSpeed { get; set; }
    /// <summary>Null when the provider gave none.</summary>
    public double? WindGust { get; set; }
    /// <summary>Where the wind comes from, in degrees; null when the provider gave none.</summary>
    public int? WindFrom { get; set; }
    public MochiDock.Core.Wind Wind => new(WindSpeed, WindGust, WindFrom);
    public string Condition { get; set; } = "Clear";
    public string IconKind { get; set; } = "Clear";
    public string WeatherIcon { get; set; } = "☀️";
    public bool? IsDay { get; set; }
    public string? IconUrl { get; set; }

    public string ResolvedCityName { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>The UV index now and today's highest, and the US air quality index; null when the provider gave none.</summary>
    public int? Uv { get; set; }
    public int? UvMaxToday { get; set; }
    public int? AirQuality
    {
        get => _airQuality;
        set
        {
            if (_airQuality == value) return;
            _airQuality = value;
            PropertyChanged?.Invoke(this, new(nameof(AirQuality)));
            PropertyChanged?.Invoke(this, new(nameof(AirText)));
            PropertyChanged?.Invoke(this, new(nameof(AirLevel)));
        }
    }
    private int? _airQuality;
    /// <summary>The air quality comes from its own service and may arrive after the weather is shown.</summary>
    internal Task<int?>? AirQualityRequest { get; set; }
    public string UvText => Uv is { } uv ? $"UV {uv} {MochiDock.Core.AirAndUv.UvName(uv)}" : "";
    public string UvToolTip => UvMaxToday is { } max ? $"UV index now. Highest today: {max} ({MochiDock.Core.AirAndUv.UvName(max)})" : "UV index now";
    public MochiDock.Core.IndexLevel UvLevel => MochiDock.Core.AirAndUv.UvLevel(Uv);
    public string AirText => AirQuality is { } aqi ? $"Air {aqi} {MochiDock.Core.AirAndUv.AqiName(aqi)}" : "";
    public MochiDock.Core.IndexLevel AirLevel => MochiDock.Core.AirAndUv.AqiLevel(AirQuality);

    /// <summary>When the wind is strong in the hours of <see cref="HourlyList"/>; null without hourly wind.</summary>
    public MochiDock.Core.WindOutlook? WindOutlook { get; set; }
    public bool HasWindyMap => MochiDock.Core.Winds.WindyUrl(Latitude, Longitude) is not null;

    public string DisplayText => $"{Temperature:0}°C · {WindSpeed:0.0} m/s";

    public ObservableCollection<HourlyForecast> HourlyList { get; set; } = new();
    public ObservableCollection<DailyForecast> DailyList { get; set; } = new();
    /// <summary>The next two hours of precipitation in 15-minute steps (Open-Meteo only; empty from the fallback provider).</summary>
    public List<MochiDock.Core.PrecipitationSlot> Next15 { get; set; } = new();
}
