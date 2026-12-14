using MochiDock.Core;

namespace MochiDock.Tests;

public class TrayMenuPolicyTests
{
    [Fact]
    public void GetMainMenuHeaders_FollowsExpectedOrder()
    {
        var headers = TrayMenuPolicy.GetMainMenuHeaders(hasUpdate: false, showGamesTab: true, whatsAppHeader: "WhatsApp");

        Assert.Equal(new[]
        {
            "Show dock",
            "Media",
            "Stats",
            "Games",
            "WhatsApp",
            "Snooze notifications",
            "Privacy screen",
            "Pin dock open",
            "Reset dock to top center",
            "Dock",
            "Alerts",
            "Privacy",
            "Display",
            "Settings…",
            "Taskbar settings…",
            "Start with Windows",
            "Files",
            "Exit"
        }, headers);
    }

    [Fact]
    public void GetMainMenuHeaders_OmitsGamesWhenDisabledAndPrependsUpdateWhenAvailable()
    {
        var headers = TrayMenuPolicy.GetMainMenuHeaders(hasUpdate: true, showGamesTab: false, whatsAppHeader: "WhatsApp");

        Assert.Equal("Update", headers[0]);
        Assert.DoesNotContain("Games", headers);
    }

    [Fact]
    public void CanHideHeaderTab_ExcludesPrayer()
    {
        Assert.False(TrayMenuPolicy.CanHideHeaderTab(HeaderTabId.Prayer));
        Assert.True(TrayMenuPolicy.CanHideHeaderTab(HeaderTabId.Games));
        Assert.True(TrayMenuPolicy.CanHideHeaderTab(HeaderTabId.Weather));
    }
}
