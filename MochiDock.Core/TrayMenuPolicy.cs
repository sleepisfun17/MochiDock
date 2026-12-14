using System.Collections.Generic;

namespace MochiDock.Core;

/// <summary>Canonical main-level item order for the tray context menu and tab-hide rules for the dock header menu.</summary>
public static class TrayMenuPolicy
{
    public static IReadOnlyList<string> GetMainMenuHeaders(bool hasUpdate, bool showGamesTab, string whatsAppHeader)
    {
        var items = new List<string>();
        if (hasUpdate) items.Add("Update");
        items.Add("Show dock");
        items.Add("Media");
        items.Add("Stats");
        if (showGamesTab) items.Add("Games");
        items.Add(whatsAppHeader);
        items.Add("Snooze notifications");
        items.Add("Privacy screen");
        items.Add("Pin dock open");
        items.Add("Reset dock to top center");
        items.Add("Dock");
        items.Add("Alerts");
        items.Add("Privacy");
        items.Add("Display");
        items.Add("Settings…");
        items.Add("Taskbar settings…");
        items.Add("Start with Windows");
        items.Add("Files");
        items.Add("Exit");
        return items;
    }

    public static bool CanHideHeaderTab(HeaderTabId id) => id != HeaderTabId.Prayer;
}
