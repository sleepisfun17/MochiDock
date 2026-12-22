using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>
/// Reads "5000 yen" in the FX card and says what it is worth in the other currencies shown there. It only uses the rates that are
/// already loaded, so the result is a market rate and approximate.
/// </summary>
public static partial class FxConverter
{
    private const decimal Largest = 1_000_000_000_000_000m;

    // Words and symbols besides the ISO codes. When several currencies share one, the one that is shown wins, then the first.
    private static readonly Dictionary<string, string[]> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["$"] = ["USD", "SGD", "AUD", "CAD", "NZD", "HKD", "TWD", "MXN"], ["us$"] = ["USD"], ["buck"] = ["USD"],
        ["dollar"] = ["USD", "SGD", "AUD", "CAD", "NZD", "HKD", "TWD"], ["dolar"] = ["USD", "SGD", "AUD", "CAD", "NZD", "HKD", "TWD"],
        ["€"] = ["EUR"], ["euro"] = ["EUR"], ["£"] = ["GBP"], ["pound"] = ["GBP"], ["sterling"] = ["GBP"],
        ["¥"] = ["JPY", "CNY"], ["円"] = ["JPY"], ["yen"] = ["JPY"], ["元"] = ["CNY"], ["yuan"] = ["CNY"], ["rmb"] = ["CNY"], ["renminbi"] = ["CNY"],
        ["₩"] = ["KRW"], ["won"] = ["KRW"], ["rp"] = ["IDR"], ["rupiah"] = ["IDR"], ["s$"] = ["SGD"], ["rm"] = ["MYR"], ["ringgit"] = ["MYR"],
        ["฿"] = ["THB"], ["baht"] = ["THB"], ["₱"] = ["PHP"], ["peso"] = ["PHP", "MXN"], ["₫"] = ["VND"], ["dong"] = ["VND"],
        ["₹"] = ["INR"], ["rs"] = ["INR"], ["rupee"] = ["INR"], ["a$"] = ["AUD"], ["nz$"] = ["NZD"], ["c$"] = ["CAD"], ["ca$"] = ["CAD"],
        ["fr"] = ["CHF"], ["franc"] = ["CHF"], ["hk$"] = ["HKD"], ["nt$"] = ["TWD"], ["sr"] = ["SAR"], ["riyal"] = ["SAR"],
        ["dh"] = ["AED"], ["dirham"] = ["AED"], ["₺"] = ["TRY"], ["lira"] = ["TRY"], ["r$"] = ["BRL"], ["real"] = ["BRL"], ["reais"] = ["BRL"],
        ["mex$"] = ["MXN"], ["mx$"] = ["MXN"], ["r"] = ["ZAR"], ["rand"] = ["ZAR"],
    };

    private static readonly Dictionary<string, decimal> Scales = new(StringComparer.OrdinalIgnoreCase)
    {
        ["k"] = 1_000, ["thousand"] = 1_000, ["rb"] = 1_000, ["ribu"] = 1_000,
        ["m"] = 1_000_000, ["mio"] = 1_000_000, ["million"] = 1_000_000, ["jt"] = 1_000_000, ["juta"] = 1_000_000,
        ["billion"] = 1_000_000_000, ["miliar"] = 1_000_000_000,
    };

    [GeneratedRegex(@"^(?<before>[^\d.,]*?)\s*(?<number>\d(?:[\d.,\s]*[\d.,])?)\s*(?<scale>(?:k|thousand|rb|ribu|mio|million|m|jt|juta|billion|miliar)(?![a-z$]))?\s*(?<after>.*?)(?:(?<=[\s\d])(?:to|in|into|ke|=)\s+(?<target>\S.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Amount();
    [GeneratedRegex(@"^[1-9]\d{0,2}([.,])\d{3}(\1\d{3})*$", RegexOptions.CultureInvariant)]
    private static partial Regex Grouped();

    /// <summary>
    /// "¥5,000 = Rp 525,000 · $32.10", or what is wrong with the text. A number without a currency is in <paramref name="usual"/>.
    /// <paramref name="rates"/> holds the loaded pairs, such as USD/JPY.
    /// </summary>
    public static (string? Result, string? Problem) Convert(string? text, IReadOnlyDictionary<string, decimal> rates, string usual)
    {
        const string example = "Type an amount, such as 5000 yen";
        var links = Links(rates);
        if (links.Count == 0) return (null, "Wait for the rates to load");
        var match = Amount().Match((text ?? "").Trim());
        if (!match.Success || Number(match.Groups["number"].Value) is not { } amount) return (null, example);
        if (match.Groups["scale"].Success) amount *= Scales[match.Groups["scale"].Value];
        if (amount is <= 0 or >= Largest) return (null, example);

        string before = match.Groups["before"].Value.Trim(), after = match.Groups["after"].Value.Trim();
        if (before.Length > 0 && after.Length > 0) return (null, example);
        string word = before + after;
        string? from = word.Length == 0 ? usual : Currency(word, links.Keys);
        if (from == null) return (null, $"“{word}” is not a currency this card knows");
        string? to = null;
        if (match.Groups["target"].Success && (to = Currency(match.Groups["target"].Value.Trim(), links.Keys)) == null)
            return (null, $"“{match.Groups["target"].Value.Trim()}” is not a currency this card knows");
        foreach (string? code in new[] { from, to })
            if (code != null && !links.ContainsKey(code)) return (null, $"No {code} rate here. Add a {code} pair in Settings");

        var worth = Worth(amount, from, links);
        if (to == from) return (null, "Those are the same currency");
        if (to != null) worth = worth.Where(w => w.Code == to).ToList();
        if (worth.Count == 0) return (null, $"The pairs here do not connect {from} and {to}");
        return ($"{Money(amount, from)} = {string.Join(" · ", worth.Select(w => Money(w.Value, w.Code)))}", null);
    }

    /// <summary>Whether the text is an amount with a currency ("5000 yen", "$20", "5000 to usd"), so not a plain number or something else with one in it.</summary>
    public static bool NamesCurrency(string? text)
    {
        var match = Amount().Match((text ?? "").Trim());
        if (!match.Success) return false;
        string before = match.Groups["before"].Value.Trim(), after = match.Groups["after"].Value.Trim(), target = match.Groups["target"].Value.Trim();
        if (before.Length > 0 && after.Length > 0) return false;
        string word = before + after;
        return word.Length > 0 ? Currency(word, []) != null : target.Length > 0 && Currency(target, []) != null;
    }

    // The nearest pairs first, so a currency that is shown directly against this one uses that rate.
    private static List<(string Code, decimal Value)> Worth(decimal amount, string from, Dictionary<string, List<(string Code, decimal Rate)>> links)
    {
        var found = new List<(string Code, decimal Value)> { (from, amount) };
        for (int i = 0; i < found.Count; i++)
            foreach (var (code, rate) in links[found[i].Code])
                if (!found.Exists(f => f.Code == code)) found.Add((code, found[i].Value * rate));
        found.RemoveAt(0);
        return found;
    }

    private static Dictionary<string, List<(string Code, decimal Rate)>> Links(IReadOnlyDictionary<string, decimal> rates)
    {
        var links = new Dictionary<string, List<(string, decimal)>>();
        foreach (var (pair, rate) in rates)
        {
            if (rate <= 0 || !FxPairPolicy.TryParse(pair, out string b, out string q)) continue;
            if (!links.TryGetValue(b, out var fromBase)) links[b] = fromBase = [];
            if (!links.TryGetValue(q, out var fromQuote)) links[q] = fromQuote = [];
            fromBase.Add((q, rate));
            fromQuote.Add((b, 1 / rate));
        }
        return links;
    }

    private static string? Currency(string word, IEnumerable<string> shown)
    {
        if (FxPairPolicy.Find(word) is { } known) return known.Code;
        if (!Words.TryGetValue(word, out var codes) && !(word.EndsWith('s') && Words.TryGetValue(word[..^1], out codes))) return null;
        return codes.FirstOrDefault(shown.Contains) ?? codes[0];
    }

    // "16.500" and "16,500" are both 16500; "12,5" is 12.5; "1.234,56" and "1,234.56" are the same.
    internal static decimal? Number(string text)
    {
        string number = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        int point = number.LastIndexOf('.'), comma = number.LastIndexOf(',');
        if (Grouped().IsMatch(number)) number = number.Replace(".", "").Replace(",", "");
        else if (point >= 0 && comma >= 0) number = point > comma ? number.Replace(",", "") : number.Replace(".", "").Replace(',', '.');
        else number = number.Replace(',', '.');
        return decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) ? value : null;
    }

    private static string Money(decimal value, string code)
    {
        var currency = FxPairPolicy.Find(code)!;
        decimal cents = decimal.Round(value, 2);
        string format = value < 0.01m ? "0.######" : cents < 1 ? "0.00##" : currency.Decimals == 0 && value >= 1000 || cents % 1 == 0 ? "N0" : "N2";
        return currency.Symbol + (char.IsLetter(currency.Symbol[^1]) ? " " : "") + value.ToString(format, CultureInfo.InvariantCulture);
    }
}
