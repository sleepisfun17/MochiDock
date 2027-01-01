using MochiDock.Core;

namespace MochiDock.Tests;

public class QuickControlsPolicyTests
{
    [Theory]
    [InlineData(QuickRadioStatus.On, true)]
    [InlineData(QuickRadioStatus.Off, true)]
    [InlineData(QuickRadioStatus.Unavailable, false)]
    [InlineData(QuickRadioStatus.Denied, false)]
    public void CanToggle_OnlyForARadioWindowsLetsUsChange(QuickRadioStatus status, bool expected) =>
        Assert.Equal(expected, QuickControlsPolicy.CanToggle(status));

    [Theory]
    [InlineData(QuickRadioStatus.On, "On")]
    [InlineData(QuickRadioStatus.Off, "Off")]
    [InlineData(QuickRadioStatus.Unavailable, "Not available")]
    [InlineData(QuickRadioStatus.Denied, "Blocked by Windows")]
    public void RadioStatusText_NamesEveryState(QuickRadioStatus status, string expected) =>
        Assert.Equal(expected, QuickControlsPolicy.RadioStatusText(status));

    [Fact]
    public void RadioLabel_UsesTheProductNames()
    {
        Assert.Equal("Wi-Fi", QuickControlsPolicy.RadioLabel(QuickRadioKind.WiFi));
        Assert.Equal("Bluetooth", QuickControlsPolicy.RadioLabel(QuickRadioKind.Bluetooth));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(49.5, 50)]
    [InlineData(100, 100)]
    [InlineData(250, 100)]
    [InlineData(double.NaN, 0)]
    public void ClampBrightness_KeepsAWholePercentInRange(double value, int expected) =>
        Assert.Equal(expected, QuickControlsPolicy.ClampBrightness(value));

    [Fact]
    public void BrightnessText_ShowsPercentOrTheMissingDisplay()
    {
        Assert.Equal("60%", QuickControlsPolicy.BrightnessText(60));
        Assert.Equal("100%", QuickControlsPolicy.BrightnessText(140));
        Assert.Equal("No built-in display", QuickControlsPolicy.BrightnessText(null));
    }

    [Fact]
    public void BrightnessHint_PointsExternalMonitorsToPowerToys()
    {
        Assert.Contains("PowerToys", QuickControlsPolicy.BrightnessHint(60));
        Assert.Contains("PowerToys", QuickControlsPolicy.BrightnessHint(null));
    }

    [Fact]
    public void HeaderTab_Controls_IsRegisteredAndOptIn()
    {
        var d = HeaderTabOrder.DescriptorOf(HeaderTabId.QuickControls);
        Assert.Equal("Controls", d.Label);
        Assert.Equal("ShowQuickControlsTab", d.SettingPropertyName);
        Assert.True(HeaderTabOrder.TryParse("Controls", out var id));
        Assert.Equal(HeaderTabId.QuickControls, id);
    }
}

public class DdcPolicyTests
{
    [Theory]
    [InlineData(0u, 100u, 0)]
    [InlineData(50u, 100u, 50)]
    [InlineData(32u, 64u, 50)]
    [InlineData(100u, 100u, 100)]
    [InlineData(300u, 100u, 100)] // a monitor reporting more than its own maximum
    public void ToPercent_ScalesTheRawValueToItsMaximum(uint current, uint max, int expected) =>
        Assert.Equal(expected, DdcPolicy.ToPercent(current, max));

    [Fact]
    public void ToPercent_IsNullWhenTheMonitorReportsNoRange() => Assert.Null(DdcPolicy.ToPercent(10, 0));

    [Theory]
    [InlineData(0, 100u, 0u)]
    [InlineData(50, 64u, 32u)]
    [InlineData(100, 64u, 64u)]
    [InlineData(150, 64u, 64u)]
    [InlineData(-10, 64u, 0u)]
    public void ToRaw_RoundsAndNeverExceedsTheMaximum(int percent, uint max, uint expected) =>
        Assert.Equal(expected, DdcPolicy.ToRaw(percent, max));

    [Theory]
    [InlineData("DELL U2723QE", 0, 2, "DELL U2723QE")]
    [InlineData("Generic PnP Monitor", 1, 2, "Monitor 2")]
    [InlineData("Generic PnP Monitor", 0, 1, "Monitor")]
    [InlineData("", 0, 1, "Monitor")]
    [InlineData(null, 2, 3, "Monitor 3")]
    public void DisplayName_KeepsRealNamesAndNumbersGenericOnes(string? description, int index, int total, string expected) =>
        Assert.Equal(expected, DdcPolicy.DisplayName(description, index, total));

    [Fact]
    public void DisplaysHint_ExplainsAnEmptyList()
    {
        Assert.Contains("DDC/CI", QuickControlsPolicy.DisplaysHint(0));
        Assert.Equal("", QuickControlsPolicy.DisplaysHint(2));
    }
}

public class QuickToggleTextTests
{
    [Fact]
    public void ToggleText_NamesTheStates()
    {
        Assert.Equal("Muted", QuickToggleText.Microphone(true));
        Assert.Equal("Live", QuickToggleText.Microphone(false));
        Assert.Equal("Light", QuickToggleText.Theme(true));
        Assert.Equal("Dark", QuickToggleText.Theme(false));
    }
}

public class BrightnessPresetsTests
{
    [Fact]
    public void Normalize_FallsBackToDefaults_WhenEmptyOrNull()
    {
        Assert.Equal(["Day", "Night", "Movie"], BrightnessPresets.Normalize(null).Select(p => p.Name));
        Assert.Equal(3, BrightnessPresets.Normalize([]).Count);
    }

