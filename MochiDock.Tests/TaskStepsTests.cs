using MochiDock.Core;

namespace MochiDock.Tests;

public class TaskStepsTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 9, 0, 0);

    [Theory]
    [InlineData("Pack: passport, charger, adapter", "Pack", "passport|charger|adapter")]
    [InlineData("Trip to Rome: book: flight, hotel,", "Trip to Rome", "book: flight|hotel")]
    [InlineData("Pay: 1,500 rent, 200 water", "Pay", "1,500 rent|200 water")]
    [InlineData("Pay: 1,500", "Pay: 1,500", null)]
    [InlineData("Call Sam: ask about rent", "Call Sam: ask about rent", null)]
    [InlineData("Buy milk, eggs", "Buy milk, eggs", null)]
    [InlineData("See https://a.b/c, then d", "See https://a.b/c, then d", null)]
    [InlineData(": a, b", ": a, b", null)]
    public void AColonAndCommasMakeSteps(string text, string title, string? steps)
    {
        var split = TaskSteps.Split(text);
        Assert.Equal((title, steps), (split.Title, split.Steps == null ? null : string.Join("|", split.Steps.Select(s => s.Text))));
    }

    [Theory]
    [InlineData("Pack: passport, charger", "Pack · 2 steps")]
    [InlineData("Pack: passport, charger tomorrow 10:00", "Pack · 2 steps · Tomorrow 10:00")]
    [InlineData("Buy milk", "")]
    public void ThePreviewSaysSoBeforeItIsAdded(string text, string preview) => Assert.Equal(preview, TaskRepeatInput.Preview(text, Now, Now.Date));

    [Fact]
    public void TheCommandBoxSaysSoToo()
    {
        var option = CommandInput.Read("Pack: passport, charger tomorrow", new CommandContext(Now, true, true, true, new Dictionary<string, decimal>())).Options[0];
        Assert.Equal((CommandKind.Task, "Pack", "2 steps · Tomorrow · Add task"), (option.Kind, option.Text, option.Action));
    }

    [Fact]
    public void TwoStepsWithTheSameTextKeepTheirOwnTicks()
    {
        TaskStep[] before = [new("water", true), new("water")];
        Assert.Equal(before, TaskSteps.FromLines("water\nwater", before));
        Assert.Equal(TaskSteps.Max, TaskSteps.FromLines(string.Join('\n', Enumerable.Range(0, 99)), null)!.Count);
        Assert.Equal(TaskSteps.MaxLength, TaskSteps.FromLines(new string('x', 500), null)![0].Text.Length);
    }
}
