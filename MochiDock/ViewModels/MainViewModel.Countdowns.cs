using System;
using System.Collections.Generic;
using System.Linq;
using MochiDock.Core;

namespace MochiDock.ViewModels;

// The Countdowns tab (countdowns and daily habits), the Week in review tab and the Room tab: their state and actions. The countdown and
// habit lists live in the settings (they export with them); habit ticks, the week's numbers and the Room's unlocks are in the activity
// ledger (MainViewModel.Activity.cs).
public partial class MainViewModel
{
    private DateTime _countdownsDay;
    private IReadOnlyList<UpcomingCountdown> _upcomingCountdowns = Array.Empty<UpcomingCountdown>();

    // ---- Countdowns ----

    /// <summary>The countdowns still ahead, nearest first, with the next holiday and the birthday added when those options are on.</summary>
    public IReadOnlyList<UpcomingCountdown> UpcomingCountdowns => _upcomingCountdowns;

    public IReadOnlyList<HabitDefinition> Habits => _settings.Habits;

    /// <summary>The capsule line for the nearest flagged countdown within a week ("Trip · 12d"), or empty.</summary>
    public string CountdownCapsuleText =>
        ShowCountdownsTab && (_settings?.ShowCountdownInCapsule ?? false) && CountdownPolicy.ForCapsule(_upcomingCountdowns) is { } c
            ? CountdownPolicy.CapsuleText(c.Title, c.DaysLeft)
            : "";

    /// <summary>
    /// The resting capsule shows the nearest countdown: below media, notifications, game and pinned-stats readouts, prayer notices, the
    /// meeting countdown and the focus timer; above the weather clock and the prayer badge.
    /// </summary>
    public bool IsCountdownInMainPill =>
        !IsMinimalDotActive && !_wasGaming && !HasActiveMedia && !IsStatsShownInCapsule && !IsNotificationInMainPill &&
        !IsPrayerReminderVisible && !IsPrayerArrivalVisible && !IsHardwareNoticeVisible && !IsMeetingInMainPill && !IsPomodoroInMainPill &&
        CountdownCapsuleText.Length > 0;

    public bool ShowCountdownInCapsule
    {
        get => _settings.ShowCountdownInCapsule;
        set { UpdateSettings(x => x.ShowCountdownInCapsule = value); OnPropertyChanged(); RefreshCountdowns(); }
    }

    public bool CountdownNextHoliday
    {
        get => _settings.CountdownNextHoliday;
        set { UpdateSettings(x => x.CountdownNextHoliday = value); OnPropertyChanged(); RefreshCountdowns(); }
    }

    public bool CountdownBirthday
    {
        get => _settings.CountdownBirthday;
        set { UpdateSettings(x => x.CountdownBirthday = value); OnPropertyChanged(); RefreshCountdowns(); }
    }

    /// <summary>Recomputes the upcoming list (on a new day and after any change) and the capsule line.</summary>
    public void RefreshCountdowns()
    {
        if (_settings == null) return;
        var today = DateTime.Today;
        _countdownsDay = today;
        var list = CountdownPolicy.Upcoming(_settings.Countdowns, today).ToList();
        if (_settings.CountdownBirthday && MascotTriggers.ParseMonthDay(_settings.BirthdayMonthDay) is { } md)
        {
            var birthday = new Countdown { Id = "auto-birthday", Title = "Birthday", RepeatsYearly = true, ShowInCapsule = true,
                Date = CountdownPolicy.FormatDate(new DateTime(2000, md.Month, md.Day)) };
            if (CountdownPolicy.Next(birthday, today) is { } next)
                list.Add(new UpcomingCountdown(birthday.Id, "🎂 Birthday", next, (next - today).Days, true, true));
        }
        if (_settings.CountdownNextHoliday)
        {
            // Each enabled country's next holiday (Settings > Calendar), with its flag in the card.
            foreach (var (date, holiday) in HolidayEngine.NextPerCountry(today, _settings.ShowJapanHolidays, _settings.ShowIndonesiaHolidays))
                list.Add(new UpcomingCountdown($"auto-holiday-{holiday.Country}", holiday.NameEn, date, (date - today).Days, false, true, holiday.Country));
        }
        _upcomingCountdowns = list.OrderBy(u => u.Date).ThenBy(u => u.IsAutomatic).ToList();
        OnPropertyChanged(nameof(UpcomingCountdowns));
        OnPropertyChanged(nameof(CountdownCapsuleText));
        RaiseCapsuleStateChanged();
    }

