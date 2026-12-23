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
    public void CodexRolloutClassifier_HandlesCompleteAndToolLines()
    {
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\"}}", TimeSpan.FromSeconds(1)));
        Assert.Equal(AiAgentState.Working,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"response_item\",\"payload\":{\"type\":\"function_call\"}}", TimeSpan.FromMinutes(1)));
        Assert.Equal(AiAgentState.Idle,
            AiAgentTransitionPolicy.ClassifyCodexRolloutLine("{\"type\":\"response_item\",\"payload\":{\"type\":\"function_call\"}}", TimeSpan.FromMinutes(15)));
    }
}
