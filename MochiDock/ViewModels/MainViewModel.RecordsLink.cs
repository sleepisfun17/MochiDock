using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// Tasks, habit ticks, fasting records, the prayer log and the day log shared between PCs. The rules are in LinkRecords and LinkState; the looks at the folder are in MainViewModel.SettingsLink.cs.
public partial class MainViewModel
{
    private DispatcherTimer? _recordsChanged;
    private bool _recordsSynced;
    private HashSet<string>? _lostChecked;

    public bool TasksAreLinked => SettingsAreLinked && _settings.LinkedGroups.Contains(LinkRecords.Tasks);
    private bool TicksAreLinked => SettingsAreLinked && _settings.LinkedGroups.Contains(LinkRecords.Ticks);

    /// <summary>The daily cleanup waits for the first look at the folder: a finished task may have been opened again on another PC.</summary>
    private bool CleanupWaitsForLink => TasksAreLinked && !_recordsSynced;

    /// <summary>Soon after a change, and once for several.</summary>
    private void SyncRecordsSoon()
    {
        if (_recordsChanged == null || !SettingsAreLinked || LinkedOf(records: true).Count == 0) return;
        _recordsChanged.Stop();
        _recordsChanged.Start();
    }

    private Dictionary<string, string> RecordsHere(IReadOnlyList<string> groups) => groups.SelectMany(group => group switch
    {
        LinkRecords.Tasks => TaskLink.Flatten(Tasks),
        LinkRecords.Ticks => LinkRecords.FlattenTicks(Activity, DateTime.Today),
        LinkRecords.Fasting => WorshipLink.Flatten(_fastingService.Data),
        LinkRecords.Prayers => WorshipLink.Flatten(PrayerLog.Data),
        LinkRecords.DayLog => MochiDock.Core.DayLog.Flatten(DayLog.Data),
        _ => new(),
    }).ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal);

    private static bool RecordUsable(string key, string value) =>
        LinkRecords.Tick(key) != null ? value == "true"
        : MochiDock.Core.DayLog.IsEntry(key) ? MochiDock.Core.DayLog.Usable(key, value)
        : WorshipLink.IsFasting(key) || WorshipLink.IsPrayer(key) ? WorshipLink.Usable(key, value) : TaskLink.Usable(key, value);

    private (string Name, JsonLoadStatus Status) RecordFile(string group) => group switch
    {
        LinkRecords.Tasks => ("tasks", _tasksService.LoadStatus),
        LinkRecords.Ticks => ("habit ticks", _activity.LoadStatus),
        LinkRecords.Fasting => ("fasting records", _fastingService.LoadStatus),
        LinkRecords.DayLog => ("day log", DayLog.LoadStatus),
        _ => ("prayer log", PrayerLog.LoadStatus),
    };

    /// <summary>A file that is there but cannot be opened: nothing here can be saved, and what is empty here says nothing.</summary>
    private string RecordsProblem(IReadOnlyList<string> groups) =>
        groups.Select(RecordFile).FirstOrDefault(f => f.Status == JsonLoadStatus.Unreadable).Name is { } name
            ? $"This PC's {name} cannot be read. Linking goes on when MochiDock starts again." : "";

    /// <summary>
    /// Once after a start that did not find a file whole: puts back what was known, so an empty list is not taken for "all deleted".
    /// True when something came back.
    /// </summary>
    private bool BringBackLost(LinkState state, IReadOnlyDictionary<string, string> here)
    {
        _lostChecked ??= new(StringComparer.Ordinal);
        var groups = state.Groups.Where(g => _lostChecked.Add(g) && RecordFile(g).Status != JsonLoadStatus.Loaded).ToList();
        if (groups.Count == 0) return false;
        var lost = state.Lost(here, groups.Contains);
        if (lost.Count == 0) return false;
        AppLog.Warn("SettingsLink", $"Not read whole at the start: {string.Join(", ", groups)}. {lost.Count} part(s) came back from the link.");
        ApplyLinkedRecords(lost);
        state.Applied(lost.Keys, RecordsHere(state.Groups));
        return true;
    }

    private async Task<bool> RecordsSavedAsync()
    {
        bool tasks = await _tasksService.SavedAsync(), activity = await _activity.SavedAsync();
        return tasks && activity && _fastingService.IsSaved && _prayerLog?.IsSaved != false && _dayLog?.IsSaved != false;
    }

    private void ApplyLinkedRecords(IReadOnlyDictionary<string, string?> changes)
    {
        var tasks = changes.Where(c => LinkRecords.Task(c.Key) != null).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal);
        if (tasks.Count > 0)
        {
            _tasksService.ApplyLinked(tasks);
            // One that was due before it came is no news: its next reminder may still come, the ones that are past do not.
            var ids = tasks.Keys.Select(k => LinkRecords.Task(k)!.Value.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var reminder in DueReminders())
                if (reminder.TaskId is { } id && ids.Contains(id) && reminder.Start <= DateTime.Now) _shownReminders.Add(reminder.Key);
            UpdateOverdueMood();
            UpdateDayFace(force: true);
        }
        var ticks = changes.Select(c => (Tick: LinkRecords.Tick(c.Key), Done: c.Value != null)).Where(c => c.Tick != null).ToList();
        // Not a care day here: Mochi's streak is about the PC it is on.
        if (ticks.Count > 0)
            RecordActivity(l => { foreach (var (tick, done) in ticks) l.SetHabitDone(tick!.Value.Day, tick.Value.Habit, done, cares: false); });
        var fasting = changes.Where(c => WorshipLink.IsFasting(c.Key)).ToList();
        foreach (var (key, value) in fasting) WorshipLink.Set(_fastingService.Data, key, value);
        if (fasting.Count > 0) _fastingService.Save();
        var prayers = changes.Where(c => WorshipLink.IsPrayer(c.Key)).ToList();
        foreach (var (key, value) in prayers) WorshipLink.Set(PrayerLog.Data, key, value);
        if (prayers.Count > 0) PrayerLog.Save();
        if (fasting.Count + prayers.Count > 0) FastingChanged?.Invoke();   // redraws the log too
        var lines = changes.Where(c => MochiDock.Core.DayLog.IsEntry(c.Key)).ToList();
        foreach (var (key, value) in lines) MochiDock.Core.DayLog.Set(DayLog.Data, key, value);
        if (lines.Count > 0) DayLog.Save();
        AppLog.Info("SettingsLink", $"Took {tasks.Count} task change(s), {ticks.Count} habit tick(s), {fasting.Count + prayers.Count} fasting or prayer record(s) and {lines.Count} line(s) of the day log.");
    }

    /// <summary>With the ticks linked, habits with the same name on two PCs are one habit.</summary>
    private void JoinSameHabits()
    {
        if (!TicksAreLinked) return;
        var (habits, moved) = LinkRecords.JoinHabits(_settings.Habits, _settings.Habits);
        if (moved.Count == 0) return;
        UpdateSettings(x => x.Habits = habits);
        MoveTicks(moved);
        OnPropertyChanged(nameof(Habits));
    }

    /// <summary>Another PC joined two habits with the same name: the ticks here go along.</summary>
    private void KeepHabitTicks(IReadOnlyList<HabitDefinition> before)
    {
        var now = _settings.Habits;
        var (_, moved) = LinkRecords.JoinHabits(before, now);
        MoveTicks(moved.Where(m => now.All(h => h.Id != m.Key)));
        if (TicksAreLinked && now.Any(h => moved.ContainsKey(h.Id))) _settingsSyncAgain = true;   // two with one name: joined at the next look
    }

    private void MoveTicks(IEnumerable<KeyValuePair<string, string>> moved)
    {
        var list = moved.ToList();
        if (list.Count > 0) RecordActivity(l => { foreach (var (from, to) in list) l.MoveHabit(from, to); });
    }
}
