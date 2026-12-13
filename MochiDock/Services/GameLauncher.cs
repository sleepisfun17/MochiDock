using System.Diagnostics;
using System.IO;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>Starts a game the user added. It goes through Explorer, so shortcuts work and the game never inherits MochiDock's elevation.</summary>
public static class GameLauncher
{
    /// <summary>"" when started, otherwise a message for the user.</summary>
    public static string Launch(string path)
    {
        if (!GameShortcuts.IsLaunchable(path) || !File.Exists(path)) return "That game's file is no longer there. Add it again in Settings.";
        try
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            var quoted = "\"" + path + "\"";
            if (DeElevatedProcessLauncher.IsElevated()) { using var _ = DeElevatedProcessLauncher.LaunchDeElevated(explorer, quoted); }
            else { using var _ = Process.Start(new ProcessStartInfo(explorer, quoted) { UseShellExecute = false }); }
            return "";
        }
        catch (Exception ex) { AppLog.Warn("Games", ex); return "Could not start the game: " + ex.Message; }
    }
}
