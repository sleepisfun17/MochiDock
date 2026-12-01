namespace MochiDock.Core;

/// <summary>Formats the Stats header Games chip value and tooltip based on active game and pin state.</summary>
public static class GamesChipStatus
{
    public static (string Text, string ToolTip) Format(string? activeGameName, string? activeGameTitle, int currentFps, bool isPinned)
    {
        if (!string.IsNullOrWhiteSpace(activeGameName))
        {
            string title = !string.IsNullOrWhiteSpace(activeGameTitle) ? activeGameTitle.Trim() : activeGameName.Trim();
            return currentFps > 0
                ? ($"{currentFps} FPS", $"{title} · {currentFps} FPS")
                : ("Running", $"{title} · Running");
        }

        return isPinned
            ? ("Pinned", "Stats readout pinned to capsule · No game running")
            : ("Idle", "Waiting for a game · FPS mode starts automatically");
    }
}
