using System.Text.Json;
using MochiDock.Core;
using MochiDock.Models;

public class ReleaseHighlightsTests
{
    private const string SampleChangelog = """
        # Changelog

        ## [0.5.17-beta]

        ### Added

        - **Pengu Mascot & Penguin Theme**: added **Pengu** (`PenguinMochi`) as a selectable mascot across the dock, Mascot gallery, and Desktop Companion.
        - **Clear Cached Media Button (`×`)**: added a compact `×` button beside the Media card track title to clear stale cached media.
        - **Configurable Download Folder**: added a folder picker and Reset control in **Downloads** (`DownloadDirectory`).

        ### Changed

        - **Retired Legacy Keyed FX Provider**: removed the unused legacy keyed FX provider.

        ### Fixed

        - **Downloads "Show file" Selection**: fixed **Show file** to highlight the downloaded file directly.

        ## [0.5.16-beta]

        ### Added

        - **Older Feature**: should not be included when parsing 0.5.17-beta.
        """;

    [Fact]
    public void ParseFromChangelogExtractsSectionStripsMarkdownAndCapsItems()
    {
        var items = ReleaseHighlights.ParseFromChangelog(SampleChangelog, "v0.5.17-beta", maxItems: 4);

        Assert.Equal(4, items.Count);
        Assert.Equal("Added", items[0].Category);
        Assert.Equal("Pengu Mascot & Penguin Theme", items[0].Title);
        Assert.DoesNotContain("**", items[0].Summary);
        Assert.DoesNotContain("`", items[0].Summary);
        Assert.Contains("PenguinMochi", items[0].Summary);

        Assert.Equal("Changed", items[3].Category);
        Assert.Equal("Retired Legacy Keyed FX Provider", items[3].Title);
        Assert.DoesNotContain(items, i => i.Title == "Older Feature");
    }

    [Fact]
    public void ParseFromChangelogReturnsEmptyWhenVersionMissing()
    {
        Assert.Empty(ReleaseHighlights.ParseFromChangelog(SampleChangelog, "9.9.9-beta"));
        Assert.Empty(ReleaseHighlights.ParseFromChangelog("", "0.5.17-beta"));
    }

    [Fact]
    public void ParseFromReleaseBodyStopsBeforeFooter()
    {
        const string body = """
            ### Added

            - **Pengu Mascot**: added **Pengu** (`PenguinMochi`).
            - **Media Clear**: added a `×` button on the Media card.

            **Updating:** if MochiDock was installed with the setup, **Update now** installs this release.

            **Unsigned beta.** Windows SmartScreen may warn on first run.
            - **Should not parse**: footer item.
            """;

        var items = ReleaseHighlights.ParseFromReleaseBody(body, maxItems: 3);

        Assert.Equal(2, items.Count);
        Assert.Equal("Pengu Mascot", items[0].Title);
        Assert.Equal("Media Clear", items[1].Title);
        Assert.Equal("Includes: Pengu Mascot · Media Clear", ReleaseHighlights.FormatInlineSummary(items));
    }

    [Fact]
    public void WhatsNewPolicySkipsFreshInstallsAndShowsOnUpgrades()
    {
        Assert.False(WhatsNewPolicy.ShouldShow("0.5.17-beta", "", onboardingDismissed: false));
        Assert.False(WhatsNewPolicy.ShouldShow("0.5.17-beta", "0.5.16-beta", onboardingDismissed: false));

        Assert.True(WhatsNewPolicy.ShouldShow("0.5.17-beta", "", onboardingDismissed: true));
        Assert.True(WhatsNewPolicy.ShouldShow("0.5.17-beta", "0.5.16-beta", onboardingDismissed: true));

        Assert.False(WhatsNewPolicy.ShouldShow("0.5.17-beta", "0.5.17-beta", onboardingDismissed: true));
        Assert.False(WhatsNewPolicy.ShouldShow("0.5.16-beta", "0.5.17-beta", onboardingDismissed: true));
    }

    [Fact]
    public void UpdateFeedNewestAttachesParsedHighlights()
    {
        string json = """
            [
              {
                "tag_name": "v0.5.18-beta",
                "draft": false,
                "prerelease": true,
                "html_url": "https://github.com/sleepisfun17/MochiDock/releases/tag/v0.5.18-beta",
                "body": "### Added\n\n- **In-App What's New**: shows release highlights after upgrading.\n- **Send Button Alignment**: matches the reply box height.\n\n**Updating:** click Update."
              }
            ]
            """;

        var offer = UpdateFeed.Newest(json, "0.5.17-beta");

        Assert.NotNull(offer);
        Assert.NotNull(offer!.Highlights);
        Assert.Equal(2, offer.Highlights!.Count);
        Assert.Equal("In-App What's New", offer.Highlights[0].Title);
        Assert.Equal("Send Button Alignment", offer.Highlights[1].Title);
    }

    [Fact]
    public void LastSeenVersionPersistsAndIsLocalOnly()
    {
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(new AppSettings { LastSeenVersion = "0.5.17-beta" }))!;
        Assert.Equal("0.5.17-beta", back.LastSeenVersion);

        var old = JsonSerializer.Deserialize<AppSettings>("{}")!;
        old.Normalize();
        Assert.Equal("", old.LastSeenVersion);
        Assert.Contains("LastSeenVersion", SettingsTransfer.LocalOnlyKeys);
    }
}
