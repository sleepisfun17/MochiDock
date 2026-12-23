namespace MochiDock.Core;

/// <summary>Pure opt-in, payload-size, and privacy-format policy for clipboard history collection.</summary>
public static class ClipboardPolicy
{
    public const int MaxTextLength = 32_768;
    public const int MaxHistoryItems = 30;
    public const string DefaultPickerHotkey = "Ctrl+Alt+V";
    /// <summary>Images are kept in memory only, so few of them, and not very large ones.</summary>
    public const int MaxImages = 10, MaxImagePixels = 50_000_000, MaxImageBytes = 40_000_000, MaxTotalImageBytes = 120_000_000;
    public const string ExcludeFromMonitorProcessingFormat = "ExcludeClipboardContentFromMonitorProcessing";
    public const string CanIncludeInClipboardHistoryFormat = "CanIncludeInClipboardHistory";

    public static bool ShouldCapture(
        bool enabled,
        string? text,
        bool excludedByMonitorFormat = false,
        bool disallowedInHistory = false)
    {
        if (!enabled || excludedByMonitorFormat || disallowedInHistory)
            return false;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        return text.Length <= MaxTextLength;
    }

    /// <summary>
    /// True when a copy repeats the last one and is still listed, so there is nothing to add. After its entry was deleted or cleared,
    /// copying the same text again adds it again.
    /// </summary>
    public static bool IsListedRepeat(string text, string lastCopied, IEnumerable<string> history) =>
        text.Equals(lastCopied, StringComparison.Ordinal) && history.Contains(text, StringComparer.Ordinal);

    public static bool IsUsableImage(int width, int height) => width >= 2 && height >= 2 && (long)width * height <= MaxImagePixels;

    /// <summary>
    /// The image to drop next, as an index in the newest-first history: the oldest unpinned one while there are more than
    /// <see cref="MaxImages"/> or they take too much memory. -1 when nothing has to go or every image is pinned.
    /// </summary>
    public static int ImageToRemove(IReadOnlyList<(int ImageBytes, bool IsPinned)> items)
    {
        if (items.Count(x => x.ImageBytes > 0) <= MaxImages && items.Sum(x => (long)x.ImageBytes) <= MaxTotalImageBytes) return -1;
        for (int i = items.Count - 1; i >= 0; i--)
            if (items[i].ImageBytes > 0 && !items[i].IsPinned) return i;
        return -1;
    }

    /// <summary>Rows of the paste picker that have a number key, and how many of them the newest copies get at least.</summary>
    public const int NumberedRows = 9, NewestRows = 5;

    public const int MaxNameLength = 40;
    /// <summary>The name of a pinned item: one line, not too long, empty for none.</summary>
    public static string CleanName(string? name)
    {
        string text = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > MaxNameLength ? text[..MaxNameLength].TrimEnd() : text;
    }

    /// <summary>
    /// The order in the paste picker, as indexes in the history (pinned first there): the newest copies, then the pinned items, then the
    /// older copies. The last thing copied is what is wanted most, and the pinned items still get a number.
    /// </summary>
    public static IReadOnlyList<int> PickerOrder(IReadOnlyList<bool> pinnedFlags)
    {
        var all = Enumerable.Range(0, pinnedFlags.Count).ToList();
        var pinned = all.Where(i => pinnedFlags[i]).ToList();
        var copies = all.Where(i => !pinnedFlags[i]).ToList();
        int newest = Math.Max(NewestRows, NumberedRows - pinned.Count);
        return [.. copies.Take(newest), .. pinned, .. copies.Skip(newest)];
    }

    /// <summary>Parses a 4-byte little-endian DWORD from <c>CanIncludeInClipboardHistory</c>; 0 means disallowed.</summary>
    public static bool IsDisallowedInHistoryFlag(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && BitConverter.ToInt32(data[..4]) == 0;

    /// <summary>Returns the insertion index for a new unpinned copy so pinned items stay grouped at the top.</summary>
    public static int ComputeNewItemInsertIndex(IReadOnlyList<bool> pinnedFlags)
    {
        int pinnedCount = 0;
        for (int i = 0; i < pinnedFlags.Count; i++)
        {
            if (pinnedFlags[i]) pinnedCount++;
        }
        return pinnedCount;
    }

    /// <summary>Returns the target index when toggling an item's pin state, keeping pinned items grouped at the top.</summary>
    public static int ComputeTogglePinTargetIndex(IReadOnlyList<bool> pinnedFlags, int currentIndex)
    {
        if ((uint)currentIndex >= (uint)pinnedFlags.Count)
            return -1;

        int pinnedCount = ComputeNewItemInsertIndex(pinnedFlags);
        return pinnedFlags[currentIndex] ? pinnedCount - 1 : pinnedCount;
    }

    /// <summary>Computes the validated new index when reordering a pinned item relative to another pinned item.</summary>
    public static int ComputePinnedReorderIndex(
        IReadOnlyList<bool> pinnedFlags,
        int fromIndex,
        int targetIndex,
        bool insertAfter)
    {
        if ((uint)fromIndex >= (uint)pinnedFlags.Count || (uint)targetIndex >= (uint)pinnedFlags.Count)
            return -1;
        if (!pinnedFlags[fromIndex] || !pinnedFlags[targetIndex])
            return -1;

        int pinnedCount = ComputeNewItemInsertIndex(pinnedFlags);
        if (pinnedCount <= 1)
            return -1;

        int desired = insertAfter ? targetIndex + 1 : targetIndex;
        int newIndex = fromIndex < desired ? desired - 1 : desired;
        newIndex = Math.Clamp(newIndex, 0, pinnedCount - 1);
        return newIndex == fromIndex ? -1 : newIndex;
    }
}
