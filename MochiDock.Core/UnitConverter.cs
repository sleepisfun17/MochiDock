using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>Everyday units for the command box: "5 miles in km", "70 f to c", "5 ft 11 in". Without a second unit the usual counterpart is taken.</summary>
public static partial class UnitConverter
{
    private enum Kind { Length, Weight, Volume, Speed, Area, Temperature }

    /// <param name="Factor">How many of the kind's base unit (m, g, l, m/s, m²) one of it is; not used for temperatures.</param>
    private sealed record Unit(string Symbol, Kind Kind, double Factor, string Usual, params string[] Names);

    private static readonly Unit[] Units =
    [
        new("mm", Kind.Length, 0.001, "in", "millimeter", "millimetre"), new("cm", Kind.Length, 0.01, "in", "centimeter", "centimetre", "senti"),
        new("m", Kind.Length, 1, "ft", "meter", "metre"), new("km", Kind.Length, 1000, "mi", "kilometer", "kilometre", "kilo meter"),
        new("in", Kind.Length, 0.0254, "cm", "inch", "inches", "inci", "\"", "″"), new("ft", Kind.Length, 0.3048, "m", "foot", "feet", "kaki", "'", "′"),
        new("yd", Kind.Length, 0.9144, "m", "yard"), new("mi", Kind.Length, 1609.344, "km", "mile", "mil"),
        new("mg", Kind.Weight, 0.001, "g", "milligram"), new("g", Kind.Weight, 1, "oz", "gr", "gram"), new("kg", Kind.Weight, 1000, "lb", "kilo", "kilogram"),
        new("t", Kind.Weight, 1_000_000, "lb", "tonne", "ton"), new("oz", Kind.Weight, 28.349523125, "g", "ounce"), new("lb", Kind.Weight, 453.59237, "kg", "lbs", "pound"),
        new("ml", Kind.Volume, 0.001, "fl oz", "milliliter", "millilitre", "cc"), new("l", Kind.Volume, 1, "gal", "liter", "litre"),
        new("tsp", Kind.Volume, 0.00492892159375, "ml", "teaspoon"), new("tbsp", Kind.Volume, 0.01478676478125, "ml", "tablespoon"),
        new("fl oz", Kind.Volume, 0.0295735295625, "ml", "floz", "fluid ounce"), new("cup", Kind.Volume, 0.2365882365, "ml"),
        new("pint", Kind.Volume, 0.473176473, "l", "pt"), new("gal", Kind.Volume, 3.785411784, "l", "gallon", "galon"),
        new("km/h", Kind.Speed, 1 / 3.6, "mph", "kmh", "kph", "km/jam"), new("mph", Kind.Speed, 0.44704, "km/h", "mi/h"),
        new("m/s", Kind.Speed, 1, "km/h", "mps"), new("knots", Kind.Speed, 1852 / 3600.0, "km/h", "knot", "kn", "kt"),
        new("m²", Kind.Area, 1, "sq ft", "m2", "sqm", "square meter", "square metre", "meter persegi"), new("km²", Kind.Area, 1_000_000, "sq mi", "km2"),
        new("ha", Kind.Area, 10_000, "acres", "hectare", "hektar"), new("acres", Kind.Area, 4046.8564224, "ha", "acre"),
        new("sq ft", Kind.Area, 0.09290304, "m²", "sqft", "ft2", "square foot", "square feet"), new("sq mi", Kind.Area, 2589988.110336, "km²", "square mile"),
        new("°C", Kind.Temperature, 0, "°F", "c", "celsius", "degrees c"), new("°F", Kind.Temperature, 0, "°C", "f", "fahrenheit", "degrees f"),
        new("K", Kind.Temperature, 0, "°C", "kelvin"),
    ];

