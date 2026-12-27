using MascotMood = MochiDock.Core.MascotMood;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// The Summary card: the game-session summary, the lock and unlock handling (the "while you were away" summary), and dismissing it.
/// </summary>
public partial class MainViewModel
{
    private bool _summaryIsGaming, _gamingCardPending;

    /// <summary>
    /// Called on every hardware poll. A game that leaves the front asks for its card: at once when it was closed, after a few seconds
    /// and with only the held messages when it is still open. A game that comes to the front takes the card away again.
    /// </summary>
    internal void UpdateGamingCard(bool isGaming, bool changed, bool sessionClosed, bool paused, TimeSpan away)
    {
        if (isGaming)
        {
            if (!changed) return;
            _gamingCardPending = false;
            _pendingGameSession = null;   // it is in the history; its card must not come up after the next game
            if (_summaryIsGaming && ActiveCardType == IslandCardType.Summary)
            {
                DismissSummary();
                MascotMood = MascotMood.Focused;
            }
            return;
        }
        if (changed || sessionClosed) _gamingCardPending = true;
        if (!_gamingCardPending || !MochiDock.Core.GameSessionPolicy.MissedCardDue(paused, away)) return;
        _gamingCardPending = false;
        if (_queuedGamingWhatsAppCount > 0 || _queuedGamingEmailCount > 0 || _queuedGamingDiscordCount > 0 || _queuedGamingAppsCount > 0 || HasFreshGameSession())
            ShowGamingSummary();
    }

    public void ShowGamingSummary()
    {
        _summaryIsGaming = true;
        var session = TakePendingGameSession();
        SummaryTitle = session != null ? "🎮 Game session complete" : "🎮 While you were gaming";
        SummarySubtitle = session != null ? $"{session.Game} · {MochiDock.Core.GameSessionFormat.Duration(session.Seconds)}" : "You received:";
        SummaryWhatsAppCount = _queuedGamingWhatsAppCount;
        SummaryEmailCount = _queuedGamingEmailCount;
        SummaryIsMorning = false;

        var details = new List<string>();
        if (_queuedGamingWhatsAppCount > 0)
            details.Add($"{_queuedGamingWhatsAppCount} WhatsApp message{(_queuedGamingWhatsAppCount > 1 ? "s" : "")}");
        if (_queuedGamingDiscordCount > 0)
            details.Add($"{_queuedGamingDiscordCount} Discord message{(_queuedGamingDiscordCount > 1 ? "s" : "")}");
        if (_queuedGamingAppsCount > 0)
            details.Add(AppsCount(_queuedGamingAppsCount));
        if (_queuedGamingEmailCount > 0)
            details.Add($"{_queuedGamingEmailCount} email{(_queuedGamingEmailCount > 1 ? "s" : "")}");

        var lines = new List<string>();
        var rows = new List<SummaryLine>();
        if (session != null)
        {
            void Row(string label, string text, IReadOnlyList<MochiDock.Core.GameSessionFormat.SummaryStat>? stats = null) { lines.Add(text); rows.Add(new SummaryLine(label, text, stats)); }
            if (session.Match != null) Row("Match", MochiDock.Core.GameMatchFormat.Line(session.Match));
            Row("Speed", MochiDock.Core.GameSessionFormat.FpsLine(session), MochiDock.Core.GameSessionFormat.SpeedStats(session));
            Row("Frames", MochiDock.Core.GameSessionFormat.DetailLine(session), MochiDock.Core.GameSessionFormat.FrameStats(session));
            string gpuLine = MochiDock.Core.GameSessionFormat.HardwareLine(session);
            if (gpuLine.Length > 0) Row("GPU", gpuLine, MochiDock.Core.GameSessionFormat.GpuStats(session));
            string cpuLine = MochiDock.Core.GameSessionFormat.CpuLine(session);
            if (cpuLine.Length > 0) Row("CPU", cpuLine, MochiDock.Core.GameSessionFormat.CpuStats(session));
            string pingLine = MochiDock.Core.GameSessionFormat.PingLine(session);
            if (pingLine.Length > 0) Row("Network", pingLine, MochiDock.Core.GameSessionFormat.PingStats(session));
            if (session.TrendText.Length > 0) Row("Trend", session.TrendText);
        }
        SetSummaryGraph(session);
        if (details.Count > 0)
        {
            lines.Add((session != null ? "Received while gaming: " : "") + string.Join(" · ", details));
            if (session != null) rows.Add(new SummaryLine("Missed", string.Join(" · ", details)));
        }
        SummaryDetails = string.Join("\n", lines);
        SetSummaryLines(session != null ? rows : null);

        // Clear gaming queues
        _queuedGamingWhatsAppCount = 0;
        _queuedGamingEmailCount = 0;
        _queuedGamingDiscordCount = 0;
        _queuedGamingAppsCount = 0;
        _queuedGamingPreviews.Clear();

        SoundService.PlayNotificationSound();
        ActiveCardType = IslandCardType.Summary;
        MascotMood = MascotMood.Alert;
        IsExpanded = true;
    }

