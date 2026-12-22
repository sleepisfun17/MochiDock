namespace MochiDock.Core;

/// <summary>Which clipboard history items the Clipboard card lists.</summary>
public enum ClipboardFilterKind { All, Pinned, Links, Images }

/// <summary>
/// The Clipboard card's search box and kind filter. A search matches when every word of the query appears in the item,
/// ignoring case and line breaks, so "invoice march" finds "March invoice #42". An empty query matches everything.
/// </summary>
public static class ClipboardFilter
{
    public static readonly IReadOnlyList<(ClipboardFilterKind Kind, string Label)> Kinds =
        [(ClipboardFilterKind.All, "All"), (ClipboardFilterKind.Pinned, "Pinned"), (ClipboardFilterKind.Links, "Links"), (ClipboardFilterKind.Images, "Images")];

    public static bool Matches(string? text, bool isPinned, string? query, ClipboardFilterKind kind, bool isImage = false)
    {
        text ??= "";
        if (kind == ClipboardFilterKind.Pinned && !isPinned) return false;
        if (kind == ClipboardFilterKind.Links && !IsLink(text)) return false;
        if (kind == ClipboardFilterKind.Images && !isImage) return false;
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (string word in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (!text.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>True when the item is a single web address: http(s)://… or www.…, with no spaces or line breaks.</summary>
    public static bool IsLink(string? text)
    {
        string t = text?.Trim() ?? "";
        if (t.Length == 0 || t.Any(char.IsWhiteSpace)) return false;
        if (t.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) t = "https://" + t;
        return Uri.TryCreate(t, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.Host.Contains('.');
    }

    /// <summary>The empty-state caption: nothing copied yet, or nothing that matches the current search or filter.</summary>
    public static string EmptyText(int totalItems, string? query, ClipboardFilterKind kind) =>
        totalItems == 0 ? "Nothing copied yet"
        : !string.IsNullOrWhiteSpace(query) || kind != ClipboardFilterKind.All ? "No copied items match"
        : "";
}
