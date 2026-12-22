using System.Globalization;
using System.Text.Json;

namespace MochiDock.Core;

/// <summary>
/// The holiday list read from <c>data/holidays.json</c>. The same file is built into the app and served from the repository, so
/// dates can be corrected or added without a release. A downloaded file is used only when all of it is valid.
/// </summary>
public sealed class HolidayData
{
    public const int Schema = 1;
    public const int MaxBytes = 256 * 1024;

    private HolidayData(DateOnly updated, IReadOnlyList<HolidayItem> holidays, int japanThrough, int indonesiaThrough)
    {
        Updated = updated;
        Holidays = holidays;
        JapanThrough = japanThrough;
        IndonesiaThrough = indonesiaThrough;
    }

    public DateOnly Updated { get; }
    public IReadOnlyList<HolidayItem> Holidays { get; }
    /// <summary>The last year whose dates are complete.</summary>
    public int JapanThrough { get; }
    public int IndonesiaThrough { get; }

    public static HolidayData BuiltIn { get; } = LoadBuiltIn();

    public bool SameAs(HolidayData other) =>
        Updated == other.Updated && JapanThrough == other.JapanThrough && IndonesiaThrough == other.IndonesiaThrough && Holidays.SequenceEqual(other.Holidays);

    private static HolidayData LoadBuiltIn()
    {
        using var stream = typeof(HolidayData).Assembly.GetManifestResourceStream("MochiDock.Core.holidays.json")
            ?? throw new InvalidOperationException("The built-in holiday list is missing.");
        using var reader = new StreamReader(stream);
        return TryParse(reader.ReadToEnd(), out var data, out var error) ? data! : throw new InvalidOperationException("Built-in holiday list: " + error);
    }

    /// <summary>Reads and checks a holiday file. One bad entry rejects the whole file, so the list in use is never half right.</summary>
    public static bool TryParse(string? json, out HolidayData? data, out string error)
    {
        data = null;
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaxBytes) { error = "empty or too large"; return false; }
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("schema").GetInt32() != Schema) { error = "made for another version of MochiDock"; return false; }
            var updated = Day(root.GetProperty("updated").GetString());
            var countries = root.GetProperty("countries");
            var all = new List<HolidayItem>();
            int japan = ReadCountry(countries.GetProperty("jp"), "jp", all);
            int indonesia = ReadCountry(countries.GetProperty("id"), "id", all);
            data = new HolidayData(updated, all, japan, indonesia);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            error = ex is FormatException ? ex.Message : "not a valid holiday file";
            return false;
        }
    }

    private static int ReadCountry(JsonElement country, string code, List<HolidayItem> all)
    {
        int through = country.GetProperty("through").GetInt32();
        if (through is < 2025 or > 2100) throw new FormatException($"{code}: unexpected last year {through}");
        var perYear = new Dictionary<int, int>();
        var previous = DateOnly.MinValue;
        foreach (var entry in country.GetProperty("holidays").EnumerateArray())
        {
            string text = entry.GetProperty("date").GetString() ?? "";
            var date = Day(text);
            if (date <= previous) throw new FormatException($"{code}: {text} is repeated or out of order");
            if (date.Year < 2025 || date.Year > through) throw new FormatException($"{code}: {text} is outside the listed years");
            previous = date;
            bool joint = entry.TryGetProperty("kind", out var kind) && kind.GetString() switch
            {
                "joint" => true,
                "national" => false,
                _ => throw new FormatException($"{code}: {text} has an unknown kind"),
            };
            all.Add(new HolidayItem(text, Name(entry, "local", text), Name(entry, "en", text), code, joint));
            if (!joint) perYear[date.Year] = perYear.GetValueOrDefault(date.Year) + 1;
        }
        // Both countries have 16 to 19 a year; a much shorter or longer year means a broken file.
        for (int year = 2025; year <= through; year++)
            if (perYear.GetValueOrDefault(year) is < 12 or > 30) throw new FormatException($"{code}: {year} is not complete");
        return through;
    }

    private static DateOnly Day(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : throw new FormatException($"'{text}' is not a date");

    private static string Name(JsonElement entry, string property, string date)
    {
        string name = entry.GetProperty(property).GetString()?.Trim() ?? "";
        return name.Length is > 0 and <= 80 && !name.Any(char.IsControl) ? name : throw new FormatException($"{date} has no usable name");
    }
}
