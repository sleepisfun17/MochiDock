using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MochiDock.Models;

public class TodoTaskItem : INotifyPropertyChanged
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _title = "";
    private DateTime? _dueTime;
    private bool _allDay;
    private bool _isCompleted;
    private DateTime _createdAt = DateTime.Now;
    private DateTime? _completedAt;
    private MochiDock.Core.TaskRepeat? _repeat;
    private string? _note;
    private int _focusMinutes;
    private IReadOnlyList<MochiDock.Core.TaskStep>? _steps;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public string Id
    {
        get => _id;
        set { if (_id != value) { _id = value; OnPropertyChanged(); } }
    }

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); } }
    }

    public DateTime? DueTime
    {
        get => _dueTime;
        set
        {
            if (_dueTime != value)
            {
                _dueTime = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FormattedDueTime));
                OnPropertyChanged(nameof(IsDueSoon));
                OnPropertyChanged(nameof(IsOverdue));
                OnPropertyChanged(nameof(CountdownText));
            }
        }
    }

    public bool AllDay
    {
        get => _allDay;
        set
        {
            if (_allDay != value)
            {
                _allDay = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FormattedDueTime));
                OnPropertyChanged(nameof(IsDueSoon));
                OnPropertyChanged(nameof(IsOverdue));
                OnPropertyChanged(nameof(CountdownText));
            }
        }
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set
        {
            if (_isCompleted != value)
            {
                _isCompleted = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsDueSoon));
                OnPropertyChanged(nameof(IsOverdue));
                OnPropertyChanged(nameof(CountdownText));
            }
        }
    }

    public DateTime CreatedAt
    {
        get => _createdAt;
        set { if (_createdAt != value) { _createdAt = value; OnPropertyChanged(); } }
    }

    /// <summary>When the task was ticked off (local time); null while open. Tasks saved before this existed load with null.</summary>
    public DateTime? CompletedAt
    {
        get => _completedAt;
        set { if (_completedAt != value) { _completedAt = value; OnPropertyChanged(); } }
    }

    /// <summary>The day a finished task is listed on besides its due day. One finished before that was recorded uses the day it was added.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? DoneAt => !IsCompleted ? null : CompletedAt ?? (DueTime == null ? CreatedAt : null);

    /// <summary>How the task repeats, or null. A ticked-off occurrence keeps it, so unticking can bring the series back.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MochiDock.Core.TaskRepeat? Repeat
    {
        get => _repeat;
        set { if (_repeat != value) { _repeat = value; OnPropertyChanged(); } }
    }

    /// <summary>Free text under the task (an address, a link, a short list), or null.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Note
    {
        get => _note;
        set { if (_note != value) { _note = value; OnPropertyChanged(); } }
    }

    /// <summary>The task's checklist, or null. The list itself is never changed, only replaced.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<MochiDock.Core.TaskStep>? Steps
    {
        get => _steps;
        set { value = MochiDock.Core.TaskSteps.Clean(value); if (!MochiDock.Core.TaskSteps.Same(_steps, value)) { _steps = value; OnPropertyChanged(); } }
    }

    /// <summary>Minutes spent on the task with the focus timer ("Focus on this").</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int FocusMinutes
    {
        get => _focusMinutes;
        set { if (_focusMinutes != value) { _focusMinutes = value; OnPropertyChanged(); } }
    }

    /// <summary>On a ticked-off occurrence: the task that was created for the next one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? NextId { get; set; }

    /// <summary>"every Monday" for an open repeating task, otherwise empty.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string RepeatText => IsCompleted ? "" : Repeat?.ParsedRule()?.Text ?? "";

    public string FormattedDueTime => AllDay ? "All day" : (DueTime.HasValue ? DueTime.Value.ToString("HH:mm") : "");
    public bool IsDueSoon => !AllDay && DueTime.HasValue && !IsCompleted && (DueTime.Value - DateTime.Now).TotalMinutes <= 15 && (DueTime.Value - DateTime.Now).TotalSeconds > -60;

    public string CountdownText => AllDay ? "" : MochiDock.Core.AgendaLogic.TaskStatus(DueTime, IsCompleted, DateTime.Now);

    /// <summary>True when the task is open and past its due time (or past its date for all-day tasks).</summary>
    public bool IsOverdue => AllDay
        ? (DueTime.HasValue && !IsCompleted && DueTime.Value.Date < DateTime.Today)
        : MochiDock.Core.AgendaLogic.IsOverdue(DueTime, IsCompleted, DateTime.Now);

    public void RefreshTimeState()
    {
        OnPropertyChanged(nameof(IsOverdue));
        OnPropertyChanged(nameof(IsDueSoon));
        OnPropertyChanged(nameof(CountdownText));
    }
}
