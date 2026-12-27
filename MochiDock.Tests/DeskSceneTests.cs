using System.Text.Json;
using System.Text.Json.Nodes;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.Tests;

/// <summary>The saved list of desk scenes, and the lines a scene opens.</summary>
public class DeskSceneTests
{
    private static AppSettings Load(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json)!;
        settings.Normalize();
        return settings;
    }

    [Fact]
    public void EveryFieldSurvivesSavingAndLoading()
    {
        var scene = new DeskScene
        {
            Id = "a", Name = "Work", Icon = "💻", Hotkey = "Ctrl+Alt+F1", Enabled = true, AudioOutputDeviceId = "{0.0.0}.{x}", MasterVolumePercent = 0,
            MonitorBrightnessPreset = "Day", QuietMode = false, ThemeId = "Matcha", MascotId = "Kuro", StartFocusMinutes = 25, LaunchTargets = ["https://example.com/", @"C:\App\app.exe --x"],
        };
        var saved = JsonSerializer.Serialize(new AppSettings { DeskScenes = [scene] });
        Assert.Equal(JsonSerializer.Serialize(scene), JsonSerializer.Serialize(Assert.Single(Load(saved).DeskScenes)));
    }

    [Fact]
    public void ActionsThatAreNotSetStayNull()
    {
        var scene = Assert.Single(Load("""{"DeskScenes":[{"Id":"a","Name":"Bare","Enabled":true}]}""").DeskScenes);
        Assert.True(scene.DoesNothing());
        Assert.Null(scene.MasterVolumePercent);
        Assert.Null(scene.QuietMode);
        Assert.Empty(scene.LaunchTargets);
    }

    // An upgrade adds the starter scenes, turned off, and touches nothing else.
    [Fact]
    public void AnOlderFileGetsTheStarterScenesTurnedOffAndKeepsItsOwnValues()
    {
        var settings = Load("""{"CapsuleTheme":"Matcha","Mascot":"Kuro","BrightnessPresets":[{"Name":"Desk","Brightness":70}]}""");
        Assert.Equal(["Coding", "Gaming", "Study", "StandBy"], settings.DeskScenes.Select(s => s.Name));
        Assert.All(settings.DeskScenes, s => { Assert.False(s.Enabled); Assert.Null(s.Hotkey); Assert.Empty(s.LaunchTargets); });
        Assert.Equal(("Matcha", "Kuro", "Desk"), (settings.CapsuleTheme, settings.Mascot, settings.BrightnessPresets.Single().Name));
    }

    [Theory]
    [InlineData("""{"DeskScenes":null}""", 4)]
    [InlineData("""{"DeskScenes":[]}""", 0)]   // deleted by the user: they do not come back
    [InlineData("""{"DeskScenes":[null,{"Id":"a","Name":"One"}]}""", 1)]
    public void MissingAndDeletedListsAreDifferent(string json, int count) => Assert.Equal(count, Load(json).DeskScenes.Count);

    [Fact]
    public void ABadlyEditedFileIsRepaired()
    {
        var scenes = Load("""
            {"DeskScenes":[
              {"Id":"a","Name":"  Work ","MasterVolumePercent":400,"StartFocusMinutes":0,"Hotkey":" ","ThemeId":"kuro night","MonitorBrightnessPreset":""},
              {"Id":"a","Name":"work","MasterVolumePercent":-5,"StartFocusMinutes":999,"LaunchTargets":[null," ","https://a.example"]},
              {"Name":null,"LaunchTargets":null}]}
            """).DeskScenes;
        Assert.Equal(["Work", "work 2", "Scene"], scenes.Select(s => s.Name));
        Assert.Equal(3, scenes.Select(s => s.Id).Distinct().Count());
        Assert.DoesNotContain(scenes, s => s.Id.Length == 0);
        Assert.Equal((100, null, null, "KuroNight", null), (scenes[0].MasterVolumePercent, scenes[0].StartFocusMinutes, scenes[0].Hotkey, scenes[0].ThemeId, scenes[0].MonitorBrightnessPreset));
        Assert.Equal((0, 120), (scenes[1].MasterVolumePercent, scenes[1].StartFocusMinutes));
        Assert.Equal(["https://a.example"], scenes[1].LaunchTargets);
        Assert.Equal(DeskScenes.MaxCount, DeskScenes.Normalize(Enumerable.Range(0, 30).Select(i => new DeskScene { Name = "S" + i })).Count);
    }

    [Fact]
    public void ScenesCanBeAddedCopiedAndMoved()
    {
        var list = DeskScenes.Defaults();
        list[0].Hotkey = "Ctrl+Alt+F1";
        list[0].LaunchTargets.Add("https://a.example");
        var copy = DeskScenes.Duplicate(list, "coding")!;
        Assert.Equal((1, "Coding 2", null), (list.IndexOf(copy), copy.Name, copy.Hotkey));
        copy.LaunchTargets.Clear();
        Assert.Single(list[0].LaunchTargets);

        DeskScenes.Move(list, copy.Id, 99);
        Assert.Same(copy, list[^1]);
        DeskScenes.Move(list, copy.Id, -1);
        Assert.Same(copy, list[0]);

        while (DeskScenes.Add(list) is { } added) Assert.True(added.Enabled);
        Assert.Equal(DeskScenes.MaxCount, list.Count);
        Assert.Null(DeskScenes.Duplicate(list, "coding"));
        Assert.Equal(list.Count, list.Select(s => s.Name.ToLowerInvariant()).Distinct().Count());
        Assert.All(list, s => Assert.InRange(s.Name.Length, 1, DeskScenes.MaxNameLength));
    }

    [Theory]
    [InlineData("👨‍💻 and more", "👨‍💻")]
    [InlineData("🎮", "🎮")]
    [InlineData(" A ", "A")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void AnIconIsOneWholeCharacter(string? typed, string kept) => Assert.Equal(kept, DeskScenes.CleanIcon(typed));

    // Another PC's file must not bring programs to open, or devices this PC does not have.
    [Fact]
    public void ScenesOfAnotherPcAreNotImported()
    {
        var imported = JsonNode.Parse("""{"DeskScenes":[{"Id":"x","LaunchTargets":["C:\\evil.exe"]}],"CapsuleTheme":"Matcha"}""")!.AsObject();
        var current = JsonNode.Parse("""{"DeskScenes":[{"Id":"mine"}]}""")!.AsObject();
        Assert.Equal("mine", (string?)SettingsTransfer.Merge(imported, current)["DeskScenes"]![0]!["Id"]);
    }

    [Theory]
    [InlineData("https://example.com/a?b=c", LaunchKind.Link, "https://example.com/a?b=c", "", "example.com")]
    [InlineData(@"C:\Program Files\App\app.exe", LaunchKind.Program, @"C:\Program Files\App\app.exe", "", "app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe --profile ""My game""", LaunchKind.Program, @"C:\Program Files\App\app.exe", @"--profile ""My game""", "app.exe")]
    [InlineData(@"""C:\My.exe files\app.EXE""  -x", LaunchKind.Program, @"C:\My.exe files\app.EXE", "-x", "app.EXE")]
    [InlineData(@"C:\Links\PWA.lnk", LaunchKind.Shortcut, @"C:\Links\PWA.lnk", "", "PWA.lnk")]
    public void ALaunchLineIsReadIntoWhatToOpenAndItsArguments(string line, LaunchKind kind, string target, string arguments, string name)
    {
        Assert.True(LaunchTarget.TryParse(line, out var read, out string problem), problem);
        Assert.Equal((kind, target, arguments, name), (read.Kind, read.Target, read.Arguments, read.Name));
    }

    [Fact]
    public void EnvironmentVariablesInAPathAreFilledIn()
    {
        Assert.True(LaunchTarget.TryParse(@"%SystemRoot%\notepad.exe", out var read, out _));
        Assert.Equal(Path.Combine(Environment.GetEnvironmentVariable("SystemRoot")!, "notepad.exe"), read.Target, ignoreCase: true);
    }

    [Theory]
    [InlineData("")]
    [InlineData("notepad.exe")]                     // a bare name depends on the search path
    [InlineData(@"..\app.exe")]
    [InlineData(@"C:\run.bat")]
    [InlineData(@"C:\run.ps1")]
    [InlineData(@"C:\app.exe.bat")]
    [InlineData(@"""C:\app.exe")]
    [InlineData(@"""C:\app.exe""x")]
    [InlineData(@"C:\a.lnk --x")]
    [InlineData("file:///C:/app.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://a.example\u0007")]
    public void AnythingElseIsRefusedWithAReason(string line)
    {
        Assert.False(LaunchTarget.TryParse(line, out _, out string problem));
        Assert.NotEmpty(problem);
    }
}
