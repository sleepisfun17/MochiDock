using MochiDock.Core;

namespace MochiDock.ViewModels;

/// <summary>The running AI agents as the capsule, the session list and the desktop companion show them.</summary>
public partial class MainViewModel
{
    // Null until the first agent is seen.
    private AgentDismissals? _agentDismissals;
    private IReadOnlyList<AiAgentSession>? _agentsSeen;
    private IReadOnlyList<AiAgentSession>? _agentSessions;
    private AgentsBubbleState? _agentsBubble;

    /// <summary>Those that work or wait, without the dismissed ones; the one that needs the user first.</summary>
    public IReadOnlyList<AiAgentSession> AgentSessions => _agentSessions ?? [];
    public AgentsBubbleState AgentsBubbleState => _agentsBubble ?? AgentsBubbleState.Idle;

    public AgentIndicatorStyle AgentIndicatorStyle
    {
        get => AgentsBubble.ParseStyle(_settings.AgentIndicatorStyle);
        set { UpdateSettings(x => x.AgentIndicatorStyle = value.ToString()); NotifyAgentIndicator(); }
    }

    /// <summary>Also show the bubble at the desktop companion.</summary>
    public bool AgentsBubbleOnCompanion
    {
        get => _settings.AgentsBubbleOnCompanion;
        set { UpdateSettings(x => x.AgentsBubbleOnCompanion = value); NotifyAgentIndicator(); }
    }

    public bool IsAgentsBubbleVisible => AgentIndicatorStyle == AgentIndicatorStyle.Bubble && AgentsBubbleState.Mode != AgentsBubbleMode.Idle && !IsGamingSessionActive;
    /// <summary>"needs you" takes the place of the weather or prayer badge beside the clock.</summary>
    private bool IsAgentAskingBesideClock => IsAgentsBubbleVisible && AgentsBubbleState.Mode == AgentsBubbleMode.NeedsInput && !IsPomodoroInMainPill;
    public bool IsAgentsBubbleOnCompanionVisible => IsAgentsBubbleVisible && AgentsBubbleOnCompanion && _settings.EnableDesktopCompanion;

    public void DismissAgentSession(AiAgentSession session)
    {
        (_agentDismissals ??= new()).Dismiss(session);
        ShowAgentSessions(_agentsSeen ?? []);
    }

    private void ShowAgentSessions(IReadOnlyList<AiAgentSession> sessions)
    {
        _agentsSeen = sessions;
        _agentSessions = AgentsBubble.Order((_agentDismissals ??= new()).Filter(sessions));
        _agentsBubble = AgentsBubble.Build(_agentSessions);
        OnPropertyChanged(nameof(AgentSessions));
        NotifyAgentIndicator();
    }

    private void NotifyAgentIndicator()
    {
        foreach (string name in AgentIndicatorProperties) OnPropertyChanged(name);
    }

    // IsAgentsBubbleVisible comes last: the window lays out the capsule on it.
    private static readonly string[] AgentIndicatorProperties =
    [
        nameof(AgentIndicatorStyle), nameof(AgentsBubbleOnCompanion), nameof(AgentsBubbleState), nameof(IsAiAgentWorking), nameof(IsAiAgentWaiting),
        nameof(IsWeatherInMainPill), nameof(IsBothPomodoroAndWeatherInMainPill), nameof(IsPrayerBesideClock), nameof(IsRestingClockPill), nameof(IsAgentsBubbleVisible),
    ];
}
