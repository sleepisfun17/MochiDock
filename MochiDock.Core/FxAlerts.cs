using System.Globalization;
using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>"Tell me when this pair reaches a rate." One per pair; it goes away once it was told.</summary>
public sealed class FxAlert
{
    public string Pair { get; set; } = "";
    public decimal Target { get; set; }
    /// <summary>Waits for the rate to rise to the target; otherwise for it to fall to it.</summary>
    public bool Above { get; set; }
    /// <summary>The rate that reached the target, while the notice waits for a moment it can be shown.</summary>
    public decimal? ReachedAt { get; set; }
}

public static partial class FxAlerts
{
    // A target this many times away from the rate is a typing mistake, or the other meaning of a point or comma.
    private const decimal FarAway = 5;

    [GeneratedRegex(@"^\d{1,3}([.,]\d{3})+$", RegexOptions.CultureInvariant)]
    private static partial Regex Grouped();

    /// <summary>
    /// Makes an alert from what was typed. The rate now decides whether it waits for a rise or a fall, and what "16.500" means
    /// (16,500 for USD/IDR). Returns a message instead when it cannot be used.
    /// </summary>
    public static (FxAlert? Alert, string? Problem) Create(string pair, string? text, decimal? rate)
    {
        if (rate is not > 0) return (null, "Wait for the rate to load");
        if (ReadTarget(text, rate.Value) is not { } target) return (null, "Type a rate, such as " + FxPairPolicy.Format(rate.Value, pair));
        if (target > rate.Value * FarAway || target < rate.Value / FarAway) return (null, "That is far from the rate now, " + FxPairPolicy.Format(rate.Value, pair));
        if (target == rate.Value) return (null, "That is the rate now");
        return (new FxAlert { Pair = pair, Target = target, Above = target > rate.Value }, null);
    }

    private static decimal? ReadTarget(string? text, decimal rate)
    {
        string number = (text ?? "").Replace(" ", "").Replace("\u00A0", "");
        var meanings = new List<string>();
        int point = number.LastIndexOf('.'), comma = number.LastIndexOf(',');
        if (Grouped().IsMatch(number)) meanings.Add(number.Replace(".", "").Replace(",", ""));
        if (point >= 0 && comma >= 0) meanings.Add(point > comma ? number.Replace(",", "") : number.Replace(".", "").Replace(',', '.'));
        else meanings.Add(number.Replace(',', '.'));
        return meanings
            .Select(m => decimal.TryParse(m, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) && value > 0 && value < 1_000_000_000m ? value : (decimal?)null)
            .Where(v => v != null)
            .OrderBy(v => v > rate ? v / rate : rate / v)
            .FirstOrDefault();
    }

    public static bool IsReached(FxAlert alert, decimal rate) => alert.Above ? rate >= alert.Target : rate <= alert.Target;

    /// <summary>"JPY/IDR rose to 110.42 · your target was 110".</summary>
    public static string NoticeText(FxAlert alert) =>
        $"{alert.Pair} {(alert.Above ? "rose" : "fell")} to {FxPairPolicy.Format(alert.ReachedAt ?? alert.Target, alert.Pair)} · your target was {Plain(alert.Target)}";

    /// <summary>The target as typed: no zeros added.</summary>
    public static string Plain(decimal target) => target.ToString("#,0.######", CultureInfo.InvariantCulture);

    /// <summary>Usable alerts for the pairs shown, one per pair (settings may be old or edited by hand).</summary>
    public static List<FxAlert> Clean(IEnumerable<FxAlert>? alerts, IEnumerable<string> pairs) =>
        (alerts ?? []).Where(a => a is { Target: > 0 } && pairs.Contains(a.Pair)).GroupBy(a => a.Pair).Select(g => g.Last()).ToList();
}
