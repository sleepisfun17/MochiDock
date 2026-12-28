using System.Globalization;

namespace MochiDock.Core;

/// <summary>The optional clock of another city in the Today card, "Jakarta 14:55".</summary>
public static class SecondClock
{
    static readonly SortedDictionary<string, string> Zones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Amsterdam"] = "Europe/Amsterdam", ["Athens"] = "Europe/Athens", ["Auckland"] = "Pacific/Auckland", ["Bali"] = "Asia/Makassar",
        ["Bangkok"] = "Asia/Bangkok", ["Beijing"] = "Asia/Shanghai", ["Berlin"] = "Europe/Berlin", ["Brisbane"] = "Australia/Brisbane",
        ["Buenos Aires"] = "America/Argentina/Buenos_Aires", ["Cairo"] = "Africa/Cairo", ["Chicago"] = "America/Chicago",
        ["Denver"] = "America/Denver", ["Dhaka"] = "Asia/Dhaka", ["Dubai"] = "Asia/Dubai", ["Hanoi"] = "Asia/Bangkok",
        ["Helsinki"] = "Europe/Helsinki", ["Hong Kong"] = "Asia/Hong_Kong", ["Honolulu"] = "Pacific/Honolulu", ["Istanbul"] = "Europe/Istanbul",
        ["Jakarta"] = "Asia/Jakarta", ["Jayapura"] = "Asia/Jayapura", ["Johannesburg"] = "Africa/Johannesburg", ["Karachi"] = "Asia/Karachi",
        ["Kuala Lumpur"] = "Asia/Kuala_Lumpur", ["Lagos"] = "Africa/Lagos", ["Lisbon"] = "Europe/Lisbon", ["London"] = "Europe/London",
        ["Los Angeles"] = "America/Los_Angeles", ["Madrid"] = "Europe/Madrid", ["Makassar"] = "Asia/Makassar", ["Manila"] = "Asia/Manila",
        ["Mecca"] = "Asia/Riyadh", ["Mexico City"] = "America/Mexico_City", ["Moscow"] = "Europe/Moscow", ["Mumbai"] = "Asia/Kolkata",
        ["Nairobi"] = "Africa/Nairobi", ["New Delhi"] = "Asia/Kolkata", ["New York"] = "America/New_York", ["Paris"] = "Europe/Paris",
        ["Perth"] = "Australia/Perth", ["Riyadh"] = "Asia/Riyadh", ["Rome"] = "Europe/Rome", ["Sao Paulo"] = "America/Sao_Paulo",
        ["Seoul"] = "Asia/Seoul", ["Singapore"] = "Asia/Singapore", ["Stockholm"] = "Europe/Stockholm", ["Sydney"] = "Australia/Sydney",
        ["Taipei"] = "Asia/Taipei", ["Tokyo"] = "Asia/Tokyo", ["Toronto"] = "America/Toronto", ["UTC"] = "UTC",
        ["Vancouver"] = "America/Vancouver", ["Zurich"] = "Europe/Zurich"
    };

    static readonly Dictionary<string, string> Countries = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Amsterdam"] = "Netherlands", ["Athens"] = "Greece", ["Auckland"] = "New Zealand", ["Bali"] = "Indonesia", ["Bangkok"] = "Thailand",
        ["Beijing"] = "China", ["Berlin"] = "Germany", ["Brisbane"] = "Australia", ["Buenos Aires"] = "Argentina", ["Cairo"] = "Egypt",
        ["Chicago"] = "United States", ["Denver"] = "United States", ["Dhaka"] = "Bangladesh", ["Dubai"] = "United Arab Emirates", ["Hanoi"] = "Vietnam",
        ["Helsinki"] = "Finland", ["Hong Kong"] = "Hong Kong", ["Honolulu"] = "United States", ["Istanbul"] = "Türkiye", ["Jakarta"] = "Indonesia",
        ["Jayapura"] = "Indonesia", ["Johannesburg"] = "South Africa", ["Karachi"] = "Pakistan", ["Kuala Lumpur"] = "Malaysia", ["Lagos"] = "Nigeria",
        ["Lisbon"] = "Portugal", ["London"] = "United Kingdom", ["Los Angeles"] = "United States", ["Madrid"] = "Spain", ["Makassar"] = "Indonesia",
        ["Manila"] = "Philippines", ["Mecca"] = "Saudi Arabia", ["Mexico City"] = "Mexico", ["Moscow"] = "Russia", ["Mumbai"] = "India",
        ["Nairobi"] = "Kenya", ["New Delhi"] = "India", ["New York"] = "United States", ["Paris"] = "France", ["Perth"] = "Australia",
        ["Riyadh"] = "Saudi Arabia", ["Rome"] = "Italy", ["Sao Paulo"] = "Brazil", ["Seoul"] = "South Korea", ["Singapore"] = "Singapore",
        ["Stockholm"] = "Sweden", ["Sydney"] = "Australia", ["Taipei"] = "Taiwan", ["Tokyo"] = "Japan", ["Toronto"] = "Canada",
        ["UTC"] = "", ["Vancouver"] = "Canada", ["Zurich"] = "Switzerland"
    };

    /// <summary>The cities to choose from, by name.</summary>
    public static IReadOnlyList<string> Cities { get; } = Zones.Keys.ToArray();

    /// <summary>The saved city as it is listed, or empty (off) for anything unknown.</summary>
    public static string Normalize(string? city) => Cities.FirstOrDefault(c => string.Equals(c, city?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>The country of a listed city; empty for UTC.</summary>
    public static string CountryOf(string city) => Countries.GetValueOrDefault(city, "");

    /// <summary>What else people type for its country.</summary>
    public static string OtherNames(string city) => CountryOf(city) switch
    {
        "United States" => "USA US America",
        "United Kingdom" => "UK England Britain",
        "United Arab Emirates" => "UAE",
        "Türkiye" => "Turkey",
        "Netherlands" => "Holland",
        _ => "",
    };

    /// <summary>The time zone of a listed city; null for anything unknown, also to Windows.</summary>
    public static TimeZoneInfo? ZoneOf(string? city) =>
        Normalize(city) is { Length: > 0 } name && TimeZoneInfo.TryFindSystemTimeZoneById(Zones[name], out var zone) ? zone : null;

    /// <summary>"Jakarta 14:55", or "Jakarta Tue 23:55" while it is another day there. Empty when off or when Windows does not know the zone.</summary>
    public static string Text(string? city, DateTimeOffset now)
    {
        string name = Normalize(city);
        if (ZoneOf(name) is not { } zone) return "";
        var there = TimeZoneInfo.ConvertTime(now, zone);
        return name + there.ToString(there.Date == now.Date ? " HH:mm" : " ddd HH:mm", CultureInfo.InvariantCulture);
    }
}
