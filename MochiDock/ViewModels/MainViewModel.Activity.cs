using System;
using System.Linq;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// The daily activity ledger (focus minutes, tasks done, messages, pets, faces, habit ticks), which the Week, Countdowns and Room tabs
// read. Everything is recorded on the UI thread; the store snapshots on each change and writes in the background.
public partial class MainViewModel
{
    private readonly ActivityStore _activity = new();
    private string _lastMoodMinute = "";

    /// <summary>The ledger the activity cards read. Change it only through the Record methods so it is saved.</summary>
    public ActivityLedger Activity => _activity.Ledger;

    /// <summary>Raised after anything was recorded, so open activity cards can refresh.</summary>
    public event Action? ActivityChanged;

    public System.Threading.Tasks.Task FlushActivityAsync() => System.Threading.Tasks.Task.WhenAll(_activity.FlushAsync(), _settingsLink?.FlushAsync() ?? System.Threading.Tasks.Task.CompletedTask, _recordsLink?.FlushAsync() ?? System.Threading.Tasks.Task.CompletedTask);

    private void RecordActivity(Action<ActivityLedger> change)
    {
        try { _activity.Change(change); }
        catch (Exception ex) { AppLog.Warn("Activity", ex); return; }
        CheckAccessoryUnlocks();
        ActivityChanged?.Invoke();
    }

    /// <summary>A focus session's work phase finished.</summary>
    private void RecordFocusFinished(TimeSpan length) =>
        RecordActivity(l => l.AddFocus(DateTime.Now, (int)Math.Round(length.TotalMinutes)));

    private void RecordTaskToggled(bool nowDone, DateTime? wasCompletedAt) =>
        RecordActivity(l => { if (nowDone) l.AddTaskDone(DateTime.Now); else l.RemoveTaskDone(wasCompletedAt ?? DateTime.Now); });

    /// <summary>A message arrived (shown or not), for the week's message counts.</summary>
    private void RecordMessage(string source) => RecordActivity(l => l.AddMessage(DateTime.Now, source));

    private void RecordPet() => RecordActivity(l => l.AddPet(DateTime.Now));

    /// <summary>Called every second by the clock: logs one minute of the face worn, once per minute, while someone is at the PC.</summary>
    private void RecordMoodMinute()
    {
        var now = DateTime.Now;
        string minute = now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        if (minute == _lastMoodMinute) return;
        _lastMoodMinute = minute;
        if (_isWorkstationLocked || !_displayAwake) return;
        var mood = MascotMood;
        try
        {
            _activity.ChangeQuietly(l => l.AddMoodMinute(now, mood));
            if (now.Minute % 10 == 0) _activity.SaveIfDirty();
        }
        catch (Exception ex) { AppLog.Warn("Activity", ex); }
        MaybeShowWeekNotice();
        MaybeShowHabitNotice(now);
    }

    // Checked once a minute while someone is at the PC, so a notice that had to wait (a game, quiet hours, a message) comes when it can.
    private void MaybeShowHabitNotice(DateTime now)
    {
        if (!_settings.EnableHabitReminder || !ShowCountdownsTab || !HabitReminder.IsTime(_settings.HabitReminderTime, now, Activity.HabitNoticeShownOn)) return;
        if (HabitReminder.Text(Habits.Where(h => !IsHabitDoneToday(h.Id)).Select(h => h.Name).ToList()) is not { } text) return;
        if (!CanShowCapsuleNotice() || IsHardwareNoticeVisible || !ShouldShowNotification("Hardware")) return;
        try { _activity.Change(l => l.HabitNoticeShownOn = ActivityLedger.Key(now)); }
        catch (Exception ex) { AppLog.Warn("Activity", ex); return; }
        ShowTwoLineNotice(CapsuleNoticeKind.Habit, HabitReminder.Title, text, 12);
        NotifyHardwareNotice(raiseCompanionSpeech: false);
    }

    /// <summary>
    /// Once a week, the first time someone is at the PC in a new week: a capsule notice that last week's review is ready (Week tab on,
    /// the option on, last week not empty, and the capsule not busy with something more urgent). The week is marked either way.
    /// </summary>
    private void MaybeShowWeekNotice()
    {
        if (!ShowWeekTab || !(_settings?.WeekReviewNotice ?? false)) return;
        var start = ThisWeekStart;
        string key = ActivityLedger.Key(start);
        if (Activity.WeekNoticeShownFor == key) return;
        if (Activity.WeekNoticeShownOn is { } shownOn && ActivityLedger.ParseKey(shownOn) is { } shownDate
            && (DateTime.Today - shownDate).TotalDays is >= 0 and < 6) return;
        if (IsNotificationInMainPill || IsHardwareNoticeVisible || IsPrayerReminderVisible || IsPrayerArrivalVisible || _wasGaming) return;   // try again next minute
        bool lastWeekHadAnything = !BuildWeekReview(start.AddDays(-7)).This.IsEmpty;
        try
        {
            _activity.Change(l =>
            {
                l.WeekNoticeShownFor = key;
                l.WeekNoticeShownOn = ActivityLedger.Key(DateTime.Today);
            });
        }
        catch (Exception ex) { AppLog.Warn("Activity", ex); return; }
        if (!lastWeekHadAnything) return;
        ShowCapsuleNotice(CapsuleNoticeKind.WeekReview, "Last week in review is ready · Click to see", 12);
        NotifyHardwareNotice();
    }

    // ---- Habits (the Countdowns tab) ----

    public bool IsHabitDoneToday(string habitId) => Activity.IsHabitDone(DateTime.Today, habitId);

    /// <summary>Ticks a habit off for today, or for a day of the past week (or unticks it). Ticking is a care day only for today, and the mascot is glad.</summary>
    public void SetHabitDone(string habitId, bool done, DateTime? day = null)
    {
        var on = day ?? DateTime.Now;
        if (string.IsNullOrWhiteSpace(habitId) || !HabitHistory.CanChange(on, DateTime.Today)) return;
        bool today = on.Date == DateTime.Today;
        RecordActivity(l => l.SetHabitDone(on, habitId, done, cares: today));
        SyncRecordsSoon();
        if (done && today) ShowHappyMoment();
    }

    public int HabitCurrentStreak(string habitId) => HabitStreak.Current(Activity.HabitDays(habitId), DateTime.Today);
    public int HabitBestStreak(string habitId) => HabitStreak.Best(Activity.HabitDays(habitId));

    // ---- Room: care streak and accessories ----

    public CareStreakResult CareStreakNow => CareStreak.Compute(Activity.CaredDays(), DateTime.Today);

    /// <summary>Unlocks for good every accessory the current care streak has earned.</summary>
    private void CheckAccessoryUnlocks()
    {
        var earned = AccessoryCatalog.EarnedBy(CareStreakNow.Current).Where(a => !Activity.UnlockedAccessories.Contains(a.Id)).ToList();
        if (earned.Count == 0) return;
        try { _activity.Change(l => { foreach (var a in earned) l.Unlock(a.Id); }); }
        catch (Exception ex) { AppLog.Warn("Activity", ex); }
    }
}
