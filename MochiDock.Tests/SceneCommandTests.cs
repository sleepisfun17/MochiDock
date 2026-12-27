using MochiDock.Core;

namespace MochiDock.Tests;

/// <summary>Desk scenes in the command box.</summary>
public class SceneCommandTests
{
    private static readonly CommandContext Context = new(new DateTime(2026, 12, 22, 9, 0, 0), true, true, true, new Dictionary<string, decimal> { ["USD/JPY"] = 160m })
    {
        Scenes = [("c", "Coding"), ("g", "Gaming"), ("s", "StandBy"), ("n", "Late night"), ("p", "5 pounds")],
        Tabs = [("Games", "Games")],
    };

    private static IReadOnlyList<CommandOption> Read(string text, CommandContext? context = null) => CommandInput.Read(text, context ?? Context).Options;

    [Theory]
    [InlineData("scene coding", "c")]
    [InlineData("Scene  CODING", "c")]
    [InlineData("scene c", "c")]
    [InlineData("scene night", "n")]
    [InlineData("scene 5 pounds", "p")]
    [InlineData("coding", "c")]
    [InlineData("standby", "s")]
    [InlineData("cod", "c")]
    [InlineData("late ni", "n")]
    public void ASceneIsFoundByItsNameWithOrWithoutTheWord(string text, string id)
    {
        var first = Read(text)[0];
        Assert.Equal((CommandKind.Scene, id, "Switch scene"), (first.Kind, first.Value, first.Action));
    }

    [Fact]
    public void TheWordAloneListsTheScenes() =>
        Assert.Equal(["Coding", "Gaming", "StandBy", "Late night", "5 pounds"], Read("scene").Select(o => o.Text));

    [Fact]
    public void ANameSharedWithASettingsPageOffersBothTheSceneFirst() =>
        Assert.Equal([CommandKind.Scene, CommandKind.OpenPage], Read("gaming").Select(o => o.Kind).Take(2));

    [Fact]
    public void AnUnfinishedNameCanStillBeATask() => Assert.Equal([CommandKind.Scene, CommandKind.Task], Read("scene cod").Select(o => o.Kind));

    [Theory]
    [InlineData("scene painting for mom", CommandKind.Task)]
    [InlineData("5000 yen", CommandKind.Convert)]
    [InlineData("tea 4 min", CommandKind.Timer)]
    public void OtherTextKeepsItsMeaning(string text, CommandKind kind)
    {
        Assert.Equal(kind, Read(text)[0].Kind);
        Assert.DoesNotContain(Read(text), o => o.Kind == CommandKind.Scene);
    }

    // With every scene turned off the command box behaves as before.
    [Theory]
    [InlineData("scene coding")]
    [InlineData("coding")]
    [InlineData("gaming")]
    public void WithoutScenesNoneIsOffered(string text) =>
        Assert.DoesNotContain(Read(text, Context with { Scenes = [] }), o => o.Kind == CommandKind.Scene);
}
