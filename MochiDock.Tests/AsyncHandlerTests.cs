using System.Text.RegularExpressions;

namespace MochiDock.Tests;

/// <summary>An exception that leaves an <c>async void</c> method closes MochiDock, so event handlers go through <c>UiAsync.Fire</c>.</summary>
public class AsyncHandlerTests
{
    // UiAsync is the one that catches everything; SyncMyDays is background work, not a handler, and catches everything itself.
    private static readonly string[] Allowed = ["UiAsync.cs", "MainViewModel.MyDays.cs"];

    [Fact]
    public void EventHandlersDoNotUseAsyncVoid()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MochiDock", "MochiDock.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string app = Path.Combine(dir!.FullName, "MochiDock");
        var hits = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]") && !Allowed.Contains(Path.GetFileName(f)))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"\basync\s+void\b"))
            .Select(Path.GetFileName).ToList();
        Assert.True(hits.Count == 0, "Use UiAsync.Fire instead of async void in: " + string.Join(", ", hits));
    }
}
