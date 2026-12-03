using System.Collections.Generic;
using System.Text.Json;
using MochiDock.Core;
using MochiDock.Models;

public class MascotMouthPolicyTests
{
    [Fact]
    public void AnimalMascotsDefaultToMouthOnAndMochisStayMouthless()
    {
        foreach (var kind in new[] { MascotKind.Kuro, MascotKind.Shiro, MascotKind.PenguinMochi, MascotKind.Usagi, MascotKind.Shiba, MascotKind.Kuma })
            Assert.True(MascotMouthPolicy.ShouldShow(kind, legacyShowCatMouth: true, perMascot: null));

        foreach (var kind in new[] { MascotKind.Mochi, MascotKind.MatchaMochi, MascotKind.HojichaMochi })
            Assert.False(MascotMouthPolicy.ShouldShow(kind, legacyShowCatMouth: true, perMascot: null));
    }

    [Fact]
    public void LegacyShowCatMouthAppliesOnlyToKuroAndShiroWhenNoOverrideExists()
    {
        Assert.False(MascotMouthPolicy.ShouldShow(MascotKind.Kuro, legacyShowCatMouth: false, perMascot: null));
        Assert.False(MascotMouthPolicy.ShouldShow(MascotKind.Shiro, legacyShowCatMouth: false, perMascot: null));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.PenguinMochi, legacyShowCatMouth: false, perMascot: null));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.Usagi, legacyShowCatMouth: false, perMascot: null));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.Shiba, legacyShowCatMouth: false, perMascot: null));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.Kuma, legacyShowCatMouth: false, perMascot: null));
    }

    [Fact]
    public void PerMascotOverridesWorkIndependently()
    {
        var map = new Dictionary<string, bool>
        {
            ["Kuro"] = false,
            ["Shiro"] = true,
            ["PenguinMochi"] = true,
            ["Usagi"] = false,
        };

        Assert.False(MascotMouthPolicy.ShouldShow(MascotKind.Kuro, legacyShowCatMouth: true, map));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.Shiro, legacyShowCatMouth: false, map));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.PenguinMochi, legacyShowCatMouth: false, map));
        Assert.False(MascotMouthPolicy.ShouldShow(MascotKind.Usagi, legacyShowCatMouth: true, map));
        Assert.True(MascotMouthPolicy.ShouldShow(MascotKind.Shiba, legacyShowCatMouth: true, map));
    }

    [Fact]
    public void NormalizeCanonicalizesAliasesAndDropsInvalidKeys()
    {
        var raw = new Dictionary<string, bool>
        {
            ["pengu"] = true,
            ["bunny"] = false,
            ["bear"] = true,
            ["Mochi"] = true,
            ["unknown"] = false,
        };

        var normalized = MascotMouthPolicy.Normalize(raw);

        Assert.Equal(3, normalized.Count);
        Assert.True(normalized[MascotChoice.PenguinMochi]);
        Assert.False(normalized[MascotChoice.Usagi]);
        Assert.True(normalized[MascotChoice.Kuma]);
        Assert.False(normalized.ContainsKey(MascotChoice.Mochi));
    }

    [Fact]
    public void AppSettingsRoundTripsPerMascotMouths()
    {
        var settings = new AppSettings
        {
            ShowCatMouth = false,
            MascotMouths = new()
            {
                [MascotChoice.PenguinMochi] = true,
                [MascotChoice.Kuro] = false,
            },
        };

        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        back.Normalize();

        Assert.False(back.ShowCatMouth);
        Assert.True(back.MascotMouths[MascotChoice.PenguinMochi]);
        Assert.False(back.MascotMouths[MascotChoice.Kuro]);
    }
}
