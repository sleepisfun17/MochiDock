using System.Globalization;

namespace MochiDock.Core;

/// <summary>Direction of surface barometric pressure change over the last ~3 hours.</summary>
public enum PressureTrend { Steady, Rising, Falling }

/// <summary>Formatting and trend helpers for secondary weather metrics (feels like, humidity, pressure, sunrise/sunset).</summary>
public static class WeatherMetrics
{
    private const double TrendThresholdHpa = 1.5;

    /// <summary>Compares current surface pressure to ~3 hours earlier; a 1.5 hPa shift marks rising or falling.</summary>
    public static PressureTrend PressureTrendFrom(double? currentHpa, double? threeHoursAgoHpa)
    {
        if (currentHpa is not { } now || threeHoursAgoHpa is not { } earlier) return PressureTrend.Steady;
        double diff = now - earlier;
        if (diff >= TrendThresholdHpa) return PressureTrend.Rising;
        if (diff <= -TrendThresholdHpa) return PressureTrend.Falling;
        return PressureTrend.Steady;
    }

    public static string TrendArrow(PressureTrend trend) => trend switch
    {
        PressureTrend.Rising => "↑",
        PressureTrend.Falling => "↓",
        _ => "→"
    };

    public static string TrendName(PressureTrend trend) => trend switch
    {
        PressureTrend.Rising => "Rising",
        PressureTrend.Falling => "Falling",
        _ => "Steady"
    };

    public static string FormatFeelsLike(double? feelsLike) =>
        feelsLike is { } f ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(f, MidpointRounding.AwayFromZero):0}°") : "—";

    public static string FeelsLikeLabel(double? feelsLike) => feelsLike switch
    {
        null => "",
        < 5 => "Cold",
        < 15 => "Cool",
        < 25 => "Mild",
        _ => "Warm"
    };

    public static double FeelsLikeProgress(double? feelsLike) =>
        feelsLike is { } f ? Math.Clamp((f + 5.0) / 40.0, 0.0, 1.0) : 0.0;

    public static string FormatHumidity(int? humidity) =>
        humidity is { } h ? string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(h, 0, 100)}%") : "—";

    public static string HumidityLabel(int? humidity) => humidity switch
    {
        null => "",
        < 30 => "Dry",
        <= 60 => "Comfortable",
        _ => "Humid"
    };

    public static double HumidityProgress(int? humidity) =>
        humidity is { } h ? Math.Clamp(h / 100.0, 0.0, 1.0) : 0.0;

    public static string FormatPressure(double? hpa, PressureTrend trend) =>
        hpa is { } p ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(p, MidpointRounding.AwayFromZero):0} hPa {TrendArrow(trend)}") : "—";

    public static double PressureProgress(double? hpa) =>
        hpa is { } p ? Math.Clamp((p - 980.0) / 60.0, 0.0, 1.0) : 0.5;

    private static readonly string[] ShortDirections = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    public static string CardinalShort(int? fromDegrees) =>
        fromDegrees is { } d ? ShortDirections[((int)Math.Round(d / 45.0, MidpointRounding.AwayFromZero) % 8 + 8) % 8] : "";

    /// <summary>Daytime sun progress (0 at sunrise, 1 at sunset); IsDay is false outside daylight hours.</summary>
    public static (bool IsDay, double Fraction) SunArcProgress(DateTime? sunrise, DateTime? sunset, DateTime now)
    {
        if (sunrise is not { } rise || sunset is not { } set || set <= rise) return (false, 0.0);
        if (now < rise) return (false, 0.0);
        if (now > set) return (false, 1.0);
        return (true, Math.Clamp((now - rise).TotalSeconds / (set - rise).TotalSeconds, 0.0, 1.0));
    }

    public static string FormatPressureToolTip(double? hpa, PressureTrend trend) =>
        hpa is { } p
            ? string.Create(CultureInfo.InvariantCulture, $"Surface pressure: {p:0.0} hPa ({TrendName(trend)})")
            : "Surface pressure";

    public static string FormatSunTimes(DateTime? sunrise, DateTime? sunset) => (sunrise, sunset) switch
    {
        ({ } rise, { } set) => string.Create(CultureInfo.InvariantCulture, $"{rise:HH:mm} / {set:HH:mm}"),
        ({ } rise, null) => string.Create(CultureInfo.InvariantCulture, $"↑ {rise:HH:mm}"),
        (null, { } set) => string.Create(CultureInfo.InvariantCulture, $"↓ {set:HH:mm}"),
        _ => "—"
    };

    /// <summary>Compact single-line summary of secondary weather metrics for the privacy screen.</summary>
    public static string FormatPrivacyDetails(
        double? feelsLike,
        int? humidity,
        Wind? wind,
        int? uv,
        int? aqi,
        double? pressureHpa,
        PressureTrend pressureTrend,
        DateTime? sunrise,
        DateTime? sunset)
    {
        var parts = new List<string>(6);
        if (feelsLike is { } f)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Feels {Math.Round(f, MidpointRounding.AwayFromZero):0}°"));
        if (humidity is { } h)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Humidity {Math.Clamp(h, 0, 100)}%"));
        if (wind is { } w && (w.Gust is not null || w.FromName is not null))
        {
            string windPart = w.FromName is { } dir ? $"Wind {dir}" : "Wind";
            if (w.Gust is { } g) windPart += string.Create(CultureInfo.InvariantCulture, $" · gusts {Math.Round(g, MidpointRounding.AwayFromZero):0} m/s");
            parts.Add(windPart);
        }
        if (uv is { } u)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"UV {u} {AirAndUv.UvName(u)}"));
        if (aqi is { } a)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Air {a} {AirAndUv.AqiName(a)}"));
        if (pressureHpa is { } p)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Math.Round(p, MidpointRounding.AwayFromZero):0} hPa {TrendArrow(pressureTrend)}"));
        if (sunrise is { } rise && sunset is { } set)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Sun {rise:HH:mm}–{set:HH:mm}"));
        return string.Join(" · ", parts);
    }
}