    [Fact]
    public void Normalize_TrimsClampsAndDropsBlanksAndDuplicates()
    {
        var result = BrightnessPresets.Normalize(
        [
            new BrightnessPreset { Name = "  Reading  ", Brightness = 250, Contrast = -5 },
            new BrightnessPreset { Name = "reading", Brightness = 10 },
            new BrightnessPreset { Name = "   ", Brightness = 10 },
        ]);
        var only = Assert.Single(result);
        Assert.Equal("Reading", only.Name);
        Assert.Equal(100, only.Brightness);
        Assert.Equal(0, only.Contrast);
    }

    [Fact]
    public void Normalize_CapsCountAndNameLength()
    {
        var many = Enumerable.Range(0, 9).Select(i => new BrightnessPreset { Name = "A very long preset name " + i, Brightness = 40 });
        var result = BrightnessPresets.Normalize(many);
        Assert.True(result.Count <= BrightnessPresets.MaxCount);
        Assert.All(result, p => Assert.True(p.Name.Length <= BrightnessPresets.MaxNameLength));
    }

    [Fact]
    public void Summary_MentionsContrastOnlyWhenSet() =>
        Assert.Equal("Brightness 30%, contrast 60%", BrightnessPresets.Summary(new BrightnessPreset { Name = "x", Brightness = 30, Contrast = 60 }));
}

public class PerDisplayPresetTests
{
    private static readonly IReadOnlyList<(string Name, int Brightness, int? Contrast)> Levels =
        [("AW2725D", 10, 75), ("LG ULTRAGEAR", 0, 70), ("Built-in display", 40, null)];

    [Fact]
    public void Record_StoresEachDisplayAndTheFirstAsTheGeneralLevels()
    {
        var preset = new BrightnessPreset { Name = "Night" };
        BrightnessPresets.Record(preset, Levels);
        Assert.Equal(3, preset.Displays.Count);
        Assert.Equal(10, preset.Brightness);
        Assert.Equal(75, preset.Contrast);
        Assert.Equal((0, 70), (BrightnessPresets.LevelFor(preset, "lg ultragear").Brightness, BrightnessPresets.LevelFor(preset, "lg ultragear").Contrast));
    }

    [Fact]
    public void LevelFor_FallsBackToTheGeneralLevelsForAnUnknownDisplay()
    {
        var preset = new BrightnessPreset { Name = "Night", Brightness = 30, Contrast = 55 };
        Assert.Equal((30, 55), BrightnessPresets.LevelFor(preset, "Dell U2720Q"));
    }

    [Fact]
    public void Matches_AllowsASmallDifferenceAndRejectsALargeOne()
    {
        var preset = new BrightnessPreset { Name = "Night" };
        BrightnessPresets.Record(preset, Levels);
        Assert.True(BrightnessPresets.Matches(preset, Levels));
        Assert.True(BrightnessPresets.Matches(preset, [("AW2725D", 12, 73), ("LG ULTRAGEAR", 1, 70), ("Built-in display", 41, null)]));
        Assert.False(BrightnessPresets.Matches(preset, [("AW2725D", 20, 75), ("LG ULTRAGEAR", 0, 70), ("Built-in display", 40, null)]));
        Assert.False(BrightnessPresets.Matches(preset, []));
    }

    [Fact]
    public void Normalize_ClampsAndDeduplicatesDisplays()
    {
        var preset = new BrightnessPreset
        {
            Name = "x",
            Displays = [new() { Name = "A", Brightness = 300 }, new() { Name = "a", Brightness = 5 }, new() { Name = " ", Brightness = 5 }],
        };
        var display = Assert.Single(Assert.Single(BrightnessPresets.Normalize([preset])).Displays);
        Assert.Equal(100, display.Brightness);
    }

    [Fact]
    public void ASavedPresetSurvivesJsonAndSettingsNormalize()
    {
        var settings = new MochiDock.Models.AppSettings();
        var list = BrightnessPresets.Normalize(settings.BrightnessPresets);
        BrightnessPresets.Record(list[1], Levels);
        settings.BrightnessPresets = list;
        var back = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
        back.Normalize();
        var night = back.BrightnessPresets.Single(p => p.Name == "Night");
        Assert.Equal(3, night.Displays.Count);
        Assert.Equal(70, BrightnessPresets.LevelFor(night, "LG ULTRAGEAR").Contrast);
    }

    [Fact]
    public void AnOldPresetWithoutDisplaysStillLoads()
    {
        var back = System.Text.Json.JsonSerializer.Deserialize<MochiDock.Models.AppSettings>("{\"BrightnessPresets\":[{\"Name\":\"Old\",\"Brightness\":33}]}")!;
        back.Normalize();
        var old = Assert.Single(back.BrightnessPresets);
        Assert.Equal((33, (int?)null), BrightnessPresets.LevelFor(old, "Any monitor"));
    }

    [Fact]
    public void APresetSetsContrastOnlyWhereTheDisplayHasOne()
    {
        var day = new BrightnessPreset { Name = "Day", Brightness = 50, Contrast = 75, Displays = [new DisplayLevel { Name = "Side", Brightness = 40, Contrast = 70 }] };
        Assert.Equal((40, (int?)70), BrightnessPresets.LevelsToWrite(day, "Side", hasContrast: true));
        Assert.Equal((50, (int?)75), BrightnessPresets.LevelsToWrite(day, "Main", hasContrast: true));
        Assert.Equal((50, (int?)null), BrightnessPresets.LevelsToWrite(day, "Built-in display", hasContrast: false));
    }
}
