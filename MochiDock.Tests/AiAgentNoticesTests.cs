using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class AiAgentNoticesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private static AiAgentSession Session(AiAgentState state, string id = "s1", string project = "MochiDock", string provider = "claude") =>
        new(id, provider, provider == "claude" ? "Claude Code" : "Codex", project, "ended with an error", state, Now) { Title = "Chat " + id };

    private static AiAgentTransition Change(AiAgentTransitionKind kind, string id = "s1", string project = "MochiDock", string provider = "claude", int seconds = 720) =>
        new(kind, Session(AiAgentState.Idle, id, project, provider), TimeSpan.FromSeconds(seconds));

    private static AiAgentTransitionKind? Step(AiAgentState? before, AiAgentState? after)
    {
        var policy = new AiAgentTransitionPolicy();
        policy.Evaluate(before is { } b ? [Session(b)] : [], Now);
        return policy.Evaluate(after is { } a ? [Session(a)] : [], Now.AddMinutes(1)).SingleOrDefault()?.Kind;
    }

    [Theory]
    [InlineData(AiAgentState.Working, AiAgentState.Idle, AiAgentTransitionKind.Finished)]
    [InlineData(AiAgentState.WaitingForInput, AiAgentState.Idle, AiAgentTransitionKind.Finished)]
    [InlineData(AiAgentState.Working, AiAgentState.WaitingForInput, AiAgentTransitionKind.NeedsInput)]
    [InlineData(null, AiAgentState.WaitingForInput, AiAgentTransitionKind.NeedsInput)]
    [InlineData(AiAgentState.Working, AiAgentState.Failed, AiAgentTransitionKind.Failed)]
    [InlineData(AiAgentState.Working, AiAgentState.Background, null)]
    [InlineData(AiAgentState.Background, AiAgentState.Working, null)]
    [InlineData(AiAgentState.Background, AiAgentState.Idle, null)]
    [InlineData(AiAgentState.Working, AiAgentState.Stopped, null)]
    [InlineData(AiAgentState.Working, null, null)]
    [InlineData(null, AiAgentState.Idle, null)]
    public void OnlyARealEndIsAnnounced(AiAgentState? before, AiAgentState? after, AiAgentTransitionKind? expected) =>
        Assert.Equal(expected, Step(before, after));

    [Fact]
    public void WhatWasThereAtLaunchIsNotAnnounced() =>
        Assert.Empty(new AiAgentTransitionPolicy().Evaluate([Session(AiAgentState.WaitingForInput)], Now));

    [Fact]
    public void AShortAnswerIsNotTold_ButAQuestionAlwaysIs()
    {
        Assert.False(AiAgentNotices.IsWorthTelling(Change(AiAgentTransitionKind.Finished, seconds: 9)));
        Assert.True(AiAgentNotices.IsWorthTelling(Change(AiAgentTransitionKind.Finished, seconds: 10)));
        Assert.True(AiAgentNotices.IsWorthTelling(Change(AiAgentTransitionKind.NeedsInput, seconds: 1)));
    }

    [Fact]
    public void ANoticeNamesTheProject_AndKeepsTheChatTitleForTheToolTip()
    {
        var done = AiAgentNotices.Build([Change(AiAgentTransitionKind.Finished)])!;
        Assert.Equal(("Claude Code finished", "MochiDock · worked 12 min", "Chat s1", NoticeTone.Good, 8), (done.Title, done.Detail, done.ToolTip, done.Tone, done.Seconds));
        Assert.Equal("Worked 12 min", AiAgentNotices.Build([Change(AiAgentTransitionKind.Finished, project: "")])!.Detail);

        var asks = AiAgentNotices.Build([Change(AiAgentTransitionKind.NeedsInput)])!;
        Assert.Equal(("Claude Code needs you", "MochiDock · waiting for your answer", NoticeTone.Attention, 15), (asks.Title, asks.Detail, asks.Tone, asks.Seconds));

        var failed = AiAgentNotices.Build([Change(AiAgentTransitionKind.Failed)])!;
        Assert.Equal(("Claude Code stopped", "MochiDock · ended with an error", NoticeTone.Problem), (failed.Title, failed.Detail, failed.Tone));
    }

    [Fact]
    public void SeveralAgentsAreCounted_AndTheOneThatWaitsGoesFirst()
    {
        var one = Change(AiAgentTransitionKind.Finished, "a", "One");
        var two = Change(AiAgentTransitionKind.Finished, "b", "Two", "codex");
        var three = Change(AiAgentTransitionKind.Finished, "c", "Three");
        var both = AiAgentNotices.Build([one, two])!;
        Assert.Equal(("2 agents finished", "One, Two", ""), (both.Title, both.Detail, both.ProviderId));
        Assert.Equal("claude", AiAgentNotices.Build([one, three])!.ProviderId);
        Assert.Equal("One, Two and 1 more", AiAgentNotices.Build([one, two, three])!.Detail);

        Assert.Equal("Codex needs you", AiAgentNotices.Build([one, Change(AiAgentTransitionKind.NeedsInput, "b", "Two", "codex")])!.Title);
        // The same session asked first and finished later: only the end counts.
        Assert.Equal("Claude Code finished", AiAgentNotices.Build([Change(AiAgentTransitionKind.NeedsInput, "a"), one])!.Title);
        Assert.Null(AiAgentNotices.Build([]));
    }

    [Theory]
    [InlineData(12, "12 s")]
    [InlineData(89, "1 min")]
    [InlineData(3600, "1 h")]
    [InlineData(3900, "1 h 5 min")]
    public void DurationsAreShort(int seconds, string expected) => Assert.Equal(expected, AiAgentNotices.Duration(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[]}", 1, AiAgentState.Idle)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"ask_question\"}]}", 2, AiAgentState.WaitingForInput)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"ask_question\"}]}\n{\"type\":\"GENERIC\"}", 2, AiAgentState.Working)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"run_command\"}]}", 300, AiAgentState.Working)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"tool_calls\":[{\"name\":\"run_command\"}]}", 1000, AiAgentState.Stopped)]
    [InlineData("{\"type\":\"USER_INPUT\"}", 120, AiAgentState.Working)]
    [InlineData("{\"type\":\"PLANNER_RESPONSE\",\"status\":\"ERROR\"}", 1, AiAgentState.Failed)]
    [InlineData("half a line", 1, null)]
    public void AntigravityStepsAreRead(string tail, int quietSeconds, AiAgentState? expected) =>
        Assert.Equal(expected, AiAgentTransitionPolicy.ClassifyAntigravityTail(tail, TimeSpan.FromSeconds(quietSeconds)));

    [Theory]
    [InlineData("Back online · was down 2 min", "Back online", "was down 2 min")]
    [InlineData("A · B · C", "A", "B · C")]
    [InlineData("One line", "One line", "")]
    [InlineData(null, "", "")]
    public void ANoticeIsSplitIntoTwoLines(string? text, string title, string detail) =>
        Assert.Equal((title, detail), CapsuleNoticePolicy.Lines(text));
}
