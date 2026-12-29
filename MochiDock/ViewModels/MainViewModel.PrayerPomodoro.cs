using System.Windows.Threading;
using MochiDock.Models;
using MochiDock.Services;
using MascotMood = MochiDock.Core.MascotMood;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private PrayerSchedule? _currentPrayerSchedule;
    private readonly DispatcherTimer _prayerTimer;
    private readonly FastingService _fastingService = new();

    public FastingService Fasting => _fastingService;

    /// <summary>The optional prayer log; read from disk when it is first shown.</summary>
    public PrayerLogService PrayerLog
    {
        get
        {
            if (_prayerLog != null) return _prayerLog;
            _prayerLog = new PrayerLogService();
            _prayerLog.Changed += SyncRecordsSoon;
            return _prayerLog;
        }
    }
    private PrayerLogService? _prayerLog;

    public bool EnablePrayerLog
    {
        get => _settings?.EnablePrayerLog ?? false;
        set
        {
            if (_settings == null || _settings.EnablePrayerLog == value) return;
            UpdateSettings(x => x.EnablePrayerLog = value);
            OnPropertyChanged();
        }
    }

    /// <summary>Raised after the fasting log changed, so the Prayer card and the Today calendar redraw together.</summary>
    public event Action? FastingChanged;

    private void SaveFasting()
    {
        _fastingService.Save();
        SyncRecordsSoon();
        FastingChanged?.Invoke();
        NotifyPrayerPresentation();
    }

    public bool EnableFastingTracker
    {
        get => _settings?.EnableFastingTracker ?? false;
        set
        {
            if (_settings == null || _settings.EnableFastingTracker == value) return;
            UpdateSettings(x => x.EnableFastingTracker = value);
            OnPropertyChanged();
            FastingChanged?.Invoke();
            NotifyPrayerPresentation();
        }
    }

    public bool EnableFastingReminder
    {
        get => _settings?.EnableFastingReminder ?? true;
        set
        {
            if (_settings == null || _settings.EnableFastingReminder == value) return;
            UpdateSettings(x => x.EnableFastingReminder = value);
            OnPropertyChanged();
        }
    }

    public void SetRamadanOffset(int days) => AdjustRamadanOffset(days - _fastingService.Data.RamadanStartOffsetDays);

    public bool HasFastingLocation => _prayerTimesService.Location != null;

    public MochiDock.Core.QadhaSummary GetQadhaSummary() =>
        MochiDock.Core.FastingPolicy.ComputeQadhaSummary(_fastingService.Data, DateTime.Today);

    public IReadOnlyList<MochiDock.Core.QadhaSuggestion> GetFastingSuggestions()
    {
        var (primaryJp, primaryId) = MochiDock.Core.HolidayEngine.PrimaryHolidayFlags(
            _settings.ShowJapanHolidays,
            _settings.ShowIndonesiaHolidays,
            _settings.PrimaryHolidayCountry);
        return MochiDock.Core.FastingPolicy.SuggestBestDays(
            _fastingService.Data,
            DateTime.Today,
            GetFastDurationForDate,
            primaryJp,
            primaryId,
            countJointLeave: _settings.CountJointLeaveAsDayOff);
    }

    /// <summary>Zero when no prayer location is known yet, or the day has no dawn there.</summary>
    public TimeSpan GetFastDurationForDate(DateTime date) =>
        _prayerTimesService.Location is { } location
            ? FastingDayLength.Compute(location.Latitude, location.Longitude, location.Zone, _settings.PrayerCalculationMethod, date)
            : TimeSpan.Zero;

    public void SetQadhaOpening(int count)
    {
        _fastingService.Data.OpeningQadhaBalance = Math.Max(0, count);
        SaveFasting();
    }

    /// <summary>A fast's checkbox: ticked is fasted, unticked goes back to planned, as a task does.</summary>
    public void SetFasted(DateTime date, bool fasted) => MarkFastingDay(date,
        fasted ? MochiDock.Core.FastingPolicy.StatusDone : MochiDock.Core.FastingPolicy.StatusPlanned);

    /// <summary>Whether rebuilding would replace plans for later days.</summary>
    public bool HasFuturePlans => MochiDock.Core.FastingPolicy.HasReplaceablePlans(_fastingService.Data, DateTime.Today);

    public void AutoPlanQadha()
    {
        var (primaryJp, primaryId) = MochiDock.Core.HolidayEngine.PrimaryHolidayFlags(
            _settings.ShowJapanHolidays,
            _settings.ShowIndonesiaHolidays,
            _settings.PrimaryHolidayCountry);
        MochiDock.Core.FastingPolicy.RebuildPlan(
            _fastingService.Data,
            DateTime.Today,
            GetFastDurationForDate,
            primaryJp,
            primaryId,
            countJointLeave: _settings.CountJointLeaveAsDayOff);
        SaveFasting();
    }

    public void MarkFastingDay(DateTime date, string? status)
    {
        MochiDock.Core.FastingPolicy.SetDay(_fastingService.Data, date, status);
        SaveFasting();
    }

    public void PlanFastingDay(DateTime date)
    {
        MochiDock.Core.FastingPolicy.PlanByHand(_fastingService.Data, date);
        SaveFasting();
    }

    public bool IsFastPlannedByHand(DateTime date) => MochiDock.Core.FastingPolicy.IsPlannedByHand(_fastingService.Data, date);

    public void ApplyFastingAction(DateTime date, MochiDock.Core.FastingAction action)
    {
        switch (action)
        {
            case MochiDock.Core.FastingAction.Plan: PlanFastingDay(date); break;
            case MochiDock.Core.FastingAction.MarkDone: MarkFastingDay(date, MochiDock.Core.FastingPolicy.StatusDone); break;
            case MochiDock.Core.FastingAction.Unplan: MarkFastingDay(date, null); break;
            case MochiDock.Core.FastingAction.NotDone: MarkFastingDay(date, MochiDock.Core.FastingPolicy.StatusPlanned); break;
            case MochiDock.Core.FastingAction.AutoPlan: AutoPlanQadha(); break;
            case MochiDock.Core.FastingAction.RamadanFasted: MarkRamadanDay(date, MochiDock.Core.FastingPolicy.StatusFasted); break;
            case MochiDock.Core.FastingAction.RamadanMissed: MarkRamadanDay(date, MochiDock.Core.FastingPolicy.StatusMissed); break;
            case MochiDock.Core.FastingAction.RamadanClear: MarkRamadanDay(date, null); break;
        }
    }

    public string? GetRamadanStatus(DateTime date)
    {
        if (!EnableFastingTracker) return null;
        string key = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return _fastingService.Data.RamadanDays.TryGetValue(key, out var st) ? st : null;
    }

    public bool MarkRamadanDay(DateTime date, string? status)
    {
        bool showMissedHint = string.Equals(status, MochiDock.Core.FastingPolicy.StatusMissed, StringComparison.OrdinalIgnoreCase)
            && !_fastingService.Data.RamadanDays.Values.Any(v => string.Equals(v, MochiDock.Core.FastingPolicy.StatusMissed, StringComparison.OrdinalIgnoreCase));
        MochiDock.Core.FastingPolicy.SetRamadanDay(_fastingService.Data, date, status);
        SaveFasting();
        return showMissedHint;
    }

    public string? GetQadhaStatus(DateTime date)
    {
        if (!EnableFastingTracker) return null;
        string key = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return _fastingService.Data.QadhaDays.TryGetValue(key, out var st) ? st : null;
    }

    public void AdjustQadhaOpening(int delta)
    {
        _fastingService.Data.OpeningQadhaBalance = Math.Max(0, _fastingService.Data.OpeningQadhaBalance + delta);
        SaveFasting();
    }

    public void AdjustRamadanOffset(int delta)
    {
        _fastingService.Data.RamadanStartOffsetDays = Math.Clamp(_fastingService.Data.RamadanStartOffsetDays + delta, -2, 2);
        SaveFasting();
    }

    /// <summary>The row button: a future day is planned or unplanned; today or a past day is marked done or not done.</summary>
    public void ToggleQadhaDay(DateTime date)
    {
        string? status = GetQadhaStatus(date);
        bool future = date.Date > DateTime.Today;
        string target = future ? MochiDock.Core.FastingPolicy.StatusPlanned : MochiDock.Core.FastingPolicy.StatusDone;
        if (future && status != target) PlanFastingDay(date);
        else MarkFastingDay(date, status == target ? null : target);
    }

    public bool ToggleRamadanDay(DateTime date)
    {
        string key = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var map = _fastingService.Data.RamadanDays;
        bool showMissedHint = false;
        if (!map.TryGetValue(key, out var cur) || string.IsNullOrEmpty(cur))
            map[key] = MochiDock.Core.FastingPolicy.StatusFasted;
        else if (cur == MochiDock.Core.FastingPolicy.StatusFasted)
        {
            showMissedHint = !map.Values.Any(v => string.Equals(v, MochiDock.Core.FastingPolicy.StatusMissed, StringComparison.OrdinalIgnoreCase));
            map[key] = MochiDock.Core.FastingPolicy.StatusMissed;
        }
        else
            map.Remove(key);
        SaveFasting();
        return showMissedHint;
    }

    // A day logged as missed is not counted down.
    private bool IsFastedRamadanDay(DateTime date) =>
        MochiDock.Core.FastingPolicy.IsRamadan(date, _fastingService.Data.RamadanStartOffsetDays) &&
        GetRamadanStatus(date) != MochiDock.Core.FastingPolicy.StatusMissed;

    private MochiDock.Core.RamadanCountdown? Ramadan =>
        EnableFastingTracker && _settings.EnablePrayerTimes ? _currentPrayerSchedule?.RamadanCountdown(IsFastedRamadanDay) : null;

    private bool IsPlannedQadhaDay(DateTime date) => GetQadhaStatus(date) == MochiDock.Core.FastingPolicy.StatusPlanned;

    // Ramadan or a planned qadha fast. The capsule's badge and the prayer names stay with Ramadan.
    private MochiDock.Core.RamadanCountdown? Fast =>
        EnableFastingTracker && _settings.EnablePrayerTimes ? _currentPrayerSchedule?.RamadanCountdown(d => IsFastedRamadanDay(d) || IsPlannedQadhaDay(d)) : null;

    /// <summary>For a planned qadha fast of today: "Iftar in 2h 14m · 17:32", or that it can be ticked. Null on other days and without prayer times.</summary>
    public string? GetQadhaFastText(DateTime date) =>
        _settings.EnablePrayerTimes && date.Date == DateTime.Today && IsPlannedQadhaDay(date) ? _currentPrayerSchedule?.FastText(date) : null;

    /// <summary>"Iftar in 2h 14m · 17:32" at the top of the Prayer card on fasting days while the fasting tracker is on; otherwise empty.</summary>
    public string RamadanText => Fast is { } next ? next.Line(TimeZoneInfo.FindSystemTimeZoneById(_currentPrayerSchedule!.TimeZoneId)) : "";

    /// <summary>The next prayer's name, or "Iftar" while a fasted Ramadan day waits for its Maghrib. Empty without prayer times.</summary>
    public string NextPrayerLabel =>
        _currentPrayerSchedule is { NextPrayer: { } next } schedule
            ? Ramadan is { Kind: MochiDock.Core.RamadanMoment.Iftar } iftar && iftar.At == schedule.NextPrayerInstant ? iftar.Name : next.Name
            : "";

    // The last half hour before iftar or imsak borrows the weather's place beside the clock. Only when the badge would really show:
    // with the Pomodoro timer or a notice in the capsule the weather stays.
    private bool IsRamadanBadgeDue =>
        (_settings?.ShowPrayerInCapsule ?? true) && Ramadan?.Badge != null && _currentPrayerSchedule?.NextPrayer != null &&
        !IsPomodoroInMainPill && !IsStatsShownInCapsule && !IsHardwareNoticeVisible;

    private DateTimeOffset? _lastImsakReminder;

    // Called once a minute. Chosen by the user for the time before dawn, so quiet hours do not hold it; a snooze does.
    private void CheckImsakReminder()
    {
        if (_settings.ImsakReminderMinutes <= 0 || _isWorkstationLocked || DateTime.Now < _snoozedUntil) return;
        if (Fast is not { } next || !MochiDock.Core.RamadanClock.ReminderDue(next, _settings.ImsakReminderMinutes, _lastImsakReminder)) return;
        _lastImsakReminder = next.At;
        if (!IsPrayerSoundSilent) _ = PlayImsakToneAsync();
        ShowCapsuleNotice(MochiDock.Core.CapsuleNoticeKind.Fasting, RamadanText, 60);
        NotifyHardwareNotice();
    }

    // Always the short tone: the Adzan recording belongs to the prayer itself.
    private async Task PlayImsakToneAsync()
    {
        try { await PrayerAudio.PlayAsync("Tone", PrayerAudioVolume, ""); }
        catch (Exception ex) { AppLog.Warn("Reminder", ex); }
    }

    // Called once a minute. A reminder that cannot be shown now (gaming, locked, another notice) is tried again next minute.
    private void CheckFastingReminder()
    {
        if (!EnableFastingTracker || !EnableFastingReminder || !_settings.EnablePrayerTimes) return;
        if (MochiDock.Core.FastingPolicy.ReminderDue(_fastingService.Data, DateTime.Now, _currentPrayerSchedule?.Isha.Time) is not { } day) return;
        if (_hardwarePresentationSuppressed || _wasGaming || _isWorkstationLocked || !_displayAwake ||
            IsNotificationInMainPill || IsPrayerArrivalVisible || IsPrayerReminderVisible || !ShouldShowNotification("Prayer")) return;

        string text = "Qadha fast tomorrow";
        if (_prayerTimesService.Location is { } location &&
            FastingDayLength.Imsak(location.Latitude, location.Longitude, location.Zone, _settings.PrayerCalculationMethod,
                DateTime.Today.AddDays(1)) is { } imsak)
            text += $" · Imsak {imsak:hh\\:mm}";
        _fastingService.Data.LastReminderDate = day;
        _fastingService.Save();
        ShowCapsuleNotice(MochiDock.Core.CapsuleNoticeKind.Fasting, text, 15);
        NotifyHardwareNotice();
    }

    // Pomodoro Widget
    public bool IsPomodoroInMainPill =>
        !IsMinimalDotActive &&
        _pomodoroService != null && _pomodoroService.IsActive &&
        !HasActiveMedia && !IsStatsShownInCapsule && !IsNotificationInMainPill && !IsPrayerReminderVisible && !IsPrayerArrivalVisible &&
        !IsMeetingInMainPill;

    public bool IsBothPomodoroAndWeatherInMainPill => IsPomodoroInMainPill && IsWeatherInMainPill;

    public string PomodoroPillText => _pomodoroService != null && _pomodoroService.IsActive
        ? $"{_pomodoroService.FormattedTime} · {(_pomodoroService.State == PomodoroState.Break ? "Break" : (_pomodoroService.State == PomodoroState.Paused ? "Paused" : "Focus"))}"
        : "";

    public string PomodoroTimeDisplay => _pomodoroService?.FormattedTime ?? MochiDock.Core.FocusLengths.Clock(TimeSpan.FromMinutes(FocusMinutes));
    public double PomodoroProgress
    {
        get => _pomodoroService?.ProgressPercentage ?? 0;
        set { }
    }
    public string PomodoroStateText => _pomodoroService?.State switch
    {
        PomodoroState.Working => "FOCUSING",
        PomodoroState.Break => "ON BREAK",
        PomodoroState.Paused => "PAUSED",
        _ => "FOCUS"
    };
    public string PomodoroModeLabel => _pomodoroService?.State switch
    {
        PomodoroState.Working => "Stay focused! You got this.",
        PomodoroState.Break => "Take a deep breath and stretch.",
        PomodoroState.Paused => "Timer paused.",
        _ => FocusTask is { } task
            ? (task.FocusMinutes > 0 ? $"{MochiDock.Core.ScheduleCards.Span(TimeSpan.FromMinutes(task.FocusMinutes))} on this task so far" : "Ready to start")
            : $"{FocusMinutes}m Focus / {FocusBreakMinutes}m Break"
    };
    public string PomodoroPlayPauseIcon => (_pomodoroService?.IsRunning ?? false) ? "⏸" : "▶";
    public string PomodoroPlayPauseLabel => (_pomodoroService?.IsRunning ?? false) ? "Pause" : "Start";

    public PrayerSchedule? CurrentPrayerSchedule
    {
        get => _currentPrayerSchedule;
        set { _currentPrayerSchedule = value; OnPropertyChanged(); NotifyPrayerPresentation(); }
    }

    public bool EnablePrayerTimes
    {
        get => _settings?.EnablePrayerTimes ?? true;
        set
        {
            if (_settings != null && _settings.EnablePrayerTimes != value)
            {
                if (!value) { PrayerAudio.Stop(); _prayerCancellation?.Cancel(); } else { _ = UpdatePrayerLocationAndScheduleAsync(); }
                UpdateSettings(x => x.EnablePrayerTimes = value);
                OnPropertyChanged();
                NotifyPrayerPresentation();
                if (!value && ActiveCardType == IslandCardType.Prayer) ActiveCardType = IslandCardType.Media;
            }
        }
    }

    public bool EnablePrayerPreNotification
    {
        get => _settings?.EnablePrayerPreNotification ?? true;
        set
        {
            if (_settings != null && _settings.EnablePrayerPreNotification != value)
            {
                UpdateSettings(x => x.EnablePrayerPreNotification = value);
                OnPropertyChanged();
                NotifyPrayerPresentation();
            }
        }
    }

    public string PrayerSoundMode
    {
        get => _settings?.PrayerSoundMode ?? "Tone";
        set
        {
            string normalized = MochiDock.Core.PrayerTime.NormalizeSound(value);
            if (_settings != null && !string.Equals(_settings.PrayerSoundMode, normalized, StringComparison.Ordinal))
            {
                PrayerAudio.Stop();
                UpdateSettings(x => x.PrayerSoundMode = normalized);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPrayerSoundAdzan));
                OnPropertyChanged(nameof(IsPrayerSoundTone));
                OnPropertyChanged(nameof(IsPrayerSoundSilent));
            }
        }
    }

    public int PrayerAudioVolume
    {
        get => MochiDock.Core.PrayerTime.ClampVolumePercent(_settings?.PrayerAudioVolume ?? MochiDock.Core.PrayerTime.DefaultVolumePercent);
        set
        {
            int clamped = MochiDock.Core.PrayerTime.ClampVolumePercent(value);
            if (_settings == null || _settings.PrayerAudioVolume == clamped) return;
            UpdateSettings(x => x.PrayerAudioVolume = clamped);
            PrayerAudio.SetVolume(clamped);
            OnPropertyChanged();
        }
    }

    public string PrayerAudioPath
    {
        get => _settings?.PrayerAudioWavPath ?? "";
        set
        {
            string trimmed = (value ?? "").Trim();
            if (_settings == null || string.Equals(_settings.PrayerAudioWavPath, trimmed, StringComparison.Ordinal)) return;
            PrayerAudio.Stop();
            UpdateSettings(x => x.PrayerAudioWavPath = trimmed);
            OnPropertyChanged();
        }
    }

    public bool IsPrayerSoundAdzan => PrayerSoundMode == "Adzan";
    public bool IsPrayerSoundTone => PrayerSoundMode == "Tone";
    public bool IsPrayerSoundSilent => PrayerSoundMode == "Silent";

    private readonly MochiDock.Core.PrayerCountdownState _prayerCountdown = new();
    /// <summary>
    /// The countdown with its OK button. Never during a game: it would hide the FPS readout for up to 10 minutes, and the click-through
    /// capsule leaves OK out of reach. A short line says it there instead (<see cref="AnnouncePrayerInGame"/>).
    /// </summary>
    public bool IsPrayerReminderVisible => _settings.EnablePrayerTimes && _settings.EnablePrayerPreNotification && _settings.ShowPrayerInCapsule && !_isWorkstationLocked && !_wasGaming && !IsNotificationInMainPill && ShouldShowNotification("Prayer") && CurrentPrayerSchedule?.NextPrayerInstant is { } at && _prayerCountdown.Evaluate($"{CurrentPrayerSchedule.Latitude}|{CurrentPrayerSchedule.Longitude}|{CurrentPrayerSchedule.NextPrayer?.Name}|{at:O}", at, CurrentPrayerSchedule.NowUtc);
    public string PrayerReminderText => CurrentPrayerSchedule?.NextPrayerInstant is { } at ? $"{NextPrayerLabel} {MochiDock.Core.PrayerCountdownState.Minutes(at, CurrentPrayerSchedule.NowUtc)} min" : "";
    // Silent, like the reminder it stands in for; the line goes away by itself after a few seconds.
    private void AnnouncePrayerInGame()
    {
        if (!_wasGaming || !_settings.EnablePrayerTimes || !_settings.ShowPrayerInCapsule || CurrentPrayerSchedule?.NextPrayerInstant is not { } at) return;
        ShowGamingPassThrough($"{NextPrayerLabel} in {MochiDock.Core.PrayerCountdownState.Minutes(at, CurrentPrayerSchedule.NowUtc)} min", sound: false);
    }
    public void AcknowledgePrayerCountdown() { _prayerCountdown.Acknowledge(); NotifyPrayerPresentation(); }

    private DateTimeOffset _prayerArrivalUntil;
    private readonly DispatcherTimer _prayerArrivalTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private string _prayerArrivalTitle = "";
    private string _prayerArrivalSubtitle = "";

    public bool IsPrayerArrivalVisible =>
        _settings.EnablePrayerTimes && _settings.ShowPrayerInCapsule &&
        !_isWorkstationLocked && _displayAwake && !_wasGaming &&
        !IsNotificationInMainPill && ShouldShowNotification("Prayer") &&
        DateTimeOffset.UtcNow < _prayerArrivalUntil;

    public string PrayerArrivalTitle => _prayerArrivalTitle;
    public string PrayerArrivalSubtitle => _prayerArrivalSubtitle;

    public void ShowPrayerArrival(string prayerName, DateTimeOffset prayerAt, string city)
    {
        string displayName = prayerName.Equals("Asr", StringComparison.OrdinalIgnoreCase) ? "Ashar" : prayerName;
        _prayerArrivalTitle = $"It's time for {displayName}";
        string timePart = prayerAt.ToString("HH:mm");
        if (CurrentPrayerSchedule != null && !string.IsNullOrWhiteSpace(CurrentPrayerSchedule.TimeZoneId))
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(CurrentPrayerSchedule.TimeZoneId);
                timePart = TimeZoneInfo.ConvertTime(prayerAt, zone).ToString("HH:mm");
            }
            catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("ViewModel", logEx); }
        }
        string cityPart = !string.IsNullOrWhiteSpace(city) ? city : (CurrentPrayerSchedule?.PlaceName ?? "");
        _prayerArrivalSubtitle = !string.IsNullOrWhiteSpace(cityPart) ? $"{timePart} · {cityPart}" : timePart;
        _prayerArrivalUntil = DateTimeOffset.UtcNow.AddSeconds(60);
        _prayerArrivalTimer?.Stop();
        _prayerArrivalTimer?.Start();
        NotifyPrayerArrival();
        ShowMoment(MascotMood.Praying, TimeSpan.FromSeconds(60));
        RaiseCompanionSpeech(_prayerArrivalTitle, 8000);
    }

    public void DismissPrayerArrival()
    {
        _prayerArrivalUntil = default;
        _prayerArrivalTimer?.Stop();
        PrayerAudio.Stop();
        NotifyPrayerArrival();
    }

    private void NotifyPrayerArrival()
    {
        OnPropertyChanged(nameof(IsPrayerArrivalVisible));
        OnPropertyChanged(nameof(PrayerArrivalTitle));
        OnPropertyChanged(nameof(PrayerArrivalSubtitle));
        NotifyPrayerPresentation();
    }

    private void NotifyPrayerPresentation()
    {
        OnPropertyChanged(nameof(IsPrayerReminderVisible));
        OnPropertyChanged(nameof(IsHardwareNoticeVisible));
        OnPropertyChanged(nameof(PrayerReminderText));
        OnPropertyChanged(nameof(IsWeatherInPrayerReminder));
        OnPropertyChanged(nameof(IsWeatherInMainPill));
        OnPropertyChanged(nameof(IsWeatherInGamingReadout));
        OnPropertyChanged(nameof(IsPomodoroInMainPill));
        OnPropertyChanged(nameof(IsBothPomodoroAndWeatherInMainPill));
        OnPropertyChanged(nameof(HasCompactLyricRomaji));
        OnPropertyChanged(nameof(IsAudioWaveformVisible));
        OnPropertyChanged(nameof(CompactCapsuleText));
        OnPropertyChanged(nameof(IsCompactMarqueeEnabled));
        OnPropertyChanged(nameof(IsMinimalDotActive));
        OnPropertyChanged(nameof(IsCompactTextVisible));
        OnPropertyChanged(nameof(IsRestingClockPill));
        OnPropertyChanged(nameof(IsPrayerBesideClock));
        OnPropertyChanged(nameof(PrayerBadgeText));
        OnPropertyChanged(nameof(RamadanText));
    }
    /// <summary>
    /// The next prayer is shown as a badge beside the resting clock (crescent, "Fajr 4h 12m") when weather is not in the capsule, and in
    /// the last half hour before iftar or imsak also in place of the weather. The clock always stays: the badge takes the weather's place, never the time's. Anything that takes the capsule (media,
    /// notifications, the Pomodoro timer, a meeting, the prayer reminder or arrival, a hardware notice, pinned stats) hides it.
    /// </summary>
    public bool IsPrayerBesideClock =>
        !IsMinimalDotActive &&
        (_settings?.ShowPrayerInCapsule ?? true) &&
        _currentPrayerSchedule?.NextPrayer != null &&
        !IsWeatherDue && !IsAgentAskingBesideClock &&
        !HasActiveMedia && !IsStatsShownInCapsule && !IsNotificationInMainPill && !IsPomodoroInMainPill && !IsMeetingInMainPill &&
        !IsPrayerReminderVisible && !IsPrayerArrivalVisible && !IsHardwareNoticeVisible;

    /// <summary>
    /// The badge text beside the clock (after its crescent icon): the next prayer and the time left, "Fajr 3h 37m". On Ramadan days
    /// the last half hour before iftar or imsak shows that instead.
    /// </summary>
    public string PrayerBadgeText =>
        _currentPrayerSchedule is { NextPrayer: { } next, NextPrayerInstant: { } at } schedule
            ? Ramadan?.Badge ?? $"{next.Name} {MochiDock.Core.TaskbarReadouts.FormatPrayerCountdown(at - schedule.NowUtc)}"
            : "";

    private long _prayerLocationGeneration;
    public async Task UpdatePrayerLocationAndScheduleAsync()
    {
        long generation = ++_prayerLocationGeneration;
        _prayerCancellation?.Cancel(); ++_prayerGeneration; CurrentPrayerSchedule = null; PrayerAudio.Stop();
        string city = _settings.WeatherCity;
        if (!string.Equals(_prayerTimesService.Location?.City, city, StringComparison.OrdinalIgnoreCase))
            _prayerTimesService.ClearLocation();
        try
        {
            var location = await _weatherService.ResolveLocationAsync(city);
            if (generation != _prayerLocationGeneration || city != _settings.WeatherCity) return;
            if (!location.Success)
            {
                if (!await _prayerTimesService.RestoreCachedLocationAsync(city)) throw new InvalidOperationException("Cannot resolve prayer location. Connect once to resolve this city.");
                if (generation != _prayerLocationGeneration || city != _settings.WeatherCity) return;
            }
            else _prayerTimesService.SetCoordinates(location.Latitude, location.Longitude, city, location.ShortName);
            await UpdatePrayerScheduleAsync();
        }
        catch (Exception ex) { if (generation == _prayerLocationGeneration) { CurrentPrayerSchedule = null; PrayerError = ex.Message; OnPropertyChanged(nameof(PrayerError)); } }
    }
    private long _prayerGeneration;
    private CancellationTokenSource? _prayerCancellation;
    private readonly MochiDock.Core.PrayerReminderGate _prayerReminders = new();
    private DateTimeOffset _lastPrayerAttempt;
    public string PrayerError { get; private set; } = "";
    public async Task UpdatePrayerScheduleAsync()
    {
        if (!_settings.EnablePrayerTimes) return;
        long generation = ++_prayerGeneration;
        _prayerCancellation?.Cancel(); _prayerCancellation?.Dispose(); _prayerCancellation = new();
        var token = _prayerCancellation.Token;
        _lastPrayerAttempt = DateTimeOffset.UtcNow;
        try
        {
            var schedule = await _prayerTimesService.FetchOrCalculateScheduleAsync(DateTime.UtcNow.Date, _settings.PrayerCalculationMethod, token);
            if (generation != _prayerGeneration || token.IsCancellationRequested) return;
            CurrentPrayerSchedule = schedule; PrayerError = "";
            _prayerReminders.Reset(DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (generation == _prayerGeneration) { CurrentPrayerSchedule = null; PrayerError = ex.Message; } }
        OnPropertyChanged(nameof(PrayerError));
    }
    private (string Id, TimeZoneInfo Tz)? _cachedPrayerTz;
    private string? _lastPrayerCountdown;

    public void UpdatePrayerSchedule()
    {
        if (!_settings.EnablePrayerTimes) { PrayerAudio.Stop(); return; }
        var now = DateTimeOffset.UtcNow;
        var schedule = CurrentPrayerSchedule;
        if (schedule == null)
        {
            if ((now - _lastPrayerAttempt).TotalSeconds >= 30)
            {
                _lastPrayerAttempt = now;
                bool needsLocation = _prayerTimesService.Location == null ||
                    !string.Equals(_prayerTimesService.Location.City, _settings.WeatherCity, StringComparison.OrdinalIgnoreCase);
                _ = needsLocation ? UpdatePrayerLocationAndScheduleAsync() : UpdatePrayerScheduleAsync();
            }
            return;
        }
        schedule.UpdateCountdown();
        if (!string.Equals(_lastPrayerCountdown, schedule.CountdownText, StringComparison.Ordinal))
        {
            _lastPrayerCountdown = schedule.CountdownText;
            NotifyPrayerPresentation();
        }
        if (_cachedPrayerTz is not { } tzEntry || !string.Equals(tzEntry.Id, schedule.TimeZoneId, StringComparison.Ordinal))
        {
            tzEntry = (schedule.TimeZoneId, TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId));
            _cachedPrayerTz = tzEntry;
        }
        var date = TimeZoneInfo.ConvertTime(now, tzEntry.Tz).Date;
        if (date != schedule.Date.Date) { if ((now - _lastPrayerAttempt).TotalSeconds >= 30) _ = UpdatePrayerScheduleAsync(); return; }
        if (_isWorkstationLocked) { _prayerReminders.Reset(now); DismissPrayerArrival(); return; }
        if (_prayerArrivalUntil != default && now >= _prayerArrivalUntil) { DismissPrayerArrival(); }
        foreach (var prayer in schedule.Instants())
        {
            string key = $"{schedule.Latitude}|{schedule.Longitude}|{prayer.Name}|{prayer.At:O}";
            if (_settings.EnablePrayerPreNotification && _prayerReminders.Due(key + "-pre", prayer.At.AddMinutes(-10), now) && ShouldShowNotification("Prayer"))
            { OnPropertyChanged(nameof(IsPrayerReminderVisible)); AnnouncePrayerInGame(); }
            if (_prayerReminders.Due(key, prayer.At, now))
            {
                _ = PlayPrayerEventAsync();
                if (_settings.EnablePrayerTimes && _settings.ShowPrayerInCapsule && ShouldShowNotification("Prayer"))
                {
                    ShowPrayerArrival(prayer.Name, prayer.At, schedule.PlaceName);
                }
            }
        }
        _prayerReminders.Advance(now);
    }
    private async Task PlayPrayerEventAsync()
    {
        try { await PrayerAudio.PlayAsync(PrayerSoundMode, PrayerAudioVolume, PrayerAudioPath); }
        catch (Exception ex) { PrayerError = ex.Message; OnPropertyChanged(nameof(PrayerError)); }
    }
    /// <summary>Plays the prayer chime once for the current sound mode (silent plays nothing); used when the user picks Tone.</summary>
    public void PreviewPrayerSound() => _ = PlayPrayerEventAsync();
    /// <summary>Read-only Pomodoro reading for the dashboard pipe: phase, time left and phase length.</summary>
    public (PomodoroState Phase, TimeSpan Remaining, TimeSpan Total) PomodoroReading =>
        (_pomodoroService.State, _pomodoroService.RemainingTime, _pomodoroService.TotalDuration);

    public void TogglePomodoro() => _pomodoroService.TogglePlayPause();
    /// <summary>Ends the session and lets go of its task; the time so far still counts for it.</summary>
    public void ResetPomodoro()
    {
        CreditFocusTask();
        _focusTaskId = null;
        _pomodoroService.Reset();
    }
    public void StartPomodoro(int minutes)
    {
        CreditFocusTask();
        _pomodoroService.StartWork(minutes);
    }
    public void StartPomodoroBreak(int minutes)
    {
        CreditFocusTask();
        _pomodoroService.StartBreak(minutes);
    }
}
