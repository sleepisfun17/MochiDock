using System;
using System.Collections.Generic;
using System.Linq;
using MochiDock.Core;

namespace MochiDock.ViewModels;

// The Countdowns tab (countdowns and daily habits), the Week in review tab and the Room tab: their state and actions. Countdowns come
// from the linked calendars, holidays and the birthday; the habit list lives in the settings (it exports with them); habit ticks, the
// week's numbers and the Room's unlocks are in the activity ledger (MainViewModel.Activity.cs).
public partial class MainViewModel
{
    private DateTime _countdownsDay;
    private IReadOnlyList<UpcomingCountdown> _upcomingCountdowns = Array.Empty<UpcomingCountdown>();

    // ---- Countdowns ----

    /// <summary>
    /// The linked calendars' all-day events ahead, nearest first, with the next holiday and the birthday added when those options are on.
    /// </summary>
    public IReadOnlyList<UpcomingCountdown> UpcomingCountdowns => _upcomingCountdowns;

    public bool HasCalendar => CalendarFeed?.IsConnected ?? false;

    private void OnCountdownCalendarChanged() => App.BeginOnUI(RefreshCountdowns);

    public IReadOnlyList<HabitDefinition> Habits => _settings.Habits;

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

    /// <summary>Recomputes the upcoming list (on a new day and after any change).</summary>
    public void RefreshCountdowns()
    {
        if (_settings == null) return;
        var today = DateTime.Today;
        _countdownsDay = today;
        var list = new List<UpcomingCountdown>();
        if (_settings.CountdownBirthday && MascotTriggers.ParseMonthDay(_settings.BirthdayMonthDay) is { } md)
        {
            var birthday = new Countdown { Id = "auto-birthday", Title = "Birthday", RepeatsYearly = true,
                Date = CountdownPolicy.FormatDate(new DateTime(2000, md.Month, md.Day)) };
            if (CountdownPolicy.Next(birthday, today) is { } next)
                list.Add(new UpcomingCountdown(birthday.Id, birthday.Title, next, (next - today).Days, true));
        }
        if (_settings.CountdownNextHoliday)
        {
            // Each enabled country's next holiday (Settings > Calendar), with its flag in the card.
            foreach (var (date, holiday) in HolidayEngine.NextPerCountry(today, _settings.ShowJapanHolidays, _settings.ShowIndonesiaHolidays, _settings.CountJointLeaveAsDayOff))
                list.Add(new UpcomingCountdown($"auto-holiday-{holiday.Country}", holiday.NameEn, date, (date - today).Days, true, holiday.Country));
            list.AddRange(MyDays.Countdowns(_settings.MyDays, today));
        }
        _upcomingCountdowns = CountdownPolicy.Merge(list, CountdownPolicy.FromCalendar(CalendarFeed?.Events, today));
        OnPropertyChanged(nameof(UpcomingCountdowns));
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
