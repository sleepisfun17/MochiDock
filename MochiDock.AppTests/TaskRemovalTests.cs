using System.IO;
using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class TaskRemovalTests(WpfFixture wpf)
{
    private static TasksService Service(params string[] titles)
    {
        var service = new TasksService();
        service.Tasks.Clear();
        foreach (string title in titles) service.Tasks.Add(new TodoTaskItem { Title = title });
        return service;
    }

    private static string Titles(TasksService service) => string.Join(",", service.Tasks.Select(t => t.Title));

    [Fact]
    public void ADeletedSeriesComesBackInItsPlace() => wpf.Run(() =>
    {
        var service = Service("a", "b", "c");
        service.SetRepeat(service.Tasks[1], MochiDock.Core.TaskRepeatRule.Daily);
        service.DeleteTask(service.Tasks[1]);
        Assert.Equal("a,c", Titles(service));

        service.UndoRemoval();
        Assert.Equal("a,b,c", Titles(service));
        Assert.Equal("every day", service.Tasks[1].RepeatText);
        service.UndoRemoval();   // works once
        Assert.Equal(3, service.Tasks.Count);
    });

    [Fact]
    public void FinishedTasksAreClearedTogetherAndComeBackInOrder() => wpf.Run(() =>
    {
        var service = Service("a", "b", "c", "d", "e");
        foreach (int i in new[] { 0, 2, 3 }) service.Tasks[i].IsCompleted = true;
        Assert.Equal(3, service.ClearFinished());
        Assert.Equal("b,e", Titles(service));
        service.UndoRemoval();
        Assert.Equal("a,b,c,d,e", Titles(service));

        service.ClearFinished();
        service.Tasks.Clear();
        service.UndoRemoval();   // the list changed meanwhile: they still come back
        Assert.Equal("a,c,d", Titles(service));
    });

    [Fact]
    public void TheCleanupTakesOnlyOldFinishedTasksAndIsNotUndone() => wpf.Run(() =>
    {
        var service = Service("open", "old", "new");
        service.Tasks[0].CreatedAt = DateTime.Today.AddDays(-99);
        foreach (int i in new[] { 1, 2 }) service.Tasks[i].IsCompleted = true;
        service.Tasks[1].CompletedAt = DateTime.Today.AddDays(-31);
        service.Tasks[2].CompletedAt = DateTime.Today.AddDays(-29);
        service.RemoveOldFinished(0, DateTime.Today);
        Assert.Equal(3, service.Tasks.Count);
        service.RemoveOldFinished(30, DateTime.Today);
        service.UndoRemoval();
        Assert.Equal("open,new", Titles(service));
    });

    [Fact]
    public void LoadingKeepsADatedCopyButNotOfAnEmptyList() => wpf.Run(() =>
    {
        // A folder of its own: saves still queued by other tests go to the shared scratch file.
        string folder = Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;
        string copy = Path.Combine(folder, MochiDock.Core.DailyBackupPolicy.Tasks.FileName(DateTime.Now));
        var service = new TasksService(Path.Combine(folder, "tasks.json"));
        service.SaveTasks();
        service.FlushAsync().GetAwaiter().GetResult();
        service.LoadTasks();
        Assert.False(File.Exists(copy));

        service.AddTaskWithNaturalLanguage("Keep me");
        service.FlushAsync().GetAwaiter().GetResult();
        service.LoadTasks();
        Assert.Contains("Keep me", File.ReadAllText(copy));
    });
}
