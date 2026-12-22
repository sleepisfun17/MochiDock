namespace MochiDock.Core;

/// <summary>
/// Microphone mute for the shortcut, the Controls tab and the capsule icon. Windows can have two default microphones (one for
/// calls, one for everything else); both are muted together.
/// </summary>
public static class MicMute
{
    public const string DefaultHotkey = "Ctrl+Alt+M";

    /// <summary>Muted only when every default microphone is; null when there is none.</summary>
    public static bool? Combine(IReadOnlyCollection<bool> microphones) => microphones.Count == 0 ? null : microphones.All(m => m);

    public static string NoticeText(bool? muted) => muted switch
    {
        true => "Microphone muted",
        false => "Microphone on",
        null => "No microphone found",
    };
}
