using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class AiAgentStepTests
{
    private const string Calls = "{\"type\":\"PLANNER_RESPONSE\",\"status\":\"DONE\",\"tool_calls\":[{\"name\":\"read_file\",\"args\":{\"name\":\"run_command\"}},{\"name\":\"edit_file\"}]}\n";
    private const string Done = "{\"type\":\"GENERIC\",\"status\":\"DONE\"}\n";

    [Theory]
    [InlineData("Grep", AiAgentStep.Searching)]
    [InlineData("Write", AiAgentStep.Editing)]
    [InlineData("PowerShell", AiAgentStep.Running)]
    [InlineData("Agent", AiAgentStep.Unknown)]
    [InlineData(null, AiAgentStep.Unknown)]
    public void ToolsBecomeSteps(string? tool, AiAgentStep step) => Assert.Equal(step, AiAgentSteps.OfTool(tool));

    [Theory]
    [InlineData("", AiAgentStep.Unknown)]
    [InlineData("half a line\"}\n", AiAgentStep.Unknown)]
    [InlineData("{\"type\":\"USER_INPUT\"}\n", AiAgentStep.Thinking)]
    [InlineData(Calls, AiAgentStep.Reading)]
    [InlineData(Calls + Done, AiAgentStep.Editing)]
    [InlineData(Calls + Done + "{\"type\":\"GENERIC\",\"status\":\"RUNNING\"}\n", AiAgentStep.Editing)]
    [InlineData(Calls + Done + Done, AiAgentStep.Thinking)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"status\":\"DONE\"}\n", AiAgentStep.Thinking)]
    public void AntigravitysStepIsTheFirstCallThatIsNotDone(string tail, AiAgentStep step) => Assert.Equal(step, AiAgentSteps.OfAntigravity(tail));

    private static string Codex(string type, string more = "") => $"{{\"type\":\"response_item\",\"payload\":{{\"type\":\"{type}\"{more}}}}}\n";
    private static string Call(string id, string name, string input = "") => Codex("custom_tool_call", $",\"call_id\":\"{id}\",\"name\":\"{name}\",\"input\":\"{input}\"");
    private static string Output(string id) => Codex("custom_tool_call_output", $",\"call_id\":\"{id}\"");

    [Fact]
    public void CodexsStepIsTheNewestCallWithoutAnOutput()
    {
        Assert.Equal(AiAgentStep.Unknown, AiAgentSteps.OfCodex(null));
        Assert.Equal(AiAgentStep.Thinking, AiAgentSteps.OfCodex(Codex("reasoning")));
        Assert.Equal(AiAgentStep.Running, AiAgentSteps.OfCodex(Call("a", "exec", "await tools.exec_command({})")));
        Assert.Equal(AiAgentStep.Editing, AiAgentSteps.OfCodex(Call("a", "exec", "await tools.apply_patch(p)")));
        Assert.Equal(AiAgentStep.Editing, AiAgentSteps.OfCodex(Call("a", "apply_patch")));
        Assert.Equal(AiAgentStep.Unknown, AiAgentSteps.OfCodex(Call("a", "exec", "1 + 1")));
        Assert.Equal(AiAgentStep.Running, AiAgentSteps.OfCodex(Codex("function_call", ",\"call_id\":\"a\",\"name\":\"shell\"")));
        Assert.Equal(AiAgentStep.Thinking, AiAgentSteps.OfCodex(Call("a", "apply_patch") + Output("a")));
        // One that was cut off belongs to the turn before.
        Assert.Equal(AiAgentStep.Thinking, AiAgentSteps.OfCodex(Call("a", "apply_patch") + "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}\n"));
    }

    [Fact]
    public void EachStepStaysForFourSeconds()
    {
        var hold = new AgentStepHold();
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal((AiAgentStep.Thinking, null), hold.Next(AiAgentStep.Thinking, now));
        Assert.Equal((AiAgentStep.Thinking, TimeSpan.FromSeconds(3)), hold.Next(AiAgentStep.Editing, now.AddSeconds(1)));
        Assert.Equal((AiAgentStep.Thinking, null), hold.Next(AiAgentStep.Thinking, now.AddSeconds(2)));   // it came back in time
        Assert.Equal((AiAgentStep.Running, null), hold.Next(AiAgentStep.Running, now.AddSeconds(4)));
        Assert.Equal((AiAgentStep.Editing, null), hold.Next(AiAgentStep.Editing, now.AddSeconds(-60)));    // the clock was set back
        hold.Reset();
        Assert.Equal((AiAgentStep.Reading, null), hold.Next(AiAgentStep.Reading, now.AddSeconds(-59)));
    }
}
