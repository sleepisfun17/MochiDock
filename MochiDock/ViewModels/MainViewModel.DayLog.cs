using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

// The Log page of the Today card (Settings > Calendar > Day log): what the user wrote down for a day, and the tasks finished on it.
public partial class MainViewModel
{
    private DayLogService? _dayLog;

    /// <summary>The optional day log; read from disk when it is first shown or linked.</summary>
    public DayLogService DayLog
    {
        get
        {
            if (_dayLog != null) return _dayLog;
            _dayLog = new DayLogService();
            _dayLog.Changed += OnDayLogChanged;
            return _dayLog;
        }
    }

    /// <summary>Raised after a line was written, changed or taken away, here or on a linked device.</summary>
    public event Action? DayLogChanged;

    private void OnDayLogChanged()
    {
        SyncRecordsSoon();
        DayLogChanged?.Invoke();
    }

    public bool EnableDayLog
    {
        get => _settings.EnableDayLog;
        set { if (_settings.EnableDayLog == value) return; UpdateSettings(x => x.EnableDayLog = value); OnPropertyChanged(); }
    }

    /// <summary>The Today card has more than the calendar, so it shows the buttons for its pages and is higher.</summary>
    public bool TodayHasPages => EnableWorldClock || EnableDayLog;

    public void WriteDayLog(DateTime day, string text)
    {
        if (MochiDock.Core.DayLog.Write(DayLog.Data, day, text, DateTime.Now) != null) DayLog.Save();
    }

    /// <summary>Changes a line, or brings a deleted one back.</summary>
    public void PutDayLog(DateTime day, DayLogEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Text)) return;
        MochiDock.Core.DayLog.Put(DayLog.Data, day, entry);
        DayLog.Save();
    }

    public void DeleteDayLog(DateTime day, DayLogEntry entry)
    {
        if (MochiDock.Core.DayLog.Remove(DayLog.Data, day, entry.Id)) DayLog.Save();
    }

    public IReadOnlyList<TodoTaskItem> TasksDoneOn(DateTime day) => Tasks.Where(t => t.DoneAt?.Date == day.Date).OrderBy(t => t.DoneAt).ToList();

    /// <summary>The days with something to look back on.</summary>
    public HashSet<DateTime> DaysInLog() =>
        DayLog.Data.Days.Keys.Select(ActivityLedger.ParseKey).OfType<DateTime>().Concat(Tasks.Select(t => t.DoneAt?.Date).OfType<DateTime>()).ToHashSet();
}
