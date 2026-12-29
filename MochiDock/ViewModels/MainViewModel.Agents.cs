using System.Windows.Threading;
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
    private AgentStepHold? _agentStepHold;
    private AiAgentStep _agentStep;
    private DispatcherTimer? _agentStepTimer;   // a newer step waits for its turn

    /// <summary>Those that work or wait, without the dismissed ones; the one that needs the user first.</summary>
    public IReadOnlyList<AiAgentSession> AgentSessions => _agentSessions ?? [];
    public AgentsBubbleState AgentsBubbleState => _agentsBubble ?? AgentsBubbleState.Idle;

    public AgentIndicatorStyle AgentIndicatorStyle
    {
        get => AgentsBubble.ParseStyle(_settings.AgentIndicatorStyle);
        set { UpdateSettings(x => x.AgentIndicatorStyle = value.ToString()); SyncAiAgentActivityService(); NotifyAgentIndicator(); }
    }

    internal void SyncAiAgentActivityService()
    {
        bool needed = AgentIndicatorStyle != AgentIndicatorStyle.Off || _settings.EnableAiUsageAlerts || _settings.ShowAiUsageTab || _externalAgentsConsumer;
        if (needed) _aiAgentActivityService.Start();
        else _aiAgentActivityService.Stop();
    }

    private readonly RecentAgents _recentAgents = new();
    private bool _externalAgentsConsumer;

    /// <summary>A dashboard client (the local dashboard pipe) shows the agents, so they are watched also while MochiDock itself shows none.</summary>
    public bool HasExternalAgentsConsumer
    {
        get => _externalAgentsConsumer;
        set
        {
            if (_externalAgentsConsumer == value) return;
            _externalAgentsConsumer = value;
            SyncAiAgentActivityService();
        }
    }

    internal DashboardAgents AgentsForDashboard() => DashboardAgentList.Build(AgentSessions, _recentAgents.At(DateTimeOffset.UtcNow));

    /// <summary>A tap on an agent in a dashboard: shows its window, or takes it off the list. Returns null on success or the error for the ack.</summary>
    internal async Task<string?> RunAgentActionAsync(bool open, string id)
    {
        var ended = _recentAgents.At(DateTimeOffset.UtcNow).Select(e => e.Session).ToList();
        if (AgentSessions.Concat(ended).FirstOrDefault(s => DashboardAgentList.IdOf(s).Equals(id, StringComparison.OrdinalIgnoreCase)) is not { } session) return "unknown agent";
        bool shown = !open || await Services.AgentWindowFocus.ShowAsync(session, fromOutside: true);
        // One that ended has been seen now, also when its window is gone.
        _recentAgents.Forget(session);
        if (!open && session.IsActive) DismissAgentSession(session);
        return shown ? null : "window not found";
    }

    /// <summary>Say in the capsule what the working agent does.</summary>
    public bool ShowAgentStatusInCapsule
    {
        get => _settings.ShowAgentStatusInCapsule;
        set { UpdateSettings(x => x.ShowAgentStatusInCapsule = value); NotifyAgentIndicator(); }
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
    /// <summary>"Thinking" takes the place of the weather beside the clock. A prayer badge stays, and so does anything else that is in the capsule.</summary>
    private bool IsAgentStatusBesideClock => IsAgentsBubbleVisible && AgentsBubbleState.Mode == AgentsBubbleMode.Working && ShowAgentStatusInCapsule &&
        !IsPomodoroInMainPill && !IsStatsShownInCapsule;
    /// <summary>The words for the resting capsule: "needs you", or what the agents do when that is turned on.</summary>
    public string AgentCapsuleWords => AgentsBubble.CapsuleLabel(AgentsBubbleState, ShowAgentStatusInCapsule ? _agentStep : null);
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
        HoldAgentStep(_agentsBubble);
        OnPropertyChanged(nameof(AgentSessions));
        NotifyAgentIndicator();
    }

    private void HoldAgentStep(AgentsBubbleState state)
    {
        _agentStepTimer?.Stop();
        var hold = _agentStepHold ??= new();
        if (state is not { Waiting: 0, Working: 1 }) { hold.Reset(); _agentStep = AiAgentStep.Unknown; return; }
        (_agentStep, var again) = hold.Next(state.Step, DateTimeOffset.UtcNow);
        if (again is not { } wait) return;
        if (_agentStepTimer is null)
        {
            _agentStepTimer = new DispatcherTimer();
            _agentStepTimer.Tick += (_, _) => { HoldAgentStep(AgentsBubbleState); NotifyAgentIndicator(); };
        }
        _agentStepTimer.Interval = wait;
        _agentStepTimer.Start();
    }

    private void NotifyAgentIndicator()
    {
        foreach (string name in AgentIndicatorProperties) OnPropertyChanged(name);
    }

    // IsAgentsBubbleVisible comes last: the window lays out the capsule on it.
    private static readonly string[] AgentIndicatorProperties =
    [
        nameof(AgentIndicatorStyle), nameof(ShowAgentStatusInCapsule), nameof(AgentsBubbleOnCompanion), nameof(AgentsBubbleState), nameof(AgentCapsuleWords), nameof(IsAiAgentWorking), nameof(IsAiAgentWaiting),
        nameof(IsWeatherInMainPill), nameof(IsBothPomodoroAndWeatherInMainPill), nameof(IsPrayerBesideClock), nameof(IsRestingClockPill), nameof(IsAgentsBubbleVisible),
    ];
}
