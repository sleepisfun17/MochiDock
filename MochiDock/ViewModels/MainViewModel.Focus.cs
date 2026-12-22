using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>The focus timer's lengths, and the task a session is for ("Focus on this" in the Today card).</summary>
public partial class MainViewModel
{
    private string? _focusTaskId;

    public int FocusMinutes => FocusLengths.Valid(_settings?.FocusMinutes ?? 0, FocusLengths.MaxFocus, FocusLengths.DefaultFocus);
    public int LongFocusMinutes => FocusLengths.Valid(_settings?.LongFocusMinutes ?? 0, FocusLengths.MaxFocus, FocusLengths.DefaultLongFocus);
    public int FocusBreakMinutes => FocusLengths.Valid(_settings?.FocusBreakMinutes ?? 0, FocusLengths.MaxBreak, FocusLengths.DefaultBreak);
    public string FocusPresetText => $"{FocusMinutes}m Focus";
    public string LongFocusPresetText => $"{LongFocusMinutes}m Focus";
    public string BreakPresetText => $"{FocusBreakMinutes}m Break";

    public void SetFocusLengths(int focus, int longFocus, int breakMinutes)
    {
        if (focus == FocusMinutes && longFocus == LongFocusMinutes && breakMinutes == FocusBreakMinutes) return;
        UpdateSettings(x => { x.FocusMinutes = focus; x.LongFocusMinutes = longFocus; x.FocusBreakMinutes = breakMinutes; }, SettingsApply.None);
        ApplyFocusLengths();
    }

    // A running session keeps its length; the next one takes the new one.
    private void ApplyFocusLengths()
    {
        if (_pomodoroService != null) _pomodoroService.DefaultMinutes = FocusMinutes;
        OnPropertyChanged(nameof(FocusPresetText));
        OnPropertyChanged(nameof(LongFocusPresetText));
        OnPropertyChanged(nameof(BreakPresetText));
        OnPropertyChanged(nameof(PomodoroModeLabel));
    }

    /// <summary>The open task the focus timer is for, or null. Gone when it is ticked off, deleted or the timer is reset.</summary>
    public TodoTaskItem? FocusTask => _focusTaskId is { } id ? _tasksService.Tasks.FirstOrDefault(t => t.Id == id && !t.IsCompleted) : null;
    public bool HasFocusTask => FocusTask != null;
    public string? FocusTaskTitle => FocusTask?.Title;
    public string FocusHeading => FocusTaskTitle ?? "Focus";

    private void NotifyFocusTask()
    {
        OnPropertyChanged(nameof(HasFocusTask));
        OnPropertyChanged(nameof(FocusTaskTitle));
        OnPropertyChanged(nameof(FocusHeading));
        OnPropertyChanged(nameof(PomodoroModeLabel));
    }

    /// <summary>Starts a focus session for a task and opens the Focus card, which this turns on when it is hidden.</summary>
    public void FocusOnTask(TodoTaskItem task)
    {
        if (task.IsCompleted) return;
        if (!ShowPomodoroTab) ShowPomodoroTab = true;
        if (_focusTaskId != task.Id || !_pomodoroService.IsWork)
        {
            CreditFocusTask();
            _focusTaskId = task.Id;
            _pomodoroService.StartWork(FocusMinutes);
        }
        NotifyFocusTask();
        ShowPomodoro();
    }

    // Before a session is cut short: its whole minutes so far count for the task.
    private void CreditFocusTask()
    {
        if (_pomodoroService.IsWork && FocusTask is { } task) _tasksService.AddFocusTime(task, (int)_pomodoroService.Elapsed.TotalMinutes);
    }

    private void FinishFocus(TimeSpan length)
    {
        RecordFocusFinished(length);
        if (FocusTask is { } task) _tasksService.AddFocusTime(task, (int)Math.Round(length.TotalMinutes));
        if (_settings.AutoStartFocusBreak) _pomodoroService.StartBreak(FocusBreakMinutes);
    }
}
