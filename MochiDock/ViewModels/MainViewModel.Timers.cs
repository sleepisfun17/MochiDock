using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>One timer in the Focus card.</summary>
public sealed class QuickTimerRow(QuickTimer timer) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public QuickTimer Timer { get; } = timer;
    public string Name => Timer.Name;
    public string TimeText { get; private set; } = "";
    public bool IsDone { get; private set; }

    public void Update(DateTimeOffset now)
    {
        string text = QuickTimers.TimeText(Timer, now, TimeZoneInfo.Local);
        bool done = Timer.EndsAt <= now;
        if (text != TimeText) { TimeText = text; PropertyChanged?.Invoke(this, new(nameof(TimeText))); }
        if (done != IsDone) { IsDone = done; PropertyChanged?.Invoke(this, new(nameof(IsDone))); }
    }
}

/// <summary>
/// Quick timers of the Focus card ("tea 4 min"), apart from the focus timer. A running one shows only in the card; its end
/// makes a sound and a capsule notice, which waits while something else has the capsule.
/// </summary>
public partial class MainViewModel
{
    private ObservableCollection<QuickTimerRow>? _timerRows;
    private readonly List<QuickTimer> _timersToAnnounce = new();
    private DispatcherTimer? _quickTimerTick;
    private string? _timersPath;
    private string TimersPath => _timersPath ??= Path.Combine(AppDataPaths.Local, "timers.json");

    public ObservableCollection<QuickTimerRow> TimerRows => _timerRows ??= new();
    public int TimerCount => TimerRows.Count;

    /// <summary>Brings back the timers of the last run; one that ended meanwhile is announced now.</summary>
    private void LoadTimers()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var timer in AtomicJsonStore.Load(TimersPath, () => new List<QuickTimer>()).Value)
            if (timer is { Name.Length: > 0 } && now - timer.EndsAt < QuickTimers.KeepEnded && TimerRows.Count < QuickTimers.MaxTimers)
                TimerRows.Add(new QuickTimerRow(timer));
        RunTimers();
    }

    /// <summary>Starts a timer from "tea 4 min". Returns what is wrong with the text, or null when it started.</summary>
    public string? StartTimer(string? text)
    {
        if (QuickTimers.Parse(text) is not { } parsed) return "Type a name and a time, such as tea 4 min";
        if (TimerRows.Count >= QuickTimers.MaxTimers)
        {
            if (TimerRows.FirstOrDefault(r => r.IsDone) is not { } ended) return $"{QuickTimers.MaxTimers} timers are the most";
            TimerRows.Remove(ended);
        }
        TimerRows.Add(new QuickTimerRow(new QuickTimer { Name = parsed.Name, EndsAt = DateTimeOffset.UtcNow + parsed.Length }));
        TimersChanged();
        return null;
    }

    public void RemoveTimer(QuickTimerRow row)
    {
        if (!TimerRows.Remove(row)) return;
        _timersToAnnounce.Remove(row.Timer);
        TimersChanged();
    }

    private void TimersChanged()
    {
        SaveTimers();
        OnPropertyChanged(nameof(TimerCount));
        RunTimers();
    }

    private void SaveTimers()
    {
        try { AtomicJsonStore.Save(TimersPath, TimerRows.Select(r => r.Timer).ToList()); }
        catch (Exception ex) { AppLog.Warn("Timers", ex); }
    }

    private void RunTimers()
    {
        if (TimerRows.Count == 0) { _quickTimerTick?.Stop(); return; }
        if (_quickTimerTick == null)
        {
            _quickTimerTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _quickTimerTick.Tick += (_, _) => TickTimers(DateTimeOffset.UtcNow);
        }
        _quickTimerTick.Start();
        TickTimers(DateTimeOffset.UtcNow);
    }

    private void TickTimers(DateTimeOffset now)
    {
        bool ended = false;
        foreach (var row in TimerRows)
        {
            row.Update(now);
            if (!row.IsDone || row.Timer.Told) continue;
            row.Timer.Told = true;
            ended = true;
            if (now - row.Timer.EndsAt < QuickTimers.AnnounceWithin) _timersToAnnounce.Add(row.Timer);
        }
        if (ended)
        {
            SaveTimers();
            if (_timersToAnnounce.Count > 0) SoundService.PlayNotificationSound();   // does nothing while notification sounds are off
        }
        _timersToAnnounce.RemoveAll(t => now - t.EndsAt >= QuickTimers.AnnounceWithin);
        if (_timersToAnnounce.Count > 0 && CanShowCapsuleNotice())
        {
            ShowCapsuleNotice(CapsuleNoticeKind.Timer, QuickTimers.EndText(_timersToAnnounce, now, TimeZoneInfo.Local), seconds: 20);
            _timersToAnnounce.Clear();
            NotifyHardwareNotice();
        }
        if (TimerRows.Where(r => now - r.Timer.EndsAt >= QuickTimers.KeepEnded).ToList() is { Count: > 0 } old)
        {
            foreach (var row in old) TimerRows.Remove(row);
            TimersChanged();
        }
    }
}