    public Countdown? FindCountdown(string id) => _settings.Countdowns.FirstOrDefault(c => c.Id == id);

    /// <summary>Adds or updates a countdown. False (and nothing saved) when the title is empty or the date unreadable.</summary>
    public bool SaveCountdown(string? id, string title, DateTime date, bool repeatsYearly, bool showInCapsule)
    {
        title = (title ?? "").Trim();
        if (title.Length == 0) return false;
        UpdateSettings(x =>
        {
            var existing = id == null ? null : x.Countdowns.FirstOrDefault(c => c.Id == id);
            var target = existing ?? new Countdown();
            target.Title = title;
            target.Date = CountdownPolicy.FormatDate(date);
            target.RepeatsYearly = repeatsYearly;
            target.ShowInCapsule = showInCapsule;
            if (existing == null) x.Countdowns.Add(target);
        });
        RefreshCountdowns();
        return true;
    }

    public void DeleteCountdown(string id)
    {
        UpdateSettings(x => x.Countdowns.RemoveAll(c => c.Id == id));
        RefreshCountdowns();
    }

    // ---- Habits ----

    public bool AddHabit(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return false;
        if (name.Length > 40) name = name[..40].TrimEnd();
        UpdateSettings(x => x.Habits.Add(new HabitDefinition { Name = name }));
        OnPropertyChanged(nameof(Habits));
        return true;
    }

    public void DeleteHabit(string id)
    {
        UpdateSettings(x => x.Habits.RemoveAll(h => h.Id == id));
        OnPropertyChanged(nameof(Habits));
    }

    // ---- Week in review ----

    public bool WeekReviewNotice
    {
        get => _settings.WeekReviewNotice;
        set { UpdateSettings(x => x.WeekReviewNotice = value); OnPropertyChanged(); }
    }

    /// <summary>The review of the week that starts on <paramref name="weekStart"/> (this week when null), up to now.</summary>
    public WeekReviewResult BuildWeekReview(DateTime? weekStart = null)
    {
        var now = DateTime.Now;
        var start = weekStart ?? GamePlaytimeLedger.WeekStart(now, _settings.WeekStartsOnMonday);
        var events = CalendarFeed?.Events ?? (IReadOnlyList<AgendaEvent>)Array.Empty<AgendaEvent>();
        return WeekReview.Build(Activity, _playtime.Ledger, events, start, now);
    }

    public DateTime ThisWeekStart => GamePlaytimeLedger.WeekStart(DateTime.Now, _settings.WeekStartsOnMonday);

    // ---- Room ----

    /// <summary>The accessory the mascot wears now: the one chosen in the Room, if it is unlocked.</summary>
    public string? WornAccessory => AccessoryCatalog.Worn(_settings?.MascotAccessory, Activity.UnlockedAccessories);

    public bool IsAccessoryUnlocked(string id) => Activity.UnlockedAccessories.Contains(id, StringComparer.OrdinalIgnoreCase);

    /// <summary>Puts an unlocked accessory on (or takes it off with null).</summary>
    public void WearAccessory(string? id)
    {
        if (id != null && !IsAccessoryUnlocked(id)) return;
        UpdateSettings(x => x.MascotAccessory = id ?? "");
        OnPropertyChanged(nameof(WornAccessory));
        Controls.MascotControl.CurrentAccessory = WornAccessory ?? "";
    }

    public MascotKind CurrentMascotKind => MascotChoice.Resolve(_settings.Mascot, _settings.CapsuleTheme);
    public string CurrentMascotName => MascotChoice.DisplayName(CurrentMascotKind);
}
