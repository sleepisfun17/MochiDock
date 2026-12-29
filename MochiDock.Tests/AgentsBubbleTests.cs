using MochiDock.Core;

namespace MochiDock.Tests;

public sealed class AgentsBubbleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private static AiAgentSession Session(string provider, AiAgentState state, string id = "", double minutes = 5) =>
        new(id.Length > 0 ? id : provider, provider, provider switch { "claude" => "Claude Code", "codex" => "Codex", "cursor" => "Cursor", _ => "Antigravity" },
            "", "", state, Now.AddMinutes(-minutes));

    [Fact]
    public void NoActiveSessionIsIdle()
    {
        Assert.Same(AgentsBubbleState.Idle, AgentsBubble.Build([]));
        Assert.Same(AgentsBubbleState.Idle, AgentsBubble.Build([Session("claude", AiAgentState.Idle), Session("codex", AiAgentState.Stopped), Session("cursor", AiAgentState.Failed)]));
    }

    [Fact]
    public void LabelsNameOneAgentAndCountSeveral()
    {
        Assert.Equal("Claude · working", AgentsBubble.Build([Session("claude", AiAgentState.Working)]).Label);
        Assert.Equal("Codex · working", AgentsBubble.Build([Session("codex", AiAgentState.Background)]).Label);
        Assert.Equal("2 working", AgentsBubble.Build([Session("claude", AiAgentState.Working, "a"), Session("claude", AiAgentState.Working, "b")]).Label);
        Assert.Equal("Claude · needs you", AgentsBubble.Build([Session("claude", AiAgentState.WaitingForInput)]).Label);
        Assert.Equal("2 need you", AgentsBubble.Build([Session("claude", AiAgentState.WaitingForInput), Session("codex", AiAgentState.WaitingForInput)]).Label);
    }

    [Fact]
    public void NeedsInputOverridesWorking()
    {
        var state = AgentsBubble.Build([Session("claude", AiAgentState.Working), Session("cursor", AiAgentState.Working), Session("codex", AiAgentState.WaitingForInput, minutes: 1)]);
        Assert.Equal(AgentsBubbleMode.NeedsInput, state.Mode);
        Assert.Equal(NoticeTone.Attention, state.Tone);
        Assert.Equal("1 needs you · 2 working", state.Label);
        Assert.Equal("codex", state.ProviderIds[0]);
        Assert.Equal(NoticeTone.Good, AgentsBubble.Build([Session("claude", AiAgentState.Working)]).Tone);
    }

    [Fact]
    public void IconsAreOnePerProviderAndAtMostThree()
    {
        var state = AgentsBubble.Build([
            Session("claude", AiAgentState.Working, "a", 9), Session("claude", AiAgentState.Working, "b", 8), Session("codex", AiAgentState.Working, minutes: 7),
            Session("cursor", AiAgentState.Working, minutes: 6), Session("antigravity", AiAgentState.Working, minutes: 5)]);
        Assert.Equal(["claude", "codex", "cursor"], state.ProviderIds);
        Assert.Equal("5 working", state.Label);
    }

    [Fact]
    public void PopsOnlyWhenOneMoreAsks()
    {
        var working = AgentsBubble.Build([Session("claude", AiAgentState.Working)]);
        var one = AgentsBubble.Build([Session("claude", AiAgentState.WaitingForInput)]);
        Assert.True(AgentsBubble.ShouldPop(working, one));
        Assert.False(AgentsBubble.ShouldPop(one, one));
        Assert.False(AgentsBubble.ShouldPop(one, working));
    }

    [Theory]
    [InlineData(0.5, "30 s")]
    [InlineData(12, "12 min")]
    [InlineData(65, "1 h 5 min")]
    [InlineData(-3, "1 s")]   // a clock that runs behind
    public void ElapsedIsTheAgeOfTheRequest(double minutes, string text) =>
        Assert.Equal(text, AgentsBubble.Elapsed(Session("claude", AiAgentState.Working, minutes: minutes), Now));

    [Fact]
    public void WaitingAndStaleSessionsCanBeDismissed()
    {
        Assert.True(AgentsBubble.CanDismiss(Session("claude", AiAgentState.WaitingForInput, minutes: 0), Now));
        Assert.False(AgentsBubble.CanDismiss(Session("claude", AiAgentState.Working, minutes: 29), Now));
        Assert.True(AgentsBubble.CanDismiss(Session("claude", AiAgentState.Working, minutes: 30), Now));
    }

    [Fact]
    public void ADismissedSessionStaysAwayUntilItChanges()
    {
        var asks = Session("claude", AiAgentState.WaitingForInput);
        var other = Session("codex", AiAgentState.Working);
        var dismissals = new AgentDismissals();
        dismissals.Dismiss(asks);
        Assert.Equal([other], dismissals.Filter([asks, other]));
        Assert.Equal([other], dismissals.Filter([asks, other]));
        Assert.Equal(2, dismissals.Filter([asks with { State = AiAgentState.Working }, other]).Count);
        Assert.Equal(2, dismissals.Filter([asks, other]).Count);   // it asks again

        dismissals.Dismiss(asks);
        Assert.Single(dismissals.Filter([asks with { SinceUtc = Now }]));   // a new request
        dismissals.Dismiss(asks);
        Assert.Empty(dismissals.Filter([]));
        Assert.Single(dismissals.Filter([asks]));   // it was over in between
    }

    [Fact]
    public void TheBubbleTakesOverOnlyTheNeedsYouNotice()
    {
        AiAgentTransition[] all = [.. Enum.GetValues<AiAgentTransitionKind>().Select(k => new AiAgentTransition(k, Session("claude", AiAgentState.Working), TimeSpan.FromMinutes(1)))];
        Assert.Equal([AiAgentTransitionKind.Finished, AiAgentTransitionKind.Failed], AgentsBubble.NotToldByBubble(all, true).Select(t => t.Kind));
        Assert.Equal(3, AgentsBubble.NotToldByBubble(all, false).Count);
    }

    [Theory]
    [InlineData("Off", AgentIndicatorStyle.Off)]
    [InlineData("dot", AgentIndicatorStyle.Dot)]
    [InlineData("Bubble", AgentIndicatorStyle.Bubble)]
    [InlineData("7", AgentIndicatorStyle.Bubble)]
    [InlineData("", AgentIndicatorStyle.Bubble)]
    [InlineData(null, AgentIndicatorStyle.Bubble)]
    public void UnknownStylesAreTheDefault(string? text, AgentIndicatorStyle style) => Assert.Equal(style, AgentsBubble.ParseStyle(text));

    [Fact]
    public void SubjectJoinsWhatIsKnown()
    {
        var session = Session("claude", AiAgentState.Working);
        Assert.Equal("", AgentsBubble.Subject(session));
        Assert.Equal("Fix the clock", AgentsBubble.Subject(session with { Title = "Fix the clock" }));
        Assert.Equal("MochiDock · Fix the clock", AgentsBubble.Subject(session with { SessionName = "MochiDock", Title = "Fix the clock" }));
    }

    [Fact]
    public void TheCapsuleSaysWhoAsks_ElseWhatIsDone()
    {
        var state = AgentsBubble.Build([Session("claude", AiAgentState.Working), Session("codex", AiAgentState.WaitingForInput)]);
        Assert.Equal("needs you", AgentsBubble.CapsuleLabel(state));
        Assert.Equal(["codex"], state.WaitingProviderIds);
        Assert.Equal("2 need you", AgentsBubble.CapsuleLabel(AgentsBubble.Build([Session("claude", AiAgentState.WaitingForInput, "a"), Session("claude", AiAgentState.WaitingForInput, "b")])));
        Assert.Equal("needs you", AgentsBubble.CapsuleLabel(state, AiAgentStep.Editing));
        Assert.Equal(AiAgentStep.Unknown, state.Step);

        var edits = Session("claude", AiAgentState.Working) with { Step = AiAgentStep.Editing };
        var one = AgentsBubble.Build([edits]);
        Assert.Equal("", AgentsBubble.CapsuleLabel(one));
        Assert.Equal("Editing", AgentsBubble.CapsuleLabel(one, one.Step));
        Assert.Equal("Editing", AgentsBubble.Badge(edits));
        Assert.Equal("Working", AgentsBubble.CapsuleLabel(AgentsBubble.Build([Session("cursor", AiAgentState.Working)]), AiAgentStep.Unknown));
        var two = AgentsBubble.Build([edits, Session("codex", AiAgentState.Working)]);
        Assert.Equal((AiAgentStep.Unknown, "2 working"), (two.Step, AgentsBubble.CapsuleLabel(two, two.Step)));
        Assert.Equal("", AgentsBubble.CapsuleLabel(AgentsBubbleState.Idle, AiAgentStep.Thinking));
    }

    [Fact]
    public void BesideMochiTheLogoBalancesTheWeatherAndTheClockStaysCentered()
    {
        var without = CapsuleClockLayout.Compute(33, 22, 40);
        var with = CapsuleAgentsSlot.BesideMochi(33, 22, 15, 40, CapsuleClockAlignment.EqualEdges, 2.4);
        Assert.Equal(40, CapsuleAgentsSlot.RightWidth(without), 6);
        Assert.Equal(with.LeftColumn, with.RightColumn);
        Assert.Equal(10, with.PillWidth - without.PillWidth, 6);
        // Across from a wide prayer badge there is room already.
        Assert.Equal(CapsuleClockLayout.Compute(33, 22, 90).PillWidth, CapsuleAgentsSlot.BesideMochi(33, 22, 15, 90, CapsuleClockAlignment.EqualEdges, 2.4).PillWidth);
    }

    [Fact]
    public void WithoutMochiTheLogoIsTheLeftItem()
    {
        var layout = CapsuleAgentsSlot.BesideMochi(33, 0, 15, 40, CapsuleClockAlignment.EqualEdges, 2.4);
        Assert.Equal(layout.LeftGap, layout.RightGap, 6);
        Assert.Equal(12, layout.LeftGap, 6);
    }

    [Theory]
    [InlineData(15, 48, 0)]     // one logo fits where the music bars were, so the capsule keeps its width
    [InlineData(28, 48, 0)]
    [InlineData(27, 48, 0)]     // one logo and the dot of "needs you"
    [InlineData(41, 61, 26)]    // three: both sides grow, so the lyric stays centered
    public void WhileASongPlaysTheLogosTakeThePlaceOfTheBars(double logos, double side, double extra) =>
        Assert.Equal(new CapsuleAgentsSides(side, side, extra), CapsuleAgentsSlot.InBarsPlace(logos));

    [Theory]
    [InlineData(22, 15, 48, 260, 65, 65, 0)]        // the timer has room enough: the capsule keeps its width
    [InlineData(22, 41, 48, 260, 91, 91, 26)]
    [InlineData(22, 41, 102, 308, 102, 102, 0)]     // beside the weather
    [InlineData(0, 15, 48, 226, 48, 48, 0)]         // without Mochi
    [InlineData(0, 41, 48, 226, 61, 61, 0)]
    [InlineData(0, 15, 102, 220, 48, 102, 34)]      // without Mochi the weather's wide column is not mirrored
    public void TheFocusTimerStaysCenteredBesideTheLogos(double mochi, double logos, double rightColumn, double capsule, double left, double right, double extra) =>
        Assert.Equal(new CapsuleAgentsSides(left, right, extra), CapsuleAgentsSlot.BesideFocusTimer(mochi, logos, rightColumn, 90, 14, capsule));

    [Theory]
    [InlineData(15, 48, 0, 16.5)]    // fits in the empty column beside the clock
    [InlineData(41, 48, 17, 12)]
    [InlineData(15, 12, 27, 12)]
    public void AtTheRimEmptySpaceIsUsedFirst(double content, double free, double extra, double margin) =>
        Assert.Equal(new CapsuleAgentsSlot(extra, margin), CapsuleAgentsSlot.AtRim(content, free));

    [Theory]
    [InlineData(170, 0)]
    [InlineData(180, 10)]
    [InlineData(194.5, 25)]
    [InlineData(209, 25)]     // the swell under the pointer
    [InlineData(125, 0)]
    public void TheLogosTakeOnlyTheWidthThatIsThere(double capsule, double reserve) => Assert.Equal(reserve, CapsuleAgentsSlot.Reserve(25, capsule, 170));
}

