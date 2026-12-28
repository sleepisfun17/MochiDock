using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    // Reminder for a calendar event or a task with a due time. It reuses the capsule notice slot of the hardware and AI alerts
    // (8 seconds, a click opens Today or joins the meeting) and never expands the dock by itself.
    private readonly HashSet<string> _shownReminders = new();
    private DispatcherTimer? _reminderTimer;

    /// <summary>Today was asked for by something about its calendar or tasks (a reminder, a meeting).</summary>
    public event Action? TodayRequested;

    public void ShowToday(bool rememberSelection = true)
    {
        if (rememberSelection && ShowTodayTab) NavigateManually(IslandCardType.Today); else ActiveCardType = IslandCardType.Today;
        IsExpanded = true;
        TodayRequested?.Invoke();
    }

    /// <summary>
    /// Starts or stops the reminder check and the calendar's background refresh to match <c>EnableAgendaReminders</c>.
    /// Reminders that are already inside their lead window are marked as shown first, so switching on or restarting never repeats one.
    /// </summary>
    public void ApplyReminderSettings()
    {
        bool on = _settings.EnableAgendaReminders;
        // The calendar also refreshes in the background for Mochi's meeting face; with no calendar link it does nothing.
        CalendarFeed?.SetBackground(true);
        UpdateOverdueMood();
        if (!on)
        {
            _reminderTimer?.Stop();
            return;
        }

        _reminderTimer ??= CreateReminderTimer();
        if (!_reminderTimer.IsEnabled)
        {
            MarkCurrentRemindersShown();
            _reminderTimer.Start();
        }
    }

    private DispatcherTimer CreateReminderTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) => CheckReminders();
        return timer;
    }

    private IReadOnlyList<AgendaReminder> DueReminders() =>
        AgendaReminderPolicy.Due(
            CalendarFeed?.Events ?? Array.Empty<AgendaEvent>(),
            Tasks.Select(t => new ReminderTask(t.Id, t.Title, t.AllDay ? null : t.DueTime, t.IsCompleted)).ToList(),
            DateTime.Now, _settings.AgendaReminderLeadMinutes, _shownReminders, _acknowledgedReminders, _settings.RemindOverdueTasks,
            includeCalendarName: (CalendarFeed?.Feeds.Count ?? 0) > 1);

    private void MarkCurrentRemindersShown()
    {
        foreach (var reminder in DueReminders()) _shownReminders.Add(reminder.Key);
    }

    private readonly HashSet<string> _loggedReminderBlocks = new();
    private readonly HashSet<string> _fallbackFired = new();
    private readonly HashSet<string> _acknowledgedReminders = new();
    private IReadOnlyList<string> _noticeAgendaItems = Array.Empty<string>();
    private AgendaReminder? _noticeMeeting;
    private readonly Func<string, bool> _openMeetingReminderLink = ShellLauncher.OpenMeetingLink;

    public bool HasMeetingReminderJoinLink { get; private set; }

    private string? CurrentMeetingReminderLink() =>
        _noticeMeeting?.Occurrence is { } occurrence && CalendarFeed is { } calendar
            ? AgendaReminderPolicy.CurrentJoinUrl(occurrence, calendar.Events)
            : null;

    private void SetReminderCalendar(CalendarFeedService service)
    {
        if (CalendarFeed is { } previous)
        {
            previous.Changed -= OnReminderCalendarChanged;
            previous.Changed -= OnCountdownCalendarChanged;
        }
        CalendarFeed = service;
        service.Changed += OnReminderCalendarChanged;
        service.Changed += OnCountdownCalendarChanged;
        RefreshMeetingReminderJoinLink();
        RefreshCountdowns();
    }

    private void OnReminderCalendarChanged() => App.BeginOnUI(RefreshMeetingReminderJoinLink);

    private void RefreshMeetingReminderJoinLink()
        => SetMeetingReminderJoinAvailable(CurrentMeetingReminderLink() is not null);

    private void SetMeetingReminderJoinAvailable(bool hasLink)
    {
        if (hasLink == HasMeetingReminderJoinLink) return;
        HasMeetingReminderJoinLink = hasLink;
        OnPropertyChanged(nameof(HasMeetingReminderJoinLink));
    }

    private void StopAgendaReminders()
    {
        _reminderTimer?.Stop();
        if (CalendarFeed is { } calendar)
        {
            calendar.Changed -= OnReminderCalendarChanged;
            calendar.Changed -= OnCountdownCalendarChanged;
        }
        _noticeMeeting = null;
        _noticeTask = null;
        HasMeetingReminderJoinLink = false;
    }

    public void JoinMeetingReminder()
    {
        if (!IsHardwareNoticeVisible || _noticeMeeting is not { } meeting) return;
        if (CurrentMeetingReminderLink() is not { } url)
        {
            SetMeetingReminderJoinAvailable(false);
            return;
        }
        if (!_openMeetingReminderLink(url)) return;

        ClearCapsuleNotice();
        NotifyHardwareNotice();
        AcknowledgeShownReminders(meeting.ItemKey);
    }

    private AgendaReminder? _noticeTask;

    // The named task, as long as it is still open and due at the time the notice was about.
    private TodoTaskItem? CurrentReminderTask() =>
        _noticeTask is { } notice ? Tasks.FirstOrDefault(t => t.Id == notice.TaskId && !t.IsCompleted && !t.AllDay && t.DueTime == notice.Start) : null;

    /// <summary>The capsule's Done and +10 min buttons: only on a task reminder. With several tasks due they are for the named one.</summary>
    public bool HasTaskReminderActions => CurrentReminderTask() != null;

    public void CompleteReminderTask() => AnswerTaskReminder(task => { ToggleTask(task); return null; });

    public void PostponeReminderTask() => AnswerTaskReminder(task =>
    {
        var due = AgendaReminderPolicy.TenMinutesLater(task.DueTime!.Value, DateTime.Now);
        _tasksService.MoveTask(task, due);
        SkipHeadsUp(task);
        UpdateOverdueMood();
        UpdateDayFace(force: true);
        return CapsuleNoticePolicy.OneLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Moved to {due:HH:mm}"), task.Title ?? "");
    });

    private void AnswerTaskReminder(Func<TodoTaskItem, string?> answer)
    {
        if (!IsHardwareNoticeVisible || CurrentReminderTask() is not { } task) return;
        ClearCapsuleNotice();
        if (answer(task) is { } text) ShowCapsuleNotice(CapsuleNoticeKind.Agenda, text, seconds: 3);
        NotifyHardwareNotice(raiseCompanionSpeech: false);
    }

    // A task moved by a few minutes is already inside its lead time. The user just dealt with it, so the next reminder is the one when it is due.
    private void SkipHeadsUp(TodoTaskItem task)
    {
        foreach (var reminder in DueReminders())
            if (reminder.TaskId == task.Id) _shownReminders.Add(reminder.Key);
    }

    /// <summary>Asks the dock window to show a Windows notification (title, text) for a reminder the hidden dock cannot show.</summary>
    public event Action<string, string>? ReminderFallbackRequested;

    /// <summary>Clicking a due-now or overdue reminder acknowledges it (early heads-ups only open Today).</summary>
    private void AcknowledgeShownReminders(string? itemKey = null)
    {
        foreach (var item in _noticeAgendaItems)
            if (item.Length > 0 && (itemKey is null || item == itemKey)) _acknowledgedReminders.Add(item);
        _noticeAgendaItems = Array.Empty<string>();
        if (_acknowledgedReminders.Count > 1000) _acknowledgedReminders.Clear();
        UpdateOverdueMood();
    }

    private void CheckReminders()
    {
        UpdateOverdueMood();
        if (!_settings.EnableAgendaReminders) return;
        var due = DueReminders();
        if (due.Count == 0) return;

        // A reminder is marked as shown only when it really appears. One that is blocked right now (snooze, a hidden dock, a lock,
        // another notice) is tried again at the next check for as long as its window lasts, and the reason is written to the log.
        string? blocked = AgendaReminderPolicy.BlockedBy(
            _hardwarePresentationSuppressed, _isWorkstationLocked, !_displayAwake, IsNotificationInMainPill, IsPrayerReminderVisible, !ShouldShowNotification("Agenda"));
        if (blocked != null)
        {
            string logKey = due[0].Key + "|" + blocked;
            if (_loggedReminderBlocks.Add(logKey)) AppLog.Info("Reminder", $"Waiting to show {due.Count} reminder(s): {blocked}.");
            if (_loggedReminderBlocks.Count > 200) _loggedReminderBlocks.Clear();

            // The dock is hidden by a fullscreen app: nothing on screen can show the reminder, so give a sound and/or a Windows
            // notification once. The reminder stays pending, so the capsule still shows it if the dock returns before the start.
            var fallback = ReminderFallbackPolicy.Decide(_settings.HiddenReminderFallback, blocked, _fallbackFired.Contains(due[0].Key));
            if (fallback.Any)
            {
                string text = AgendaReminderText(due);
                _fallbackFired.Add(due[0].Key);
                if (_fallbackFired.Count > 500) _fallbackFired.Clear();
                AppLog.Info("Reminder", $"Dock hidden, fallback for {due.Count} reminder(s): sound={fallback.Sound}, notification={fallback.Notification}.");
                if (fallback.Sound) SoundService.PlayNotificationSound();   // does nothing while notification sounds are off
                if (fallback.Notification) ReminderFallbackRequested?.Invoke("MochiDock", text);
            }
            return;
        }

        foreach (var reminder in due) _shownReminders.Add(reminder.Key);
        if (_shownReminders.Count > 1000) _shownReminders.Clear();
        if (_wasGaming)
        {
            // During a game the capsule shows the readout, so the reminder is a short line there (no dock takeover).
            string text = AgendaReminderText(due);
            AppLog.Info("Reminder", $"Shown in the gaming capsule: {due.Count} reminder(s).");
            ShowGamingPassThrough(text);
            return;
        }

        ShowAgendaReminder(due);
        AppLog.Info("Reminder", $"Shown: {due.Count} reminder(s).");
        if (!_fallbackFired.Contains(due[0].Key)) SoundService.PlayNotificationSound();   // the fallback already made a sound; does nothing while sounds are off
    }

    private static string AgendaReminderText(IReadOnlyList<AgendaReminder> due) =>
        due.Count > 1 ? $"{due[0].Text} (+{due.Count - 1})" : due[0].Text;

    private void ShowAgendaReminder(IReadOnlyList<AgendaReminder> due)
    {
        _noticeAgendaItems = due.Where(r => AgendaReminderPolicy.ShouldAcknowledgeOnClick(r.Stage)).Select(r => r.ItemKey).ToList();
        // The first item supplies both the displayed title and the identity used by Join.
        ShowCapsuleNotice(CapsuleNoticeKind.Agenda, AgendaReminderText(due), meeting: due[0]);
        if (due[0].Title.Length > 0)
        {
            _noticeTitle = due[0].Title;
            _noticeDetail = due[0].When + (due.Count > 1 ? $" · {due.Count - 1} more" : "");
        }
        if (due[0].Stage is ReminderStage.Overdue10 or ReminderStage.Overdue30) _noticeTone = NoticeTone.Attention;
        NotifyHardwareNotice();
    }
}
