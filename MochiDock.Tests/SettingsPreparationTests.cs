using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.Tests;

/// <summary>
/// Startup loading and import share <see cref="SettingsService.Prepare"/>. A hand-edited or older settings file may hold null for
/// any list, map or text value; after preparation no setting may be null, so no consumer can crash on one.
/// </summary>
[Collection(TestCollections.SettingsFile)]
public class SettingsPreparationTests
{
    static IEnumerable<System.Reflection.PropertyInfo> ReferenceSettings() =>
        typeof(AppSettings).GetProperties().Where(p => p.CanRead && p.CanWrite && !p.PropertyType.IsValueType);

    static JsonObject AllReferenceSettingsNull()
    {
        var json = new JsonObject();
        foreach (var p in ReferenceSettings()) json[p.Name] = null;
        return json;
    }

    static void AssertNoNullSettings(AppSettings settings)
    {
        var stillNull = ReferenceSettings().Where(p => p.GetValue(settings) is null).Select(p => p.Name).ToList();
        Assert.True(stillNull.Count == 0, "Null after preparation: " + string.Join(", ", stillNull));
    }

    [Fact]
    public void NormalizeLeavesNoSettingNull()
    {
        // Guards every current and future setting: add a default in AppSettings.Normalize for any new list, map or text value.
        var settings = AllReferenceSettingsNull().Deserialize<AppSettings>()!;
        settings.Normalize();
        AssertNoNullSettings(settings);
    }

    [Fact]
    public void ImportOfAFileFullOfNullsSucceedsWithDefaults()
    {
        string path = Path.Combine(TestDataIsolation.Root, "import-nulls-" + Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(TestDataIsolation.Root);
        File.WriteAllText(path, AllReferenceSettingsNull().ToJsonString());

        var import = SettingsService.ReadImport(path);

        AssertNoNullSettings(import.Settings);
        Assert.Empty(import.Settings.ImapAccounts);
    }

    [Fact]
    public void StartupPreparationNeverThrowsOnNulls()
    {
        var settings = AllReferenceSettingsNull().Deserialize<AppSettings>()!;
        SettingsService.Prepare(settings, strict: false, hasGowaSession: false);
        AssertNoNullSettings(settings);
    }

    [Fact]
    public void InvalidImapAccountIsRejectedOnImportButKeptAtStartup()
    {
        AppSettings WithBadAccount() => new() { ImapAccounts = [new ImapAccount { Address = "not an address", Host = "", Port = 0 }] };

        Assert.Throws<JsonException>(() => SettingsService.Prepare(WithBadAccount(), strict: true, hasGowaSession: false));

        var startup = WithBadAccount();
        SettingsService.Prepare(startup, strict: false, hasGowaSession: false);   // a damaged file must never stop the app
        Assert.Single(startup.ImapAccounts);
    }

    [Fact]
    public void UnknownPrayerSoundIsRejectedOnImportButNormalizedAtStartup()
    {
        AppSettings WithBadSound() => new() { PrayerAudioVersion = 2, PrayerSoundMode = "Loud" };

        Assert.Throws<JsonException>(() => SettingsService.Prepare(WithBadSound(), strict: true, hasGowaSession: false));

        var startup = WithBadSound();
        SettingsService.Prepare(startup, strict: false, hasGowaSession: false);
        Assert.Equal("Silent", startup.PrayerSoundMode);
        Assert.Equal(2, startup.PrayerAudioVersion);
    }

    [Fact]
    public void PreparationIsTheSameForStartupAndImportOnValidSettings()
    {
        AppSettings Old() => new() { PrayerAudioVersion = 0, EnableAdhanAudio = true, PrayerSoundMode = "Tone", LyricsOffsetMs = 999_999 };
        var startup = Old();
        var import = Old();
        SettingsService.Prepare(startup, strict: false, hasGowaSession: false);
        SettingsService.Prepare(import, strict: true, hasGowaSession: false);
        Assert.Equal(JsonSerializer.Serialize(startup), JsonSerializer.Serialize(import));
        Assert.Equal("Tone", import.PrayerSoundMode);
        Assert.Equal(LyricOffset.Clamp(999_999), import.LyricsOffsetMs);
    }
}
