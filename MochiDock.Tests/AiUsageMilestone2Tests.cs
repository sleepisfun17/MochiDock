using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class AiUsageMilestone2Tests
{
    [Fact]
    public void ProjectAttribution_DecodesPathsAndRollsUpOther()
    {
        Assert.Equal("MochiDock", AiProjectAttribution.ShortProjectName(@"D:\Project\Personal Project\MochiDock"));
        Assert.Equal("MochiDock", AiProjectAttribution.ShortProjectName("D--Project-MochiDock"));

        var rows = AiProjectAttribution.Rollup(new[]
        {
            ("repo-a", 100L, 500L),
            ("repo-b", 50L, 300L),
            ("repo-c", 20L, 150L),
            ("repo-d", 10L, 50L),
        }, maxRows: 2);

        Assert.Equal(3, rows.Count);
        Assert.Equal("repo-a", rows[0].ProjectName);
        Assert.Equal(50.0, rows[0].SharePercent);
        Assert.Equal("Other", rows[2].ProjectName);
        Assert.Equal(200L, rows[2].WeekTokens);
    }

    [Fact]
    public void AgentTransitions_SuppressStartupAndDetectFinishAndWait()
    {
        var policy = new AiAgentTransitionPolicy();
        var now = DateTimeOffset.UtcNow;
        var working = new AiAgentSession("s1", "claude", "Claude Code", "MochiDock", "Working", AiAgentState.Working, now);

        // Initial launch is suppressed.
        Assert.Empty(policy.Evaluate(new[] { working }));

        // Entering WaitingForInput notifies.
        var waiting = working with { State = AiAgentState.WaitingForInput };
        var waitEvents = policy.Evaluate(new[] { waiting });
        Assert.Single(waitEvents);
        Assert.Equal(AiAgentTransitionKind.NeedsInput, waitEvents[0].Kind);

        // Working -> Idle emits Finished.
        policy.Evaluate(new[] { working });
        var doneEvents = policy.Evaluate(new[] { working with { State = AiAgentState.Idle } });
        Assert.Single(doneEvents);
        Assert.Equal(AiAgentTransitionKind.Finished, doneEvents[0].Kind);

        // Working -> vanished (transcript quiet window elapsed) also emits Finished.
        policy.Evaluate(new[] { working });
        var vanishedEvents = policy.Evaluate(Array.Empty<AiAgentSession>());
        Assert.Single(vanishedEvents);
        Assert.Equal(AiAgentTransitionKind.Finished, vanishedEvents[0].Kind);
    }

    [Fact]
    public void CodexRolloutClassifier_HandlesCompleteAndToolLines()
    {
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\"}}", TimeSpan.FromSeconds(1)));
        Assert.Equal(AiAgentState.Working,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"response_item\",\"payload\":{\"type\":\"function_call\"}}", TimeSpan.FromMinutes(1)));
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"response_item\",\"payload\":{\"type\":\"function_call\"}}", TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public void AntigravityAndClaudeTailClassifiers_DetectIdleWorkingAndWaiting()
    {
        // Antigravity: reply with no tool calls -> immediate Idle.
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyAntigravityTail("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[]}", TimeSpan.FromSeconds(1)));
        // Antigravity: ask_question -> WaitingForInput.
        Assert.Equal(AiAgentState.WaitingForInput,
            AiAgentTransitionPolicy.ClassifyAntigravityTail("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"ask_question\"}]}", TimeSpan.FromSeconds(2)));
        // Antigravity: tool call in flight -> Working.
        Assert.Equal(AiAgentState.Working,
            AiAgentTransitionPolicy.ClassifyAntigravityTail("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"run_command\"}]}", TimeSpan.FromSeconds(15)));

        // Claude: assistant end_turn -> Idle after 2.5s.
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyClaudeTail("{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"end_turn\"}}", TimeSpan.FromSeconds(3)));
        // Claude: assistant tool_use -> Working, then Waiting after 20s.
        Assert.Equal(AiAgentState.Working,
            AiAgentTransitionPolicy.ClassifyClaudeTail("{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"tool_use\"}}", TimeSpan.FromSeconds(5)));
        Assert.Equal(AiAgentState.WaitingForInput,
            AiAgentTransitionPolicy.ClassifyClaudeTail("{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"tool_use\"}}", TimeSpan.FromSeconds(25)));
    }
}
