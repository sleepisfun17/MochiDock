using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class ClaudeTranscriptTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private readonly ClaudeTranscript _log = new();
    private DateTimeOffset _now = Start;

    private void Line(string type, string body, double seconds = 0)
    {
        _now += TimeSpan.FromSeconds(seconds);
        _log.Read($"{{\"type\":\"{type}\",\"timestamp\":\"{_now:O}\",{body}}}");
    }

    private void Prompt(double after = 0) => Line("user", "\"message\":{\"content\":\"go\"}", after);
    private void Tool(string name = "Bash", string id = "t1", double after = 1) =>
        Line("assistant", $"\"message\":{{\"stop_reason\":\"tool_use\",\"content\":[{{\"type\":\"tool_use\",\"id\":\"{id}\",\"name\":\"{name}\"}}]}}", after);
    private void Result(string extra = "", string id = "t1", double after = 1) =>
        Line("user", $"\"message\":{{\"content\":[{{\"type\":\"tool_result\",\"tool_use_id\":\"{id}\"}}]}}{extra}", after);
    private void Reply(double after = 1) => Line("assistant", "\"message\":{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"done\"}]}", after);
    private void Background(string job, double after = 1) => Result($",\"toolUseResult\":{{\"backgroundTaskId\":\"{job}\"}}", after: after);
    private void JobEnded(string job, double after) =>
        Line("user", $"\"origin\":{{\"kind\":\"task-notification\"}},\"message\":{{\"content\":\"<task-notification><task-id>{job}</task-id></task-notification>\"}}", after);

    private AiAgentState? After(double seconds, ClaudeSessionStatus status = ClaudeSessionStatus.Unknown, double statusAfter = 0) =>
        _log.State(_now.AddSeconds(seconds), _now, status, status == ClaudeSessionStatus.Unknown ? null : _now.AddSeconds(statusAfter));

    [Fact]
    public void AReplyEndsTheRequestAfterAShortPause()
    {
        Assert.Null(After(0));
        Prompt();
        Assert.Equal(AiAgentState.Working, After(1));
        Reply(60);
        Assert.Equal(AiAgentState.Working, After(2));
        Assert.Equal(AiAgentState.Idle, After(5));
        Assert.Equal(Start, _log.TurnStartedAt);
    }

    [Fact]
    public void TheStepIsTheNewestToolThatStillRuns()
    {
        Assert.Equal(AiAgentStep.Unknown, _log.Step);
        Prompt();
        Assert.Equal(AiAgentStep.Thinking, _log.Step);
        Tool("Read", "a");
        Tool("Bash", "b");
        Assert.Equal(AiAgentStep.Running, _log.Step);
        Result(id: "b");
        Assert.Equal(AiAgentStep.Reading, _log.Step);
        Result(id: "a");
        Assert.Equal(AiAgentStep.Thinking, _log.Step);
        Tool("mcp__x__y", "c");
        Assert.Equal(AiAgentStep.Unknown, _log.Step);
        Reply();
        Assert.Equal(AiAgentStep.Unknown, _log.Step);
    }

    [Fact]
    public void ALongCommandIsWork_NotAQuestionAndNotTheEnd()
    {
        Prompt();
        Tool();
        Assert.Equal(AiAgentState.Working, After(30));
        Assert.Equal(AiAgentState.Working, After(600));
        Assert.Equal(AiAgentState.Working, After(7200, ClaudeSessionStatus.Busy));
        Assert.Equal(AiAgentState.Stopped, After(1000));   // silent for too long without a status: given up on, not "finished"
    }

    [Theory]
    [InlineData("AskUserQuestion")]
    [InlineData("ExitPlanMode")]
    public void AQuestionWaitsForTheUser_UntilItIsAnswered(string tool)
    {
        Prompt();
        Tool(tool);
        Assert.Equal(AiAgentState.WaitingForInput, After(0));
        Result();
        Assert.Equal(AiAgentState.Working, After(0));
    }

    [Fact]
    public void APermissionRequestIsKnownFromTheStatus()
    {
        Prompt();
        Tool();
        Assert.Equal(AiAgentState.WaitingForInput, After(1, ClaudeSessionStatus.Waiting));
    }

    [Fact]
    public void AJobOfThisRequestHoldsTheEndBack_AndItsReturnIsTheSameRequest()
    {
        Prompt();
        Tool();
        Background("b1");
        Reply();
        Assert.Equal(AiAgentState.Background, After(60));
        Assert.Equal(AiAgentState.Background, After(60, ClaudeSessionStatus.Idle, 1));

        Line("queue-operation", "\"operation\":\"enqueue\",\"content\":\"<task-id>b1</task-id>\"", 300);
        Assert.Equal(AiAgentState.Working, After(1));
        JobEnded("b1", 0);
        Assert.Equal(AiAgentState.Working, After(1));
        Reply();
        Assert.Equal(AiAgentState.Idle, After(5));
        Assert.Equal(Start, _log.TurnStartedAt);
    }

    [Fact]
    public void AServerLeftRunning_HoldsBackOnlyTheRequestThatStartedIt_AndNotForever()
    {
        Prompt();
        Tool();
        Background("server");
        Reply();
        Assert.Equal(AiAgentState.Background, After(60));
        Assert.Equal(AiAgentState.Idle, After(31 * 60));

        Prompt(120);
        Reply(20);
        Assert.Equal(AiAgentState.Idle, After(5));
    }

    [Fact]
    public void AJobThatEndsWhileTheAgentWorks_IsSeenInTheQueueAndInTheAttachment()
    {
        Prompt();
        Tool();
        Background("b1");
        Background("b2");
        Line("queue-operation", "\"operation\":\"enqueue\",\"content\":\"<task-id>b1</task-id>\"");
        Line("attachment", "\"attachment\":{\"type\":\"queued_command\",\"commandMode\":\"task-notification\",\"prompt\":\"<task-id>b2</task-id>\"}");
        Reply();
        Assert.Equal(AiAgentState.Idle, After(5));
    }

    [Fact]
    public void ACanceledRequestIsStopped_AndAnIdleStatusEndsAnUnfinishedOne()
    {
        Prompt();
        Tool();
        Assert.Equal(AiAgentState.Working, After(10, ClaudeSessionStatus.Idle, -5));   // an "idle" from before the request
        Assert.Equal(AiAgentState.Stopped, After(10, ClaudeSessionStatus.Idle, 5));
        Line("user", "\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"[Request interrupted by user]\"}]}");
        Assert.Equal(AiAgentState.Stopped, After(0));
    }

    [Fact]
    public void AnErrorIsAFailure()
    {
        Prompt();
        Line("assistant", "\"isApiErrorMessage\":true,\"error\":\"rate_limit\",\"message\":{\"stop_reason\":\"stop_sequence\",\"content\":[]}");
        Assert.Equal(AiAgentState.Failed, After(0));
        Assert.True(_log.HitUsageLimit);
        Prompt(10);
        Assert.False(_log.HitUsageLimit);
    }

    [Fact]
    public void WhatIsNotPartOfTheConversationChangesNothing()
    {
        Prompt();
        Reply();
        Line("user", "\"isSidechain\":true,\"message\":{\"content\":\"helper\"}");
        Line("user", "\"isMeta\":true,\"message\":{\"content\":\"note\"}");
        Line("user", "\"isCompactSummary\":true,\"message\":{\"content\":\"summary\"}");
        Line("api-request", "\"x\":{\"type\":\"user\",\"message\":{\"content\":\"go\"}}");
        _log.Read("not json \"type\":\"user\"");
        _log.Read("{\"type\":\"user\",\"message\":5}");
        _log.Read("{\"type\":\"custom-title\",\"customTitle\":\"My chat\"}");
        Assert.Equal(AiAgentState.Idle, After(5));
        Assert.Equal("My chat", _log.Title);
    }
}
