using System;
using System.Linq;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private DispatcherTimer? _happyTimer;

    // What the user is looking at or doing (the Stats Battery page, FX, Weather, a running Pomodoro): see MascotTriggers.ActivityFace.
    private MascotMood? _mascotActivity;

    /// <summary>Works out the activity face from the open card and the Pomodoro; cheap, so it runs on every clock tick and on navigation.</summary>
    private void UpdateActivityFace()
    {
        var view = _activeCardType switch
        {
            IslandCardType.Hardware when IsBatteryModuleActive => MascotTriggers.DockView.StatsBattery,
            IslandCardType.FxRates => MascotTriggers.DockView.Fx,
            IslandCardType.Weather => MascotTriggers.DockView.Weather,
            _ => MascotTriggers.DockView.Other,
        };
        var state = _pomodoroService?.State;
        var face = MascotTriggers.ActivityFace(state == PomodoroState.Working, _isExpanded, view,
            view == MascotTriggers.DockView.Fx ? Fx?.SelectedChangePercent() : null, _weatherInfo?.IconKind, DateTime.Now, state == PomodoroState.Break);
        if (face == _mascotActivity) return;
        _mascotActivity = face;
        RefreshMascotMood();
    }

    // The day face (MascotTriggers.DayFace): calendar schedule, birthday, all tasks done, up late. Checked every 30 seconds.
    private readonly WorkBreakTracker _workBreak = new();
    private CalendarActivityKind _activeCalendarActivity;
    private bool _mascotWorkBreak;
    private MascotMood? _mascotDay;
    private DateTime? _proudUntil;
    private DispatcherTimer? _proudTimer;
    private DateTime _dayFaceCheckedAt;
    private DateTime _birthdayGreetedOn;

    private bool TodaysTasksDone() =>
        MascotTriggers.AllTasksDone(_tasksService.Tasks.Select(t => (t.DueTime, t.IsCompleted)), DateTime.Now);

    private bool IsProudCelebrationActive(DateTime now)
    {
        bool active = MascotTriggers.IsProudActive(TodaysTasksDone(), _proudUntil, now);
        if (!active && _proudUntil.HasValue)
        {
            _proudUntil = null;
            _proudTimer?.Stop();
        }
        return active;
    }

    private void StartProudCelebration(TimeSpan leadIn)
    {
        var now = DateTime.Now;
        var duration = leadIn + MascotTriggers.ProudDuration;
        _proudUntil = now + duration;
        _proudTimer ??= new DispatcherTimer();
        _proudTimer.Tick -= EndProudCelebration;
        _proudTimer.Tick += EndProudCelebration;
        _proudTimer.Stop();
        _proudTimer.Interval = duration + TimeSpan.FromMilliseconds(50);
        _proudTimer.Start();
    }

    private void EndProudCelebration(object? sender, EventArgs e)
    {
        _proudTimer?.Stop();
        _proudUntil = null;
        UpdateDayFace(force: true);
    }

    public CalendarActivityRules GetCalendarActivityRules() =>
        CalendarActivityRules.Parse(_settings?.CalendarTitleActivities, _settings?.CalendarFeedActivities);

    public CalendarActivityKind? GetCalendarTitleActivityOverride(string? title)
    {
        var key = (title ?? "").Trim();
        return key.Length > 0 && GetCalendarActivityRules().ByTitle.TryGetValue(key, out var kind) ? kind : null;
    }

    public CalendarActivityKind? GetCalendarFeedActivityOverride(string? calendarName)
    {
        var key = (calendarName ?? "").Trim();
        return key.Length > 0 && GetCalendarActivityRules().ByCalendar.TryGetValue(key, out var kind) ? kind : null;
    }

    public void SetCalendarTitleActivity(string? title, CalendarActivityKind? kind) =>
        UpdateCalendarActivityRule(title, kind, s => s.CalendarTitleActivities ??= new(StringComparer.OrdinalIgnoreCase));

    public void SetCalendarFeedActivity(string? calendarName, CalendarActivityKind? kind) =>
        UpdateCalendarActivityRule(calendarName, kind, s => s.CalendarFeedActivities ??= new(StringComparer.OrdinalIgnoreCase));

    private void UpdateCalendarActivityRule(string? rawKey, CalendarActivityKind? kind, Func<AppSettings, Dictionary<string, string>> selectMap)
    {
        var key = (rawKey ?? "").Trim();
        if (key.Length == 0) return;
        UpdateSettings(s =>
        {
            var map = selectMap(s);
            foreach (var existing in map.Keys.Where(k => string.Equals(k.Trim(), key, StringComparison.OrdinalIgnoreCase)).ToList())
                map.Remove(existing);
            if (kind is { } value) map[key] = value.ToString();
        }, SettingsApply.None);
        RefreshDayFace();
    }

    /// <summary>Re-checks the day face now (after the birthday or calendar badge settings changed).</summary>
    public void RefreshDayFace() => UpdateDayFace(force: true);

    private void UpdateDayFace(bool force = false)
    {
        var now = DateTime.Now;
        if (!force && now - _dayFaceCheckedAt < TimeSpan.FromSeconds(30)) return;
        _dayFaceCheckedAt = now;
        var calendarActivity = CalendarFeed?.Events is { } events
            ? AgendaLogic.ActiveCalendarActivity(events, now, GetCalendarActivityRules())
            : CalendarActivityKind.None;
        _activeCalendarActivity = calendarActivity;
        if (calendarActivity != CalendarActivityKind.Working)
        {
            _workBreak.Reset();
            _mascotWorkBreak = false;
        }
        string birthday = _settings?.BirthdayMonthDay ?? "";
        var face = MascotTriggers.DayFace(now, birthday, IsProudCelebrationActive(now), calendarActivity, _mascotWorkBreak);
        if (face == MascotMood.Birthday && _birthdayGreetedOn != now.Date)
        {
            _birthdayGreetedOn = now.Date;
            CurrentIdleThought = "Happy birthday! 🎂";
            RaiseCompanionSpeech("Happy birthday! 🎂", 8000);
        }
        if (face == _mascotDay) return;
        _mascotDay = face;
        RefreshMascotMood();
    }

    // Clicking Mochi many times in a short time makes him dizzy (see PettingTracker): one count for every Mochi in the app.
    private readonly PettingTracker _petting = new();
    private DispatcherTimer? _pettedTimer;
    private bool _mascotPetted;

    private void OnMochiPetted()
    {
        RecordPet();   // a care day for the Room's streak
        var now = DateTime.Now;
        bool dizzy = _petting.Register(now);
        MochiDock.Controls.MascotControl.CurrentPetWarmth = _petting.Warmth(now);
        if (dizzy != _mascotPetted)
        {
            _mascotPetted = dizzy;
            RefreshMascotMood();
        }
        if (!dizzy || _petting.DizzyUntil is not { } until) return;

        // One one-shot timer, moved to the new end each time another click extends the dizziness.
        _pettedTimer ??= new DispatcherTimer();
        _pettedTimer.Tick -= EndPettedDizziness;
        _pettedTimer.Tick += EndPettedDizziness;
        _pettedTimer.Stop();
        _pettedTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, (until - now).TotalMilliseconds + 20));
        _pettedTimer.Start();
    }

    private void EndPettedDizziness(object? sender, EventArgs e)
    {
        _pettedTimer?.Stop();
        if (_petting.IsDizzy(DateTime.Now)) return;
        if (!_mascotPetted) return;
        _mascotPetted = false;
        RefreshMascotMood();
    }

    // While a game runs Mochi shows one of three gaming faces: Focused (serious), Worried (the frame rate fell or the ping is high) or
    // BreakTime (the break reminder is showing). Only measured readings feed the worried face.
    private readonly GameTroubleTracker _gameTrouble = new();
    private bool _mascotGameTrouble;

    private void RefreshGamingFace(bool isGaming)
    {
        if (!isGaming || _baseMood is not (MascotMood.Focused or MascotMood.Worried or MascotMood.BreakTime)) return;
        var want = _breakNoticeShown ? MascotMood.BreakTime : _mascotGameTrouble ? MascotMood.Worried : MascotMood.Focused;
        if (_baseMood != want) MascotMood = want;
    }

    // Feeds Mochi's hot and dizzy faces from the readings the hardware poller already takes (no extra sampling): only measured,
    // fresh values count, like the hardware alerts.
    private void UpdateMascotFromHardware(HardwareStats stats)
    {
        var now = DateTimeOffset.UtcNow;
        double gpuHot = SettingsValidation.ClampTempColorThreshold(_settings.GpuTempHotThreshold, SettingsValidation.DefaultGpuTempHot);
        _mascotGpuHot = MascotTriggers.GpuHot(stats.GpuTemperatureReading, gpuHot, _mascotGpuHot, now);
        _mascotOverloaded = _mascotLoadTracker.Update(DateTime.Now, MascotTriggers.MeasuredLoad(stats.CpuUsageReading, now), stats.RamUsagePercent);
        _mascotGameTrouble = _wasGaming && _gameTrouble.Update(DateTime.Now, stats.CurrentFps, stats.NetworkPingMs);
        if (!_wasGaming) _gameTrouble.Reset();
        RefreshGamingFace(_wasGaming);
        RefreshMascotMood();
    }

    /// <summary>Mochi is angry while an open task is 1 to 90 minutes overdue and nobody acknowledged it (needs overdue reminders on).</summary>
    private void UpdateOverdueMood()
    {
        if (_noticeTask != null) OnPropertyChanged(nameof(HasTaskReminderActions));   // the task may be done, moved or gone
        bool angry = _settings.EnableAgendaReminders && _settings.RemindOverdueTasks &&
            MascotTriggers.UnacknowledgedOverdue(Tasks.Select(t => new ReminderTask(t.Id, t.Title, t.AllDay ? null : t.DueTime, t.IsCompleted)).ToList(), DateTime.Now, _acknowledgedReminders);
        if (angry == _mascotOverdue) return;
        _mascotOverdue = angry;
        RefreshMascotMood();
    }

    /// <summary>A few seconds of the happy face after a task is ticked off, unless Mochi is busy with something that matters more.</summary>
    private void ShowHappyMoment()
    {
        if (_baseMood is not (MascotMood.Idle or MascotMood.Waiting or MascotMood.Bored or MascotMood.Music)) return;
        MascotMood = MascotMood.Happy;
        _happyTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _happyTimer.Tick -= EndHappyMoment;
        _happyTimer.Tick += EndHappyMoment;
        _happyTimer.Stop();
        _happyTimer.Start();
    }

    // Resting: while you work elsewhere (typing counts, not only the pointer on the dock) Mochi rotates through his idle thoughts, a
    // coffee, a bored sigh and a short doze; he only really sleeps when nobody has touched the keyboard or mouse for 10 minutes
    // (MascotTriggers.RestingFace). Checked every few seconds.
    private DateTime _lastRestingCheckUtc;

    private void UpdateRestingFace(bool isGaming)
    {
        var now = DateTime.UtcNow;
        if (now - _lastRestingCheckUtc < TimeSpan.FromSeconds(5)) return;
        _lastRestingCheckUtc = now;
        if (_isWorkstationLocked || !_displayAwake) return;   // the lock and a dark screen set their own sleep
        if (_baseMood is not (MascotMood.Idle or MascotMood.Waiting or MascotMood.Coffee or MascotMood.Bored or MascotMood.Sleeping)) return;
        if (IsNotificationInMainPill || IsPomodoroInMainPill || IsStatsShownInCapsule) return;
        var inputIdle = UserIdleService.IdleTime();
        bool workingSchedule = _activeCalendarActivity == CalendarActivityKind.Working && (_settings?.ExpressiveMochi ?? true);
        if (workingSchedule)
        {
            if (inputIdle >= MascotTriggers.AwayAfter)
            {
                _workBreak.Reset();
                if (_mascotWorkBreak)
                {
                    _mascotWorkBreak = false;
                    _mascotDay = MascotTriggers.DayFace(DateTime.Now, _settings?.BirthdayMonthDay ?? "", IsProudCelebrationActive(DateTime.Now), _activeCalendarActivity, false);
                }
                if (_baseMood != MascotMood.Sleeping)
                {
                    MascotMood = MascotMood.Sleeping;
                    CurrentIdleThought = "sleeping peacefully...";
                }
                return;
            }

            // Stay focused on the Working badge instead of random Bored / 2-minute doze cycles,
            // and take a 5-minute Coffee break every 45 minutes of continuous active work.
            if (_baseMood is MascotMood.Coffee or MascotMood.Bored or MascotMood.Sleeping)
                MascotMood = MascotMood.Idle;

            bool onBreak = _workBreak.Update(DateTime.Now, isWorking: true, inputIdle, awayOrLocked: isGaming || CurrentMedia.IsPlaying || _isWorkstationLocked || !_displayAwake);
            if (onBreak != _mascotWorkBreak)
            {
                _mascotWorkBreak = onBreak;
                if (onBreak) CurrentIdleThought = "time for a quick coffee break...";
                _mascotDay = MascotTriggers.DayFace(DateTime.Now, _settings?.BirthdayMonthDay ?? "", IsProudCelebrationActive(DateTime.Now), _activeCalendarActivity, _mascotWorkBreak);
                RefreshMascotMood();
            }
            return;
        }

        if (_mascotWorkBreak)
        {
            _workBreak.Reset();
            _mascotWorkBreak = false;
        }

        var face = MascotTriggers.RestingFace(DateTime.Now - _lastActivityTime, inputIdle, CurrentMedia.IsPlaying, isGaming, _isWorkstationLocked, _displayAwake);
        // With "Expressive Mochi" off he still sleeps when nobody is there, but keeps the plain face while you work.
        if (!(_settings?.ExpressiveMochi ?? true) && face != MascotMood.Sleeping) face = null;
        if (face is { } rest)
        {
            if (_baseMood == rest) return;
            MascotMood = rest;
            CurrentIdleThought = rest switch
            {
                MascotMood.Coffee => "sipping a coffee...",
                MascotMood.Bored => "*sigh*...",
                _ => "sleeping peacefully...",
            };
        }
        else if (_baseMood is MascotMood.Coffee or MascotMood.Bored or MascotMood.Sleeping)
        {
            MascotMood = MascotMood.Idle;   // back to the idle thoughts
        }
    }

    private DispatcherTimer? _momentTimer;
    private MascotMood _momentMood;

    /// <summary>
    /// A short face for an event (surprised, cheering, praying): shown for <paramref name="duration"/>, then Mochi goes back to his
    /// resting face. Not while a game is being played, the PC is locked or the screen is off.
    /// </summary>
    private void ShowMoment(MascotMood mood, TimeSpan duration)
    {
        if (_wasGaming || _isWorkstationLocked || !_displayAwake) return;
        _momentMood = mood;
        MascotMood = mood;
        _momentTimer ??= new DispatcherTimer();
        _momentTimer.Tick -= EndMoment;
        _momentTimer.Tick += EndMoment;
        _momentTimer.Stop();
        _momentTimer.Interval = duration;
        _momentTimer.Start();
    }

    private void EndMoment(object? sender, EventArgs e)
    {
        _momentTimer?.Stop();
        if (_baseMood == _momentMood) MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
    }

    /// <summary>A few yawning seconds after a long absence, or when the app starts in the morning.</summary>
    private void ShowWakingMoment() => ShowMoment(MascotMood.Waking, TimeSpan.FromSeconds(6));

    /// <summary>Something arrived (a download finished, a file came from the phone): a short surprised face.</summary>
    public void ShowSurprisedMoment() => ShowMoment(MascotMood.Surprised, TimeSpan.FromSeconds(3));

    private DispatcherTimer? _resultTimer;

    /// <summary>
    /// A few seconds of the victory or defeat face after a match result is known (League of Legends at the end of the session, PUBG
    /// when its lookup finds the match). Not while a game is being played, the PC is locked or the screen is off.
    /// </summary>
    private void ShowMatchResultMoment(GameMatchSummary? match)
    {
        if (MascotTriggers.MatchMood(match) is not { } mood) return;
        if (_wasGaming || _isWorkstationLocked || !_displayAwake) return;
        MascotMood = mood;
        _resultTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _resultTimer.Tick -= EndResultMoment;
        _resultTimer.Tick += EndResultMoment;
        _resultTimer.Stop();
        _resultTimer.Start();
    }

    private void EndResultMoment(object? sender, EventArgs e)
    {
        _resultTimer?.Stop();
        if (_baseMood is MascotMood.Victory or MascotMood.Defeat) MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
    }

    private void EndHappyMoment(object? sender, EventArgs e)
    {
        _happyTimer?.Stop();
        if (_baseMood == MascotMood.Happy) MascotMood = _wasGaming ? MascotMood.Focused : (CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle);
    }
}