public sealed class AgentWindowMatchTests
{
    private static AiAgentSession Session(string provider, string project = "", string title = "", string id = "s") =>
        new(id, provider, provider, project, "", AiAgentState.Working, DateTimeOffset.UnixEpoch) { Title = title };

    [Fact]
    public void TheProgramThatStartedTheAgentWins_AndTheTitleChoosesItsWindow()
    {
        DesktopWindow[] windows = [new(1, 10, "Code", "Other - Visual Studio Code"), new(2, 10, "Code", "a.cs - MochiDock - Visual Studio Code"), new(3, 20, "claude", "Claude")];
        Assert.Equal(2, AgentWindowMatch.Pick(Session("claude", "MochiDock"), windows, [99, 10]));
        Assert.Equal(1, AgentWindowMatch.Pick(Session("claude", "Unknown"), windows, [99, 10]));
    }

    [Fact]
    public void ExplorerIsNeverTheHost() =>
        Assert.Null(AgentWindowMatch.Pick(Session("claude", "MochiDock"), [new(1, 10, "explorer", "MochiDock")], [10]));

    [Fact]
    public void WithoutAProcessATitleThatNamesTheProjectBeatsTheToolsOwnWindow()
    {
        DesktopWindow[] windows = [new(1, 10, "Codex", "Codex"), new(2, 20, "WindowsTerminal", "codex: MochiDock")];
        Assert.Equal(2, AgentWindowMatch.Pick(Session("codex", "MochiDock"), windows, []));
        Assert.Equal(1, AgentWindowMatch.Pick(Session("codex", "Elsewhere"), windows, []));
    }

    [Fact]
    public void NoGuessWhenNothingFits()
    {
        DesktopWindow[] windows = [new(1, 10, "chrome", "MochiDock - GitHub"), new(2, 20, "WindowsTerminal", "pwsh"), new(3, 30, "Code", "MochiDockTools - Visual Studio Code")];
        Assert.Null(AgentWindowMatch.Pick(Session("codex", "MochiDock"), windows, []));
    }

    [Fact]
    public void T3CodeSessionsAreInT3Code()
    {
        DesktopWindow[] windows = [new(1, 10, "Antigravity", "Antigravity"), new(2, 20, "T3 Code (Beta)", "T3 Code (Beta)")];
        Assert.Equal(2, AgentWindowMatch.Pick(Session("antigravity", id: @"antigravity:C:\Users\me\.t3\userdata\x\transcript.jsonl"), windows, []));
        Assert.Equal(1, AgentWindowMatch.Pick(Session("antigravity"), windows, []));
    }
}
