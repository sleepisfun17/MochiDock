using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using MochiDock.Models;

namespace MochiDock.Services;

public class TasksService
{
    private readonly string _path;
    public string FilePath => _path;
    /// <summary>How the file was found at the start. Only one that was read whole says what the user did.</summary>
    public JsonLoadStatus LoadStatus { get; private set; }

    private readonly DispatcherTimer _countdownTimer;

    public ObservableCollection<TodoTaskItem> Tasks { get; } = new();

    public event Action? TasksChanged;

    public TasksService() : this(Path.Combine(AppDataPaths.Roaming, "tasks.json")) { }

    public TasksService(string path)
    {
        _path = path;
        LoadTasks();
        Current = this;

        _countdownTimer = new DispatcherTimer(
            TimeSpan.FromSeconds(10),
            DispatcherPriority.Background,
            (s, e) => RefreshCountdowns(),
            System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
        _countdownTimer.Start();
    }

    private void RefreshCountdowns()
    {
        foreach (var task in Tasks)
        {
            task.RefreshTimeState();
        }
    }

    private readonly QueuedJsonWriter _writer = new();
    public event Action<string>? PersistenceError;
    public void LoadTasks()
    {
        var result = AtomicJsonStore.Load(_path, () => new List<TodoTaskItem>());
        LoadStatus = result.Status;
        Tasks.Clear();
        foreach (var item in result.Value) Tasks.Add(item);
        // An empty list is not worth a copy, and would push out the ones that still hold tasks.
        if (result.Status == JsonLoadStatus.Loaded && Tasks.Count > 0) DailyBackup.Run(_path, MochiDock.Core.DailyBackupPolicy.Tasks);
    }
    public void SaveTasks()
    {
        _writer.Enqueue(_path, Tasks, msg => PersistenceError?.Invoke(msg));
        TasksChanged?.Invoke();
    }
    public Task FlushAsync() => _writer.FlushAsync();
    public Task<bool> SavedAsync() => _writer.SavedAsync();

    /// <summary>The app's task list for settings export and import. Read and changed on the UI thread only.</summary>
    public static TasksService? Current { get; private set; }

    /// <summary>The task list as JSON, the same shape as tasks.json, for the settings export.</summary>
    public JsonArray ExportTasks() => JsonSerializer.SerializeToNode(Tasks.ToList()) as JsonArray ?? new JsonArray();

    /// <summary>Reads the tasks of an export file. Throws <see cref="JsonException"/> when one cannot be read; a task without an id gets a new one.</summary>
    public static List<TodoTaskItem> ParseTasks(JsonArray tasks)
    {
        var parsed = tasks.Deserialize<List<TodoTaskItem?>>() ?? new();
        var result = new List<TodoTaskItem>();
        foreach (var task in parsed)
        {
            if (task == null) continue;
            if (string.IsNullOrWhiteSpace(task.Id)) task.Id = Guid.NewGuid().ToString("N");
            result.Add(task);
        }
        return result;
    }

    /// <summary>
    /// Merges imported tasks by id: same id is updated, new ones are added at the top, and local tasks missing from the file stay.
    /// Call on the UI thread.
    /// </summary>
    public void ImportTasks(IEnumerable<TodoTaskItem> imported)
    {
        var merged = MochiDock.Core.SettingsTransfer.MergeById(Tasks, imported, t => t.Id);
        Tasks.Clear();
        foreach (var task in merged) Tasks.Add(task);
        SaveTasks();
    }

    /// <summary>Replaces the whole list, for restoring a backup. Call on the UI thread.</summary>
    public void ReplaceTasks(IEnumerable<TodoTaskItem> tasks)
    {
        _removed = new();
        Tasks.Clear();
        foreach (var task in tasks) Tasks.Add(task);
        SaveTasks();
    }

    public TodoTaskItem AddTaskWithNaturalLanguage(string input, int? explicitDueMinutes = null, DateTime? selectedDate = null)
    {
        if (string.IsNullOrWhiteSpace(input)) return new TodoTaskItem();

        var parsed = MochiDock.Core.TaskRepeatInput.ParseNew(input, DateTime.Now, explicitDueMinutes, selectedDate);
        var (title, steps) = MochiDock.Core.TaskSteps.Split(parsed.Title);
        var task = new TodoTaskItem
        {
            Title = title,
            Steps = steps,
            DueTime = parsed.DueTime,
            AllDay = parsed.AllDay,
            IsCompleted = false,
            Repeat = parsed.Repeat
        };

        Tasks.Insert(0, task);
        SaveTasks();
        return task;
    }

    /// <summary>A task with exactly this text and no day, whatever dates it names.</summary>
    public TodoTaskItem AddPlainTask(string title)
    {
        var task = new TodoTaskItem { Title = title };
        Tasks.Insert(0, task);
        SaveTasks();
        return task;
    }

    public void ToggleTaskCompleted(TodoTaskItem task)
    {
        task.IsCompleted = !task.IsCompleted;
        task.CompletedAt = task.IsCompleted ? DateTime.Now : null;
        if (task.IsCompleted) AddNextOccurrence(task);
        else TakeBackNextOccurrence(task);
        SaveTasks();
    }

    private void AddNextOccurrence(TodoTaskItem task)
    {
        if (task.Repeat?.Next(DateTime.Now) is not { } repeat) return;
        string id = MochiDock.Core.LinkRecords.NextTaskId(task.Id);
        task.NextId = id;
        if (Tasks.Any(t => t.Id == id)) return;   // it came from a linked PC
        var next = new TodoTaskItem { Id = id, Title = task.Title, DueTime = repeat.Scheduled, AllDay = repeat.AllDay, Repeat = repeat, Note = task.Note, Steps = MochiDock.Core.TaskSteps.Fresh(task.Steps) };
        Tasks.Insert(0, next);
    }

    // Unticking undoes the next occurrence too, unless it was changed or done since; then this one becomes a one-off task.
    private void TakeBackNextOccurrence(TodoTaskItem task)
    {
        if (task.NextId is not { } id) return;
        task.NextId = null;
        var next = Tasks.FirstOrDefault(t => t.Id == id);
        bool untouched = next is { IsCompleted: false, Repeat: { } repeat } && next.Title == task.Title && next.Note == task.Note && MochiDock.Core.TaskSteps.Same(next.Steps, MochiDock.Core.TaskSteps.Fresh(task.Steps))
            && next.DueTime == repeat.Scheduled && next.AllDay == repeat.AllDay && repeat.Rule == task.Repeat?.Rule;
        if (untouched) Tasks.Remove(next!);
        else task.Repeat = null;
    }

    /// <summary>Sets how an open task repeats; null stops it. A task without a date starts on the first matching day from today.</summary>
    public void SetRepeat(TodoTaskItem task, MochiDock.Core.TaskRepeatRule? rule)
    {
        if (rule is null) task.Repeat = null;
        else
        {
            var (due, allDay) = MochiDock.Core.TaskRepeatInput.Start(rule, task.DueTime, task.AllDay, DateTime.Today);
            task.DueTime = due;
            task.AllDay = allDay;
            task.Repeat = new MochiDock.Core.TaskRepeat(rule.ToString(), due, allDay);
        }
        SaveTasks();
    }

    /// <summary>Sets the last day of a repeating task, or null for no end. Its schedule stays.</summary>
    public void SetRepeatEnd(TodoTaskItem task, DateTime? until)
    {
        if (task.Repeat?.ParsedRule() is not { } rule) return;
        task.Repeat = task.Repeat with { Rule = rule.EndingOn(until).ToString() };
        SaveTasks();
    }

    /// <summary>Sets or clears a task's note; the next occurrence of a repeating task takes it over.</summary>
    public void SetNote(TodoTaskItem task, string? note)
    {
        note = MochiDock.Core.TaskNote.Clean(note);
        if (task.Note == note) return;
        task.Note = note;
        SaveTasks();
    }

    /// <summary>Sets a task's checklist from text with one step per line; steps that kept their text stay ticked.</summary>
    public void SetSteps(TodoTaskItem task, string? lines)
    {
        var steps = MochiDock.Core.TaskSteps.FromLines(lines, task.Steps);
        if (MochiDock.Core.TaskSteps.Same(task.Steps, steps)) return;
        task.Steps = steps;
        SaveTasks();
    }

    public void ToggleStep(TodoTaskItem task, int index)
    {
        if (task.Steps is not { } steps || index < 0 || index >= steps.Count) return;
        task.Steps = steps.Select((s, i) => i == index ? s with { Done = !s.Done } : s).ToList();
        SaveTasks();
    }

    /// <summary>Adds time from the focus timer to a task.</summary>
    public void AddFocusTime(TodoTaskItem task, int minutes)
    {
        if (minutes <= 0) return;
        task.FocusMinutes += minutes;
        SaveTasks();
    }

    /// <summary>Moves an open repeating task on to its next occurrence without marking it done.</summary>
    public void SkipOccurrence(TodoTaskItem task)
    {
        if (task.IsCompleted || task.Repeat?.Next(DateTime.Now) is not { } next) return;
        task.DueTime = next.Scheduled;
        task.AllDay = next.AllDay;
        task.Repeat = next;
        SaveTasks();
    }

    public bool UpdateTask(TodoTaskItem task, string input, int? explicitDueMinutes = null, DateTime? selectedDate = null)
    {
        if (string.IsNullOrWhiteSpace(input)) return false;

        var parsed = MochiDock.Core.TaskRepeatInput.ParseEdit(
            input,
            DateTime.Now,
            explicitDueMinutes,
            (selectedDate ?? DateTime.Today).Date,
            task.DueTime,
            task.AllDay,
            task.IsCompleted ? null : task.Repeat,
            task.Title);
        if (string.IsNullOrWhiteSpace(parsed.Title)) return false;

        task.Title = parsed.Title;
        task.DueTime = parsed.DueTime;
        task.AllDay = parsed.AllDay;
        // A ticked-off occurrence has handed its schedule to the next one; editing its text must not start a second series.
        if (!task.IsCompleted) task.Repeat = parsed.Repeat;
        SaveTasks();
        return true;
    }

    /// <summary>Moves an open task to a new time; a repeating one keeps its schedule.</summary>
    public void MoveTask(TodoTaskItem task, DateTime due)
    {
        task.DueTime = due;
        task.AllDay = false;
        SaveTasks();
    }

    public void RescheduleTask(TodoTaskItem task, MochiDock.Core.TaskSnoozePreset preset)
    {
        var (due, allDay) = MochiDock.Core.AgendaLogic.ComputeSnoozeTarget(task.DueTime, task.AllDay, preset, DateTime.Now);
        task.DueTime = due;
        task.AllDay = allDay;
        if (preset != MochiDock.Core.TaskSnoozePreset.ClearDue) task.IsCompleted = false;
        else if (!task.IsCompleted) task.Repeat = null;   // without a date there is no schedule to follow
        SaveTasks();
    }

    // What the last delete or clear took out, with its place in the list, for UndoRemoval.
    private List<(int Index, TodoTaskItem Task)> _removed = new();

    public void DeleteTask(TodoTaskItem task) => _removed = Remove(t => ReferenceEquals(t, task));

    /// <summary>Removes every finished task and returns how many there were.</summary>
    public int ClearFinished()
    {
        _removed = Remove(t => t.IsCompleted);
        return _removed.Count;
    }

    /// <summary>Puts back what the last <see cref="DeleteTask"/> or <see cref="ClearFinished"/> removed, repeats included. Works once.</summary>
    public void UndoRemoval()
    {
        var back = _removed;
        _removed = new();
        foreach (var (index, task) in back)
            if (Tasks.All(t => t.Id != task.Id)) Tasks.Insert(Math.Min(index, Tasks.Count), task);
        if (back.Count > 0) SaveTasks();
    }

    /// <summary>The optional cleanup: removes tasks finished at least <paramref name="days"/> days ago. 0 keeps them all.</summary>
    public void RemoveOldFinished(int days, DateTime today) =>
        Remove(t => t.IsCompleted && MochiDock.Core.FinishedTasks.IsOld(t.CompletedAt, t.DueTime, t.CreatedAt, days, today));

    private List<(int Index, TodoTaskItem Task)> Remove(Func<TodoTaskItem, bool> match)
    {
        var removed = Tasks.Select((task, index) => (index, task)).Where(x => match(x.task)).ToList();
        for (int i = removed.Count - 1; i >= 0; i--) Tasks.RemoveAt(removed[i].index);
        if (removed.Count > 0) SaveTasks();
        return removed;
    }

    /// <summary>Takes over changes of a linked PC (<see cref="TaskLink"/>). The tasks here are changed in place, so an open menu or note keeps its task.</summary>
    public void ApplyLinked(IReadOnlyDictionary<string, string?> changes)
    {
        foreach (var parts in changes.Select(c => (Key: MochiDock.Core.LinkRecords.Task(c.Key), c.Value)).Where(c => c.Key != null).GroupBy(c => c.Key!.Value.Id))
        {
            var task = Tasks.FirstOrDefault(t => t.Id == parts.Key);
            foreach (var (key, value) in parts.OrderBy(p => p.Key!.Value.Part != MochiDock.Core.LinkRecords.What))
            {
                string part = key!.Value.Part;
                if (part == MochiDock.Core.LinkRecords.What)
                {
                    if (value == null) { if (task != null) Tasks.Remove(task); task = null; break; }
                    bool isNew = task == null;
                    task ??= new TodoTaskItem { Id = parts.Key };
                    TaskLink.Set(task, part, value);
                    // The newest are at the top, as when they are added here.
                    if (isNew) Tasks.Insert(Tasks.TakeWhile(t => t.CreatedAt > task.CreatedAt).Count(), task);
                }
                else if (task != null) TaskLink.Set(task, part, value);
            }
        }
        SaveTasks();
    }

    public TodoTaskItem? GetNextUpcomingTask()
    {
        TodoTaskItem? next = null;
        DateTime minDue = DateTime.MaxValue;

        foreach (var t in Tasks)
        {
            if (!t.IsCompleted && t.DueTime.HasValue && t.DueTime.Value >= DateTime.Now.AddMinutes(-5))
            {
                if (t.DueTime.Value < minDue)
                {
                    minDue = t.DueTime.Value;
                    next = t;
                }
            }
        }

        return next;
    }
}
