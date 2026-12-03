namespace MochiDock.Core;

public readonly record struct MediaDismissKey(string SessionIdentity, string Title, string Artist, string Album)
{
    public bool IsEmpty =>
        string.IsNullOrEmpty(SessionIdentity)
        && string.IsNullOrEmpty(Title)
        && string.IsNullOrEmpty(Artist)
        && string.IsNullOrEmpty(Album);
}

public enum MediaDismissDecision { Allow, Suppress }

/// <summary>
/// Pure rules for dismissing stale cached media (for example, a paused browser tab left in GSMTC after closing a video)
/// while waking back up as soon as a new track starts or playback resumes.
/// </summary>
public static class MediaDismissPolicy
{
    private const string IdleTitle = "Mochi Dock";

    public static MediaDismissKey KeyOf(string? sessionIdentity, string? title, string? artist, string? album) =>
        new(
            Normalize(sessionIdentity),
            Normalize(title),
            Normalize(artist),
            Normalize(album));

    public static bool HasClearableMedia(string? title, string? sessionIdentity, string? appSource, bool isPlaying)
    {
        if (isPlaying) return true;
        if (!string.IsNullOrWhiteSpace(sessionIdentity) || !string.IsNullOrWhiteSpace(appSource)) return true;
        if (string.IsNullOrWhiteSpace(title)) return false;
        return !string.Equals(title.Trim(), IdleTitle, StringComparison.OrdinalIgnoreCase);
    }

    public static MediaDismissDecision Evaluate(MediaDismissKey? dismissed, bool dismissedWhilePlaying, MediaDismissKey incoming, bool isPlaying)
    {
        if (dismissed is not { } d || d.IsEmpty || incoming.IsEmpty)
            return MediaDismissDecision.Allow;
        if (d != incoming)
            return MediaDismissDecision.Allow;
        if (!isPlaying)
            return MediaDismissDecision.Suppress;
        return dismissedWhilePlaying ? MediaDismissDecision.Suppress : MediaDismissDecision.Allow;
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();
}
