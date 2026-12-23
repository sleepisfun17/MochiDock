using System.Globalization;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>How good or bad an index is, in the usual colors: green, yellow, orange, red and purple.</summary>
public enum IndexLevel { None, Good, Moderate, Elevated, High, Severe }

/// <summary>Names and levels for the UV index (WHO scale) and the US air quality index.</summary>
public static class AirAndUv
{
    /// <summary>From here on the sun or the air is worth a notice: UV "High", and air above "Moderate".</summary>
    public const int HighUv = 6, HighAqi = 101;

    public static int RoundUv(double uv) => (int)Math.Round(Math.Max(0, uv), MidpointRounding.AwayFromZero);

    public static string UvName(int uv) => uv switch { < 3 => "Low", < 6 => "Moderate", < 8 => "High", < 11 => "Very high", _ => "Extreme" };

    public static IndexLevel UvLevel(int? uv) => uv switch
    {
        null => IndexLevel.None, < 3 => IndexLevel.Good, < 6 => IndexLevel.Moderate, < 8 => IndexLevel.Elevated, < 11 => IndexLevel.High, _ => IndexLevel.Severe
    };

    /// <summary>"Very unhealthy" and "Hazardous" share the last color.</summary>
    public static IndexLevel AqiLevel(int? aqi) => aqi switch
    {
        null => IndexLevel.None, <= 50 => IndexLevel.Good, <= 100 => IndexLevel.Moderate, <= 150 => IndexLevel.Elevated, <= 200 => IndexLevel.High, _ => IndexLevel.Severe
    };

    /// <summary>The theme brush of a level.</summary>
    public static string BrushKey(IndexLevel level) => level switch
    {
        IndexLevel.Good => "IslandPositiveBrush", IndexLevel.Moderate => "IslandYellowBrush", IndexLevel.Elevated => "IslandOrangeBrush",
        IndexLevel.High => "IslandRedBrush", IndexLevel.Severe => "IslandPurpleBrush", _ => "IslandInkBrush"
    };

    public static string AqiName(int aqi) => aqi switch
    {
        <= 50 => "Good", <= 100 => "Moderate", <= 150 => "Unhealthy if sensitive", <= 200 => "Unhealthy", <= 300 => "Very unhealthy", _ => "Hazardous"
    };

    /// <summary>The current US air quality index in an Open-Meteo air quality answer, or null when it has none.</summary>
    public static int? ParseAqi(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("current", out var current) && current.ValueKind == JsonValueKind.Object
            && current.TryGetProperty("us_aqi", out var aqi) && aqi.ValueKind == JsonValueKind.Number && aqi.GetDouble() is >= 0 and < 10000 and var value
            ? (int)Math.Round(value) : null;
    }
}

/// <summary>Decides when to warn about strong sun or bad air: once a day for each, and again only when it gets a level worse.</summary>
public sealed class AirAndUvNotice
{
    private DateTime _day;
    private string? _uvLevel, _airLevel;
    private int _uvWarned, _airWarned;

    /// <summary>The notice to show now, or null. Call only when it can really be shown, so a held one is not lost.</summary>
    public string? Evaluate(DateTime day, int? uv, int? aqi)
    {
        if (_day != day.Date) { _day = day.Date; _uvLevel = _airLevel = null; _uvWarned = _airWarned = 0; }
        if (uv is { } u && u >= AirAndUv.HighUv && u > _uvWarned && AirAndUv.UvName(u) != _uvLevel)
        {
            _uvWarned = u;
            _uvLevel = AirAndUv.UvName(u);
            return $"Strong sun · UV {u.ToString(CultureInfo.InvariantCulture)} {_uvLevel}";
        }
        if (aqi is { } a && a >= AirAndUv.HighAqi && a > _airWarned && AirAndUv.AqiName(a) != _airLevel)
        {
            _airWarned = a;
            _airLevel = AirAndUv.AqiName(a);
            return $"Poor air · AQI {a.ToString(CultureInfo.InvariantCulture)} {_airLevel}";
        }
        return null;
    }
}
