using System.Globalization;

namespace MochiDock.Core;

/// <summary>One thing the Today card's search can find. <paramref name="Series"/> groups the occurrences of a repeating event.</summary>
public sealed record AgendaSearchHit<T>(T Item, DateTime? At, string? Series = null);

/// <summary>The Today card's search: which tasks and events match, and in what order they are listed.</summary>
public static class AgendaSearch
{
    public const int MaxResults = 40, UpcomingPerSeries = 2, EarlierPerSeries = 1;

    /// <summary>True when every word of the query is in one of the fields, ignoring case and accents. An empty query matches nothing.</summary>
    public static bool Matches(string? query, params string?[] fields)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;
        return words.Length > 0 && words.All(word => fields.Any(field => field != null && compare.IndexOf(field, word, options) >= 0));
    }

    /// <summary>
    /// Today and later first, the nearest on top and those without a date before them, then earlier ones, the latest on top.
    /// A repeating event shows its next few and its last occurrence, not every one.
    /// </summary>
    public static IReadOnlyList<AgendaSearchHit<T>> Order<T>(IEnumerable<AgendaSearchHit<T>> hits, DateTime today)
    {
        var all = hits.ToList();
        IEnumerable<AgendaSearchHit<T>> Limit(IEnumerable<AgendaSearchHit<T>> sorted, int perSeries)
        {
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var hit in sorted)
            {
                if (hit.Series is { } series && (seen[series] = seen.GetValueOrDefault(series) + 1) > perSeries) continue;
                yield return hit;
            }
        }
        var later = Limit(all.Where(h => h.At is not { } at || at.Date >= today.Date).OrderBy(h => h.At ?? DateTime.MinValue), UpcomingPerSeries);
        var earlier = Limit(all.Where(h => h.At is { } at && at.Date < today.Date).OrderByDescending(h => h.At), EarlierPerSeries);
        return later.Concat(earlier).Take(MaxResults).ToList();
    }
}
