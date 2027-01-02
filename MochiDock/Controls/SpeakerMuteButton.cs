using System.Windows.Automation;
using System.Windows.Controls;

namespace MochiDock.Controls;

/// <summary>The look of a button that mutes the speakers: a crossed-out red speaker while they are muted, as in the App volume list.</summary>
internal static class SpeakerMuteButton
{
    public static void Show(Button button, bool muted)
    {
        ((ContentControl)button.Content).Content = button.FindResource(muted ? "NavSpeakerMuted" : "NavSpeaker");
        string action = muted ? "Unmute the speakers" : "Mute the speakers";
        button.ToolTip = action;
        AutomationProperties.SetName(button, action);
    }
}
