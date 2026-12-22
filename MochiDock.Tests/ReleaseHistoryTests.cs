using MochiDock.Core;

public class ReleaseHistoryTests
{
    private const string Sample = """
        # Changelog

        ## [Unreleased]

        - **Not yet:** not shown.

        ## [0.3.0] - 2026-12-22

        ### Added

        - **Timers:** buttons, and **+1 min** on every timer; see [the guide](docs/x.md).
        - **Notes**: a colon after the stars.

        ### Fixed

        - **Mic mute** in the Controls tab mutes both: calls and the rest.

        ## [0.2.0-beta]

        First public release.
        """;

    [Fact]
    public void EveryReleasedVersionIsReadWithItsDateAndFullText()
    {
        var all = ReleaseHistory.ParseChangelog(Sample);

        Assert.Equal(["0.3.0", "0.2.0-beta"], all.Select(r => r.Version));
        Assert.Equal(new DateOnly(2026, 12, 22), all[0].Date);
        Assert.Null(all[1].Date);
        Assert.Equal(new ReleaseChange("Added", "Timers", "buttons, and +1 min on every timer; see the guide."), all[0].Changes[0]);
        Assert.Equal("Notes: ", all[0].Changes[1].Lead);
        // Bold words inside a sentence stay part of it.
        Assert.Equal(new ReleaseChange("Fixed", "", "Mic mute in the Controls tab mutes both: calls and the rest."), all[0].Changes[2]);
        Assert.Equal("2 added, 1 fixed", all[0].CountSummary);
        Assert.Equal("1 note", all[1].CountSummary);
    }

    [Fact]
    public void TheRealChangelogIsReadCompletely()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock.sln"))) dir = dir.Parent;
        string text = File.ReadAllText(Path.Combine(dir!.FullName, "CHANGELOG.md"));
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        var headings = lines.Where(l => l.StartsWith("## [", StringComparison.Ordinal) && l != "## [Unreleased]").ToList();

        var all = ReleaseHistory.ParseChangelog(text);

        Assert.True(headings.Count > 70);
        Assert.Equal(headings.Count, all.Count);
        Assert.All(all, r => Assert.True(r.Date != null, $"Add the date: ## [{r.Version}] - yyyy-mm-dd"));
        var versions = all.Select(r => ReleaseVersion.TryParse(r.Version, out var v) ? v : null!).ToList();
        Assert.Equal(versions.OrderByDescending(v => v), versions);
        int released = lines.Skip(lines.IndexOf(headings[0])).Count(l => l.TrimStart().StartsWith("- ", StringComparison.Ordinal));
        Assert.Equal(released, all.Sum(r => r.Changes.Count(c => c.Category.Length > 0)));
        Assert.DoesNotContain(all.SelectMany(r => r.Changes), c => (c.Title + c.Text).Contains("**", StringComparison.Ordinal));
        // The banner after an update finds a dated heading too.
        Assert.NotEmpty(ReleaseHighlights.ParseFromChangelog(text, all[0].Version));
    }

    [Fact]
    public void SearchKeepsOnlyTheMatchingChanges()
    {
        var all = ReleaseHistory.ParseChangelog(Sample);

        Assert.Same(all, ReleaseHistory.Search(all, "  "));
        var hit = Assert.Single(ReleaseHistory.Search(all, "timer BUTTONS"));
        Assert.Equal("Timers", Assert.Single(hit.Changes).Title);
        Assert.Equal(3, Assert.Single(ReleaseHistory.Search(all, "v0.3")).Changes.Count);
        Assert.Empty(ReleaseHistory.Search(all, "nothing like this"));
    }

    [Fact]
    public void AnUpdateBringsTheNotesOfEverySkippedVersion()
    {
        static string Release(string v, string body) =>
            $$"""{"tag_name":"v{{v}}","published_at":"2026-12-20T12:00:00Z","html_url":"https://github.com/sleepisfun17/MochiDock/releases/tag/v{{v}}","body":"{{body}}"}""";
        string json = "[" + string.Join(",",
            Release("0.23.0", @"### Added\n\n- **Page:** new.\n\n**Updating:** click.\n- **Footer:** no."),
            Release("0.24.0", @"### Fixed\n\n- A small thing."),
            Release("0.25.0-beta", @"- **Beta:** not offered."),
            Release("0.22.0", @"- **Installed:** already here.")) + "]";

        var offer = UpdateFeed.Newest(json, "0.22.0")!;

        Assert.Equal("0.24.0", offer.Version);
        Assert.Equal(["0.24.0", "0.23.0"], offer.Releases!.Select(r => r.Version));
        Assert.Equal("Page", Assert.Single(offer.Releases![1].Changes).Title);
        Assert.NotNull(offer.Releases[0].Date);
    }

    [Fact]
    public void BriefCutsLongTextOnly()
    {
        var notes = new ReleaseNotes("1.0.0", null, [new("Added", "Long", string.Concat(Enumerable.Repeat("word ", 60))), new("Added", "Short", "text")]);
        var brief = notes.Brief();
        Assert.True(brief.Changes[0].Text.Length <= 141);
        Assert.EndsWith("…", brief.Changes[0].Text);
        Assert.Equal("text", brief.Changes[1].Text);
    }
}
