using MochiDock.Core;

public class SettingsSectionsTests
{
    [Fact]
    public void IdsAndTitlesAreUniqueAndNonEmpty()
    {
        var all = SettingsSections.All;
        Assert.Equal(all.Count, all.Select(s => s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(all.Count, all.Select(s => s.Title).Distinct().Count());
        Assert.All(all, s => { Assert.False(string.IsNullOrWhiteSpace(s.Title)); Assert.False(string.IsNullOrWhiteSpace(s.Description)); });
    }

    [Fact]
    public void SidebarOrderStartsWithHomeAndEndsWithData()
    {
        Assert.Equal(SettingsSections.Home, SettingsSections.All[0].Id);
        Assert.Equal(SettingsSections.Data, SettingsSections.All[^1].Id);
    }

    [Theory]
    [InlineData("whatsapp", "whatsapp")]
    [InlineData(" Data ", "data")]
    [InlineData("prayer-place", "location")]
    [InlineData("calendar-connect", "calendar")]
    [InlineData("logs", "data")]
    [InlineData("changelog", "whats-new")]
    [InlineData("release-notes", "whats-new")]
    [InlineData("hotkeys", "shortcuts")]
    [InlineData("discord", "apps")]
    [InlineData("reminders", "calendar")]
    [InlineData("capsule-content", "capsule")]
    [InlineData("display", "display")]
    [InlineData("amd", "display")]
    [InlineData("oled", "display")]
    [InlineData("privacy", "privacy")]
    [InlineData("general", "appearance")]
    [InlineData("unknown", "home")]
    [InlineData("", "home")]
    [InlineData(null, "home")]
    public void ResolveMapsIdsAliasesAndFallsBack(string? target, string expected) =>
        Assert.Equal(expected, SettingsSections.Resolve(target));

    [Fact]
    public void EveryAliasResolvesToAKnownSection()
    {
        foreach (var alias in new[] { "prayer-place", "weather-city", "calendar-connect", "gowa", "outlook", "logs", "import-export", "taskbar-readouts", "updates", "badge", "mochi", "companion", "fx", "hotkeys", "keys", "discord", "other-apps", "reminders", "capsule-content" })
            Assert.NotNull(SettingsSections.Find(SettingsSections.Resolve(alias)));
    }

    [Fact]
    public void EverySectionHasAGroupAndGroupsAreContiguousInSidebarOrder()
    {
        var all = SettingsSections.All;
        Assert.All(all, s => Assert.False(string.IsNullOrWhiteSpace(s.Group)));
        // A group heading must not appear twice, so the sections of one group sit next to each other.
        var runs = all.Select(s => s.Group).Aggregate(new List<string>(), (list, g) => { if (list.Count == 0 || list[^1] != g) list.Add(g); return list; });
        Assert.Equal(runs.Count, runs.Distinct().Count());
        Assert.Equal(new[] { "Look", "Alerts", "Daily", "PC", "Privacy", "System" }, runs);
    }

    [Theory]
    [InlineData("badge", SettingsSections.Mascot)]
    [InlineData("speech bubble", SettingsSections.Mascot)]
    [InlineData("companion", SettingsSections.Mascot)]
    [InlineData("keyboard", SettingsSections.Hardware)]
    [InlineData("charger", SettingsSections.Hardware)]
    [InlineData("bold", SettingsSections.Taskbar)]
    [InlineData("all windows", SettingsSections.OtherApps)]
    [InlineData("discord", SettingsSections.OtherApps)]
    [InlineData("do not disturb", SettingsSections.Notifications)]
    [InlineData("reminders", SettingsSections.Calendar)]
    [InlineData("hotkey", SettingsSections.Shortcuts)]
    [InlineData("meeting countdown", SettingsSections.Capsule)]
    [InlineData("backup", SettingsSections.Data)]
    [InlineData("privacy screen", SettingsSections.Privacy)]
    [InlineData("date", SettingsSections.Appearance)]
    [InlineData("updates", SettingsSections.Data)]
    [InlineData("fx", SettingsSections.Tabs)]
    public void SearchMatchesSectionsByTitleDescriptionOrKeywords(string query, string expectedId)
    {
        var matches = SettingsSections.All.Where(s => SettingsSections.Matches(s, query)).Select(s => s.Id).ToList();
        Assert.Contains(expectedId, matches);
    }

    [Theory]
    [InlineData("ocr", SettingsSections.Shortcuts)]
    [InlineData("qadha", SettingsSections.Location)]
    [InlineData("changelog", SettingsSections.WhatsNew)]
    public void ExtraSearchWordsFindThePage(string query, string expectedId)
    {
        Assert.Contains(expectedId, SettingsSections.PagesFor(query, []).Select(s => s.Id));
        // A page that already has a matching row is not listed twice.
        Assert.DoesNotContain(expectedId, SettingsSections.PagesFor(query, [expectedId]).Select(s => s.Id));
    }

    [Fact]
    public void ExtraSearchWordsNeedTwoLettersAndNeverListHome()
    {
        Assert.Empty(SettingsSections.PagesFor("o", []));
        Assert.Empty(SettingsSections.PagesFor(" ", []));
        Assert.DoesNotContain(SettingsSections.PagesFor("theme", []), s => s.Id == SettingsSections.Home);
    }

    [Fact]
    public void BlankSearchMatchesAllAndUnknownQueryMatchesNone()
    {
        Assert.Equal(SettingsSections.All.Count, SettingsSections.All.Count(s => SettingsSections.Matches(s, "   ")));
        Assert.DoesNotContain(SettingsSections.All, s => SettingsSections.Matches(s, "zzznonexistentxyz"));
    }
}