    public void HandleSessionLock()
    {
        _ = _fileShelfService.StopServerAsync();
        PrayerAudio.Stop(); _prayerReminders.Reset(DateTimeOffset.UtcNow);
        _mediaService.SetSuspended(true);
        _hardwareNoticeUntil=default;_hardwareAlerts.ResetContinuity();NotifyHardwareNotice();DismissPrayerArrival();
        Fx?.Configure(ShowFxRatesTab,true);
        _isWorkstationLocked = true;
        ApplyConnectionMonitor();
        Battery.ApplyConfiguration();   // device scans pause while the PC is locked
        Taskbar.ApplySampler();   // the readout sampler pauses while the PC is locked
        NotifyPrayerPresentation();
        var ended = _hardwareService.EndGameCapture();
        if (ended != null) OnGameSessionEnded(ended);
        _hardwareService.ResetSamplingBaseline();
        _lockTimestamp = DateTime.Now;
        _lockedWhatsAppCount = 0;
        _lockedEmailCount = 0;
        _lockedDiscordCount = 0;
        _lockedAppsCount = 0;
        _lockedPreviews.Clear();

        MascotMood = MascotMood.Sleeping;
    }

    public void HandleSessionUnlock()
    {
        if (!_isWorkstationLocked) return;
        _prayerReminders.Reset(DateTimeOffset.UtcNow);
        _mediaService.SetSuspended(false);
        _isWorkstationLocked = false;
        ApplyConnectionMonitor();
        Taskbar.ApplySampler();
        NotifyPrayerPresentation();
        Fx?.Configure(ShowFxRatesTab,!_displayAwake);Battery.ApplyConfiguration();

        var awayDuration = DateTime.Now - _lockTimestamp;
        bool wakeUp = MochiDock.Core.MascotTriggers.WakingUp(awayDuration);
        MascotMood = MascotMood.Idle;

        // If user was away for at least 30 minutes, or if it's morning (05:00 - 11:59)
        int currentHour = DateTime.Now.Hour;
        bool isMorningTime = currentHour >= 5 && currentHour < 12;
        bool wasAwayLongEnough = awayDuration.TotalMinutes >= 30;

        if (wasAwayLongEnough || isMorningTime || _lockedWhatsAppCount > 0 || _lockedDiscordCount > 0 || _lockedAppsCount > 0 || _lockedEmailCount > 0)
        {
            if (isMorningTime)
            {
                SummaryTitle = "☀️ Good morning!";
                SummarySubtitle = "While you were away overnight:";
                SummaryIsMorning = true;
            }
            else if (currentHour >= 12 && currentHour < 18)
            {
                SummaryTitle = "🌤️ Good afternoon!";
                SummarySubtitle = "While you were away:";
                SummaryIsMorning = false;
            }
            else
            {
                SummaryTitle = "👋 Welcome back!";
                SummarySubtitle = "While you were away:";
                SummaryIsMorning = false;
            }

            _summaryIsGaming = false;
            SetSummaryGraph(null);   // this summary is not about a game: nothing of the last one may stay
            SetSummaryLines(null);
            SummaryWhatsAppCount = _lockedWhatsAppCount;
            SummaryEmailCount = _lockedEmailCount;

            if (_lockedWhatsAppCount == 0 && _lockedDiscordCount == 0 && _lockedAppsCount == 0 && _lockedEmailCount == 0)
            {
                SummaryDetails = "All caught up! No missed messages. Have a wonderful day!";
            }
            else
            {
                var details = new List<string>();
                if (_lockedWhatsAppCount > 0)
                    details.Add($"{_lockedWhatsAppCount} WhatsApp message{(_lockedWhatsAppCount > 1 ? "s" : "")}");
                if (_lockedDiscordCount > 0)
                    details.Add($"{_lockedDiscordCount} Discord message{(_lockedDiscordCount > 1 ? "s" : "")}");
                if (_lockedAppsCount > 0)
                    details.Add(AppsCount(_lockedAppsCount));
                if (_lockedEmailCount > 0)
                    details.Add($"{_lockedEmailCount} unread email{(_lockedEmailCount > 1 ? "s" : "")}");
                SummaryDetails = string.Join(" · ", details);
            }

            // Reset lock counts
            _lockedWhatsAppCount = 0;
            _lockedEmailCount = 0;
            _lockedDiscordCount = 0;
            _lockedAppsCount = 0;
            _lockedPreviews.Clear();

            ActiveCardType = IslandCardType.Summary;
            MascotMood = MascotMood.Alert;
            IsExpanded = true;
        }
        else if (wakeUp) ShowWakingMoment();   // a summary (Alert) wins; otherwise a few yawning seconds
    }

    public void DismissSummary()
    {
        if (ActiveCardType == IslandCardType.Summary)
        {
            if (HasActiveWhatsApp)
                ActiveCardType = IslandCardType.WhatsApp;
            else if (HasActiveDiscord)
                ActiveCardType = IslandCardType.Discord;
            else if (HasActiveApps)
                ActiveCardType = IslandCardType.Apps;
            else if (HasActiveEmail)
                ActiveCardType = IslandCardType.Email;
            else
                ActiveCardType = ResolveNotificationDismissFallback();

            MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
            IsExpanded = false;
        }
    }
}