    private static readonly Dictionary<string, Unit> ByName = Units.SelectMany(u => u.Names.Append(u.Symbol)
        .SelectMany(n => n.Length > 2 ? new[] { n, n + "s" } : [n]).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => (Name: n, Unit: u)))
        .ToDictionary(x => x.Name, x => x.Unit, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?<n>[-−]?\d[\d.,]*)\s*(?<from>\D.*?)\s*(?:(?:\s(?:to|in|into|ke|dalam)|=)\s*(?<to>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Amount();
    [GeneratedRegex(@"^(?<ft>\d+)\s*(?:ft|feet|foot|'|′)\s*(?<in>\d+(?:[.,]\d+)?)\s*(?:in|inch|inches|""|″)?(?:\s+(?:to|in|into|ke|dalam)\s+(?<to>\S.*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FeetAndInches();

    /// <summary>"5 mi = 8.05 km" and the plain number to copy; <c>Asked</c> when the text names both units. Null when it is not a conversion.</summary>
    public static (string Text, string Copy, bool Asked)? Convert(string? text)
    {
        string input = (text ?? "").Trim();
        if (input.Length is 0 or > 80) return null;
        if (FeetAndInches().Match(input) is { Success: true } tall && FxConverter.Number(tall.Groups["in"].Value) is { } inches && inches < 12
            && double.TryParse(tall.Groups["ft"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out double feet))
        {
            var target = tall.Groups["to"].Success ? Find(tall.Groups["to"].Value) : ByName["cm"];
            return target is { Kind: Kind.Length } ? Result($"{Show(feet)} ft {Show((double)inches)} in", (feet * 12 + (double)inches) * 0.0254, target, true) : null;
        }

        var match = Amount().Match(input);
        if (!match.Success || Find(match.Groups["from"].Value) is not { } from) return null;
        bool asked = match.Groups["to"].Success;
        if ((asked ? Find(match.Groups["to"].Value) : ByName[from.Usual]) is not { } to || to.Kind != from.Kind || to == from) return null;
        string digits = match.Groups["n"].Value;
        bool negative = digits[0] is '-' or '−';
        if (FxConverter.Number(negative ? digits[1..] : digits) is not { } number || negative && from.Kind != Kind.Temperature) return null;
        double value = (double)(negative ? -number : number);
        if (from.Kind != Kind.Temperature) return Result($"{Show(value)} {from.Symbol}", value * from.Factor, to, asked);

        double celsius = from.Symbol switch { "°C" => value, "°F" => (value - 32) / 1.8, _ => value - 273.15 };
        if (celsius < -273.15) return null;
        double there = to.Symbol switch { "°C" => celsius, "°F" => celsius * 1.8 + 32, _ => celsius + 273.15 };
        there = Math.Round(there, 1);
        return ($"{Show(value)} {from.Symbol} = {Show(there)} {to.Symbol}", Plain(there), asked);
    }

    private static (string, string, bool)? Result(string from, double inBase, Unit to, bool asked)
    {
        double value = Round(inBase / to.Factor);
        string text = $"{from} = {Show(value)} {to.Symbol}";
        // A height is easier to know in feet and inches.
        double inches = Math.Round(inBase / 0.0254);
        if (to.Symbol == "ft" && inches is >= 12 and < 120 && inches % 12 != 0) text += $" ({Math.Floor(inches / 12)} ft {inches % 12} in)";
        return (text, Plain(value), asked);
    }

    private static Unit? Find(string name) => ByName.GetValueOrDefault(name.Trim().TrimEnd('.'));

    // Two decimals, or three significant digits for a small number.
    private static double Round(double value)
    {
        if (value == 0 || Math.Abs(value) >= 1) return Math.Round(value, 2);
        int digits = Math.Min(15, 2 - (int)Math.Floor(Math.Log10(Math.Abs(value))));
        return Math.Round(value, digits);
    }

    private static string Show(double value) => value.ToString("#,##0.###############", CultureInfo.InvariantCulture).Replace('-', '−');
    private static string Plain(double value) => value.ToString("0.###############", CultureInfo.InvariantCulture);
}
