using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// Automatic quiet (hold notifications during a calendar meeting, a Pomodoro work session or a full-screen app) and the
/// "while you were away" summary for what arrived during automatic quiet, quiet hours or snooze. Games and a locked PC keep
/// their own hold and summary. Everything here runs on the UI thread.
/// </summary>
public partial class MainViewModel
{
    private readonly MissedNotifications _missed = new();
    private HoldReason _autoQuietReason;
    private DispatcherTimer? _autoQuietTimer;

    /// <summary>The automatic hold in effect now, or <see cref="HoldReason.None"/> (shown in Settings).</summary>
    public HoldReason AutoQuietReason
    {
        get => _autoQuietReason;
        private set { if (_autoQuietReason == value) return; _autoQuietReason = value; OnPropertyChanged(); }
    }

    private AutoQuietOptions CurrentAutoQuietOptions =>
        new(_settings.AutoQuietDuringMeetings, _settings.AutoQuietDuringFocus, _settings.AutoQuietDuringFullScreen);

    /// <summary>Starts the check (and runs it now) while an automatic-quiet option or the quiet summary is on; stops it otherwise.</summary>
    public void ApplyAutoQuietSettings()
    {
        var options = CurrentAutoQuietOptions;
        bool needed = options.DuringMeetings || options.DuringFocus || options.DuringFullScreen || _settings.ShowQuietSummary;
        if (!needed)
        {
            _autoQuietTimer?.Stop();
            AutoQuietReason = HoldReason.None;
            _missed.Clear();
            return;
        }
        if (_autoQuietTimer == null)
        {
            _autoQuietTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _autoQuietTimer.Tick += (_, _) => UpdateAutoQuiet();
        }
        _autoQuietTimer.Start();
        UpdateAutoQuiet();
    }

    /// <summary>Stops the automatic-quiet check (app shutdown).</summary>
    public void StopAutoQuiet() => _autoQuietTimer?.Stop();

    private void UpdateAutoQuiet()
    {
        var options = CurrentAutoQuietOptions;
        var activity = options.DuringMeetings && CalendarFeed?.Events is { } events
            ? AgendaLogic.ActiveCalendarActivity(events, DateTime.Now, GetCalendarActivityRules())
            : CalendarActivityKind.None;
        bool focusWorking = options.DuringFocus && _pomodoroService?.State == PomodoroState.Working;
        bool fullScreen = options.DuringFullScreen && HardwareMonitorService.IsFullScreenOrPresenting();
        var reason = AutoQuietPolicy.Decide(options, activity, focusWorking, fullScreen, _wasGaming);
        AutoQuietReason = reason;
        TryShowMissedSummary();
    }

    private HoldReason CurrentQuietReason() =>
        AutoQuietPolicy.QuietReason(DateTime.Now, _snoozedUntil, _settings.QuietHoursEnabled, _settings.QuietHoursStart, _settings.QuietHoursEnd);

    private bool IsAppMuted(string app) => app switch
    {
        "Email" => _settings.MuteEmail,
        "Discord" => _settings.MuteDiscord,
        "Apps" => _settings.MuteApps,
        "WhatsApp" => _settings.MuteWhatsApp,
        _ => false,
    };

    /// <summary>
    /// For a notification that <see cref="ShouldShowNotification"/> hid: counts it for the summary when snooze or quiet hours hid
    /// it (an app mute is a choice to never see that app, so muted notifications are not summarised).
    /// </summary>
    private void NoteQuietMiss(string app, string preview)
    {
        if (!_settings.ShowQuietSummary || IsAppMuted(app)) return;
        var reason = CurrentQuietReason();
        if (reason != HoldReason.None) _missed.Add(app, preview, reason);
    }

    /// <summary>
    /// Holds a notification during automatic quiet: true when it was counted for the summary and must not be shown now.
    /// A sender on the "let through while gaming" list (<paramref name="allowListed"/>) is shown as usual.
    /// </summary>
    private bool HoldForAutoQuiet(string app, string preview, bool allowListed = false)
    {
        if (AutoQuietReason == HoldReason.None || allowListed) return false;
        _missed.Add(app, preview, AutoQuietReason);
        return true;
    }

    /// <summary>Shows the summary once nothing holds notifications any more and the user is back (not gaming, locked or asleep).</summary>
    private void TryShowMissedSummary()
    {
        if (_missed.IsEmpty) return;
        if (AutoQuietReason != HoldReason.None || CurrentQuietReason() != HoldReason.None) return;
        if (_wasGaming || _isWorkstationLocked || !_displayAwake) return;
        if (ActiveCardType == IslandCardType.Summary && IsExpanded) return;   // another summary is open: show this one after it

        var (title, subtitle) = AutoQuietPolicy.SummaryHeading(_missed.Reason);
        SummaryTitle = title;
        SummarySubtitle = subtitle;
        SummaryIsMorning = false;
        _summaryIsGaming = false;
        SetSummaryGraph(null);
        SetSummaryLines(null);
        SummaryWhatsAppCount = _missed.Count("WhatsApp");
        SummaryEmailCount = _missed.Count("Email");
        SummaryDetails = string.Join(" · ", _missed.Details());
        _missed.Clear();

        SoundService.PlayNotificationSound();
        ActiveCardType = IslandCardType.Summary;
        MascotMood = MascotMood.Alert;
        IsExpanded = true;
    }
}
