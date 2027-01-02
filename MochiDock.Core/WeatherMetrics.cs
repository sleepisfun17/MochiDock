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

    public static string FormatHumidity(int? humidity) =>
        humidity is { } h ? string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(h, 0, 100)}%") : "—";

    public static string FormatPressure(double? hpa, PressureTrend trend) =>
        hpa is { } p ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(p, MidpointRounding.AwayFromZero):0} hPa {TrendArrow(trend)}") : "—";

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
