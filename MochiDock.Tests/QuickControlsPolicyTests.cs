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

public class DdcInputsTests
{
    [Fact]
    public void ParseSupported_ReadsTheInputListInsideVcp()
    {
        var caps = "(prot(monitor)type(LCD)model(U2723QE)cmds(01 02 03)vcp(02 04 10 12 14(05 08 0B) 60(0F 11 12) 62 D6(01 04))mccs_ver(2.2))";
        Assert.Equal(new uint[] { 0x0F, 0x11, 0x12 }, DdcInputs.ParseSupported(caps));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("(prot(monitor)vcp(02 10 12))")]   // no 0x60 entry
    [InlineData("garbage")]
    public void ParseSupported_IsEmptyWhenThereIsNoInputList(string? caps) => Assert.Empty(DdcInputs.ParseSupported(caps));

    [Fact]
    public void ParseSupported_DoesNotTakeAnotherFeaturesValuesForTheInputList()
    {
        // 0x160 and 0x6 are not 0x60; only the feature code 60 counts.
        Assert.Empty(DdcInputs.ParseSupported("(vcp(06(01 02) 16(03 04)))"));
    }

    [Fact]
    public void Options_FallBackToTheCommonInputsAndAlwaysKeepTheCurrentOne()
    {
        var common = DdcInputs.Options([], 0x11);
        Assert.Equal(new uint[] { 0x0F, 0x10, 0x11, 0x12 }, common.Select(o => o.Value));

        var withOdd = DdcInputs.Options([0x0F, 0x11], 0x1B);
        Assert.Equal(new uint[] { 0x0F, 0x11, 0x1B }, withOdd.Select(o => o.Value));
        Assert.Equal("USB-C", withOdd.Last().Name);
    }

    [Fact]
    public void Name_FormatsAnUnknownValueAsHex() => Assert.Equal("Input 0xA0", DdcInputs.Name(0xA0));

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
