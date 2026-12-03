using MochiDock.Core;

public class MediaDismissPolicyTests
{
    [Fact]
    public void IdlePlaceholderIsNotClearable()
    {
        Assert.False(MediaDismissPolicy.HasClearableMedia("Mochi Dock", "", "", isPlaying: false));
        Assert.False(MediaDismissPolicy.HasClearableMedia(" mochi dock ", null, null, isPlaying: false));
        Assert.False(MediaDismissPolicy.HasClearableMedia("", "", "", isPlaying: false));
    }

    [Fact]
    public void PausedCachedTrackAndActiveTrackAreClearable()
    {
        Assert.True(MediaDismissPolicy.HasClearableMedia("Lo-fi Beats", "chrome.exe", "YouTube (Chrome)", isPlaying: false));
        Assert.True(MediaDismissPolicy.HasClearableMedia("Mochi Dock", "spotify.exe", "Spotify", isPlaying: true));
        Assert.True(MediaDismissPolicy.HasClearableMedia("Video Title", "", "", isPlaying: false));
    }

    [Fact]
    public void SamePausedTrackIsSuppressed()
    {
        var key = MediaDismissPolicy.KeyOf("chrome.exe", "Cool Video", "Channel", "");
        var incoming = MediaDismissPolicy.KeyOf("CHROME.EXE", " cool video ", "channel", null);

        Assert.Equal(MediaDismissDecision.Suppress,
            MediaDismissPolicy.Evaluate(key, dismissedWhilePlaying: false, incoming, isPlaying: false));
    }

    [Fact]
    public void SameTrackResumingPlaybackIsAllowed()
    {
        var key = MediaDismissPolicy.KeyOf("chrome.exe", "Cool Video", "Channel", "");
        Assert.Equal(MediaDismissDecision.Allow,
            MediaDismissPolicy.Evaluate(key, dismissedWhilePlaying: false, key, isPlaying: true));
    }

    [Fact]
    public void DifferentTrackOrSessionIsAllowedImmediately()
    {
        var dismissed = MediaDismissPolicy.KeyOf("chrome.exe", "Video 1", "Channel A", "");
        var nextVideo = MediaDismissPolicy.KeyOf("chrome.exe", "Video 2", "Channel A", "");
        var otherApp = MediaDismissPolicy.KeyOf("spotify.exe", "Video 1", "Channel A", "");

        Assert.Equal(MediaDismissDecision.Allow,
            MediaDismissPolicy.Evaluate(dismissed, dismissedWhilePlaying: true, nextVideo, isPlaying: false));
        Assert.Equal(MediaDismissDecision.Allow,
            MediaDismissPolicy.Evaluate(dismissed, dismissedWhilePlaying: false, otherApp, isPlaying: false));
    }

    [Fact]
    public void DismissedWhilePlayingSuppressesUntilSettledOrResumed()
    {
        var key = MediaDismissPolicy.KeyOf("chrome.exe", "Live Stream", "Streamer", "");

        // Still settling from best-effort pause
        Assert.Equal(MediaDismissDecision.Suppress,
            MediaDismissPolicy.Evaluate(key, dismissedWhilePlaying: true, key, isPlaying: true));

        // Settled into paused
        Assert.Equal(MediaDismissDecision.Suppress,
            MediaDismissPolicy.Evaluate(key, dismissedWhilePlaying: false, key, isPlaying: false));

        // User explicitly resumed
        Assert.Equal(MediaDismissDecision.Allow,
            MediaDismissPolicy.Evaluate(key, dismissedWhilePlaying: false, key, isPlaying: true));
    }
}
