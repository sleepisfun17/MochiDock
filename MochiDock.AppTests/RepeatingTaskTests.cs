using System.Text.Json;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class RepeatingTaskTests(WpfFixture wpf)
{
    private static TasksService Service()
    {
        var service = new TasksService();
        service.Tasks.Clear();
        return service;
    }

    [Fact]
    public void TickingCreatesTheNextOneAndUntickingTakesItBack() => wpf.Run(() =>
    {
        var service = Service();
        var task = service.AddTaskWithNaturalLanguage("Medicine every day", null, DateTime.Today);
        service.ToggleTaskCompleted(task);

        var next = Assert.Single(service.Tasks, t => !t.IsCompleted);
        Assert.Equal(("Medicine", DateTime.Today.AddDays(1), true), (next.Title, next.DueTime!.Value, next.AllDay));
        Assert.Equal("every day", next.RepeatText);
        Assert.Equal("", task.RepeatText);

        service.ToggleTaskCompleted(task);
        Assert.Same(task, Assert.Single(service.Tasks));
        Assert.Equal("every day", task.RepeatText);
        service.ToggleTaskCompleted(task);
        Assert.Equal(2, service.Tasks.Count);
    });

    [Fact]
    public void UntickingKeepsANextOneThatWasChanged() => wpf.Run(() =>
    {
        var service = Service();
        var task = service.AddTaskWithNaturalLanguage("Medicine every day", null, DateTime.Today);
        service.ToggleTaskCompleted(task);
        service.Tasks.First(t => !t.IsCompleted).Title = "Vitamins";
        service.ToggleTaskCompleted(task);
        Assert.Equal(2, service.Tasks.Count);
        Assert.Single(service.Tasks, t => t.Repeat != null);   // one series, not two
    });

    [Fact]
    public void SnoozingMovesOnlyThisOne() => wpf.Run(() =>
    {
        var service = Service();
        var task = service.AddTaskWithNaturalLanguage("Medicine every day", null, DateTime.Today);
        service.RescheduleTask(task, TaskSnoozePreset.Tomorrow);
        service.RescheduleTask(task, TaskSnoozePreset.Minutes10);
        service.ToggleTaskCompleted(task);
        var next = service.Tasks.First(t => !t.IsCompleted);
        Assert.Equal((DateTime.Today.AddDays(1), true), (next.DueTime!.Value, next.AllDay));
    });

    [Fact]
    public void TheMenuActionsSetSkipAndStopTheRepeat() => wpf.Run(() =>
    {
        var service = Service();
        var task = service.AddTaskWithNaturalLanguage("Backup", null, DateTime.Today);
        service.SetRepeat(task, TaskRepeatRule.Daily);
        Assert.Equal((DateTime.Today, true), (task.DueTime!.Value, task.AllDay));
        service.SkipOccurrence(task);
        Assert.Equal(DateTime.Today.AddDays(1), task.DueTime);
        Assert.False(task.IsCompleted);
        service.SetRepeat(task, null);
        service.ToggleTaskCompleted(task);
        Assert.Single(service.Tasks);

        var other = service.AddTaskWithNaturalLanguage("Backup every day", null, DateTime.Today);
        service.RescheduleTask(other, TaskSnoozePreset.ClearDue);
        Assert.Null(other.Repeat);
    });

    [Fact]
    public void OldAndUnknownSavedTasksStillLoad() => wpf.Run(() =>
    {
        var old = JsonSerializer.Deserialize<TodoTaskItem>("""{"Id":"a","Title":"Old","IsCompleted":false}""")!;
        Assert.Null(old.Repeat);
        Assert.DoesNotContain("Repeat", JsonSerializer.Serialize(old));

        var service = Service();
        var newer = JsonSerializer.Deserialize<TodoTaskItem>("""{"Id":"b","Title":"New","Repeat":{"Rule":"yearly:1","Scheduled":"2026-12-22T00:00:00","AllDay":true}}""")!;
        service.Tasks.Add(newer);
        service.ToggleTaskCompleted(newer);
        Assert.Single(service.Tasks);
    });
}
