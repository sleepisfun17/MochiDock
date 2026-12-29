using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class DashboardAgentListTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private static AiAgentSession Session(string id, AiAgentState state, double minutes = 5) =>
        new(id, "claude", "Claude Code", "MochiDock", "", state, Now.AddMinutes(-minutes)) { Title = "Secret plan", Step = AiAgentStep.Editing };

    private static AiAgentTransition Ended(string id, AiAgentTransitionKind kind = AiAgentTransitionKind.Finished, double seconds = 60) =>
        new(kind, Session(id, kind == AiAgentTransitionKind.Failed ? AiAgentState.Failed : AiAgentState.Idle), TimeSpan.FromSeconds(seconds));

    [Fact]
    public void AsksComeFirstThenWorkThenWhatEnded()
    {
        var recent = new RecentAgents();
        recent.Note([Ended("done"), Ended("broken", AiAgentTransitionKind.Failed)], Now);
        var agents = DashboardAgentList.Build(
            [Session("work", AiAgentState.Working), Session("ask", AiAgentState.WaitingForInput, 1), Session("job", AiAgentState.Background, 2)], recent.At(Now));

        Assert.Equal((1, 2), (agents.Waiting, agents.Working));
        Assert.Equal(["NeedsInput", "Working", "Background", "Failed", "Finished"], agents.Sessions.Select(s => s.State));
        Assert.Equal(["Needs input", "Editing", "Background job", "Stopped", "Finished"], agents.Sessions.Select(s => s.Status));
        Assert.Equal("2026-12-30T11:55:00Z", agents.Sessions[1].Since);
        Assert.Null(agents.Sessions[1].Ended);
        Assert.Equal("2026-12-30T12:00:00Z", agents.Sessions[3].Ended);
    }

    [Fact]
    public void TitlesAndPathsAreNeverSent()
    {
        var session = Session(@"claude:C:\Users\me\.claude\projects\x.jsonl", AiAgentState.Working);
        string line = DashboardProtocol.Serialize(new DashboardState(new DashboardMedia(false, "", "", "", 0, 0, null),
            new DashboardSystem(null, null, null, null, null, null), new DashboardStatus("Media", 0, ""), Agents: DashboardAgentList.Build([session], [])));
        Assert.DoesNotContain("Secret", line);
        Assert.DoesNotContain("Users", line);
        Assert.Contains("\"agents\":{\"waiting\":0,\"working\":1,\"sessions\":[{\"id\":\"" + DashboardAgentList.IdOf(session) + "\",\"providerId\":\"claude\"", line);
    }

    [Fact]
    public void AnEndedAgentLeavesAfterAWhileOrWhenItWorksAgain()
    {
        var recent = new RecentAgents();
        recent.Note([Ended("a"), Ended("b"), Ended("c")], Now);
        recent.Follow([Session("A", AiAgentState.Working), Session("b", AiAgentState.Idle)]);
        recent.Forget(Session("c", AiAgentState.Idle));
        Assert.Equal("b", Assert.Single(recent.At(Now)).Session.SessionId);
        Assert.Single(recent.At(Now + RecentAgents.KeepFor - TimeSpan.FromSeconds(1)));
        Assert.Empty(recent.At(Now + RecentAgents.KeepFor));
    }

    [Fact]
    public void QuickAnswersAreNotKeptAndEachSessionCountsOnce()
    {
        var recent = new RecentAgents();
        recent.Note([Ended("quick", seconds: 3)], Now);
        recent.Note([Ended("a")], Now);
        recent.Note([Ended("a", AiAgentTransitionKind.Failed)], Now);
        Assert.True(Assert.Single(recent.At(Now)).Failed);
        recent.Note([new(AiAgentTransitionKind.NeedsInput, Session("a", AiAgentState.WaitingForInput), TimeSpan.Zero)], Now);
        Assert.Empty(recent.At(Now));
    }

    [Fact]
    public void ActionsNameASession()
    {
        Assert.Equal((true, "1f3a"), DashboardAgentList.Target("agent:open:1f3a"));
        Assert.Equal((false, "1f3a"), DashboardAgentList.Target("Agent:Dismiss: 1f3a"));
        Assert.Null(DashboardAgentList.Target("agent:open:"));
        Assert.Null(DashboardAgentList.Target("show:AiUsage"));
    }

    [Fact]
    public void AtMostEightAreSent() =>
        Assert.Equal(DashboardAgentList.MaxSessions, DashboardAgentList.Build([.. Enumerable.Range(0, 12).Select(i => Session($"s{i}", AiAgentState.Working))], []).Sessions.Count);
}
