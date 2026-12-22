namespace MochiDock.Core;

/// <param name="IsJointLeave">Indonesia's cuti bersama: a day employers may or may not give, so not a certain day off.</param>
public record HolidayItem(string Date, string NameLocal, string NameEn, string Country, bool IsJointLeave = false);

public static class HolidayEngine
{
    // The list in use: the one built into the app until a newer valid one arrives (HolidayUpdateService).
    private static volatile HolidayData _data = HolidayData.BuiltIn;

    public static HolidayData Data => _data;

    /// <summary>Uses <paramref name="data"/> from now on unless it is older than the list in use. Returns whether the list changed.</summary>
    public static bool Use(HolidayData data)
    {
        var current = _data;
        if (data.Updated < current.Updated || data.SameAs(current)) return false;
        _data = data;
        return true;
    }

    /// <summary>Tests only: goes back to the list built into the app.</summary>
    internal static void Reset() => _data = HolidayData.BuiltIn;

    public static IReadOnlyList<HolidayItem> GetHolidays(DateTime date, bool enableJapan, bool enableIndonesia)
    {
        string dateStr = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return _data.Holidays
            .Where(h => h.Date == dateStr &&
                        ((enableJapan && h.Country == "jp") ||
                         (enableIndonesia && h.Country == "id")))
            .ToList();
    }

    /// <summary>
    /// The nearest holiday on or after <paramref name="from"/> for the enabled countries (both of a day, when Japan and Indonesia share
    /// one), with its date; null when none is enabled or the list has run out, rather than a guess.
    /// Joint leave is skipped unless <paramref name="countJointLeave"/> is on.
    /// </summary>
    public static (DateTime Date, IReadOnlyList<HolidayItem> Holidays)? Next(DateTime from, bool enableJapan, bool enableIndonesia, bool countJointLeave = false)
    {
        if (!enableJapan && !enableIndonesia) return null;
        string fromStr = from.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var first = _data.Holidays
            .Where(h => string.CompareOrdinal(h.Date, fromStr) >= 0 && (countJointLeave || !h.IsJointLeave) && ((enableJapan && h.Country == "jp") || (enableIndonesia && h.Country == "id")))
            .OrderBy(h => h.Date, StringComparer.Ordinal)
            .FirstOrDefault();
        if (first is null) return null;
        var date = DateTime.ParseExact(first.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return (date, GetHolidays(date, enableJapan, enableIndonesia).Where(h => countJointLeave || !h.IsJointLeave).ToList());
    }

    /// <summary>
    /// Each enabled country's own nearest holiday on or after <paramref name="from"/>, nearest first: Japan's and Indonesia's next
    /// holidays both show even when one is weeks after the other. A country whose list has run out is left out.
    /// </summary>
    public static IReadOnlyList<(DateTime Date, HolidayItem Holiday)> NextPerCountry(DateTime from, bool enableJapan, bool enableIndonesia, bool countJointLeave = false)
    {
        var result = new List<(DateTime, HolidayItem)>();
        foreach (var (country, enabled) in new[] { ("jp", enableJapan), ("id", enableIndonesia) })
        {
            if (!enabled) continue;
            if (Next(from, country == "jp", country == "id", countJointLeave) is { Holidays.Count: > 0 } next)
                result.Add((next.Date, next.Holidays[0]));
        }
        return result.OrderBy(r => r.Item1).ThenBy(r => r.Item2.Country, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether the day is a public holiday; joint leave counts only with <paramref name="countJointLeave"/>.</summary>
    public static bool IsHoliday(DateTime date, bool enableJapan, bool enableIndonesia, bool countJointLeave = false)
    {
        string dateStr = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return _data.Holidays.Any(h => h.Date == dateStr && (countJointLeave || !h.IsJointLeave) &&
                                        ((enableJapan && h.Country == "jp") ||
                                         (enableIndonesia && h.Country == "id")));
    }

    public static string NormalizePrimaryCountry(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "both";
        return value.Trim().ToLowerInvariant() switch
        {
            "jp" or "japan" => "jp",
            "id" or "indonesia" => "id",
            _ => "both",
        };
    }

    /// <summary>
    /// Which enabled countries count as actual local days off (red calendar day + fasting/Qadha day-off logic).
    /// When only one country is enabled, it is always treated as primary.
    /// </summary>
    public static (bool Japan, bool Indonesia) PrimaryHolidayFlags(bool enableJapan, bool enableIndonesia, string? primaryCountry)
    {
        if (enableJapan && enableIndonesia)
        {
            return NormalizePrimaryCountry(primaryCountry) switch
            {
                "jp" => (true, false),
                "id" => (false, true),
                _ => (true, true),
            };
        }
        return (enableJapan, enableIndonesia);
    }

    public static bool IsPrimaryHoliday(HolidayItem holiday, bool enableJapan, bool enableIndonesia, string? primaryCountry)
    {
        var (primaryJp, primaryId) = PrimaryHolidayFlags(enableJapan, enableIndonesia, primaryCountry);
        return (primaryJp && holiday.Country == "jp") || (primaryId && holiday.Country == "id");
    }

    /// <summary>Orders holidays so primary (local day-off) countries appear before secondary (reference) ones.</summary>
    public static IReadOnlyList<HolidayItem> OrderByPrimary(IReadOnlyList<HolidayItem> holidays, bool enableJapan, bool enableIndonesia, string? primaryCountry)
    {
        if (holidays.Count <= 1) return holidays;
        return holidays
            .OrderByDescending(h => IsPrimaryHoliday(h, enableJapan, enableIndonesia, primaryCountry))
            .ToList();
    }

    /// <summary>The enabled countries whose list does not reach <paramref name="year"/> yet: "Indonesia 2028 holidays are not announced yet", or empty.</summary>
    public static string MissingText(int year, bool enableJapan, bool enableIndonesia)
    {
        var missing = new List<string>();
        if (enableJapan && year > _data.JapanThrough) missing.Add("Japan");
        if (enableIndonesia && year > _data.IndonesiaThrough) missing.Add("Indonesia");
        return missing.Count == 0 ? "" : $"{string.Join(" and ", missing)} {year} holidays are not announced yet";
    }
}
