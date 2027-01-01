using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

/// <summary>Tasks and habit ticks on two pretend PCs that share one folder, through the view model's own sync.</summary>
[Collection(WpfCollection.Name)]
public sealed class RecordsLinkTests(WpfFixture wpf)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static string NewFolder() => Directory.CreateDirectory(Path.Combine(TestDataIsolation.Root, Guid.NewGuid().ToString("N"))).FullName;

    private sealed class Pc
    {
        private readonly WpfFixture _wpf;
        private readonly string _name, _shared, _own = NewFolder();
        public MainViewModel Model = null!;
        public TasksService Tasks = null!;
        public string TasksFile => Path.Combine(_own, "tasks.json");

        public Pc(WpfFixture wpf, string name, string shared) { (_wpf, _name, _shared) = (wpf, name, shared); Start(); }

        /// <summary>Starts MochiDock again on this PC.</summary>
        public void Start() => _wpf.Run(() =>
        {
            Tasks = new TasksService(TasksFile);
            Model = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
            void Set(string field, object value) => typeof(MainViewModel).GetField(field, Private)!.SetValue(Model, value);
            Set("_settings", new AppSettings { MyDaysFolder = _shared, LinkedGroups = ["ticks", "tasks", "fasting", "prayers", "daylog"], EnableFastingTracker = true, EnableAgendaReminders = false, EnablePrayerTimes = false, EnableDesktopCompanion = false });
            Set("_displayAwake", true);
            Set("_currentMedia", new MediaInfo());
            Set("_notificationQueue", new List<IslandCardType>());
            Set("_acknowledgedReminders", new HashSet<string>());
            Set("_shownReminders", new HashSet<string>());
            Set("_workBreak", Activator.CreateInstance(typeof(MainViewModel).GetField("_workBreak", Private)!.FieldType)!);
            Set("<Updates>k__BackingField", new UpdatesViewModel(Model));
            Set("_tasksService", Tasks);
            Set("_activity", new ActivityStore(Path.Combine(_own, "Activity.json")));
            Set("_fastingService", new FastingService(Path.Combine(_own, "fasting.json")));
            Set("_prayerLog", new PrayerLogService(Path.Combine(_own, "prayer-log.json")));
            Set("_dayLog", new DayLogService(Path.Combine(_own, "day-log.json")));
            Set("_settingsLink", new SettingsLink(_name, Path.Combine(_own, "settings-state.json")));
            Set("_recordsLink", new SettingsLink(_name, Path.Combine(_own, "records-state.json"), records: true));
        });

        public string Sync()
        {
            // Nothing is taken over while a mouse button is down, and this test runs on a PC that is in use.
            bool Free() => _wpf.Run(() => System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Released);
            for (int i = 0; i < 50; i++)
            {
                bool free = Free();
                _wpf.Run(() => (Task)typeof(MainViewModel).GetMethod("SyncSettingsAsync", Private)!.Invoke(Model, null)!).GetAwaiter().GetResult();
                if (free && Free()) break;
                Thread.Sleep(100);
            }
            return Model.SettingsLinkStatus;
        }

        public void Do(Action<Pc> action) => _wpf.Run(() => action(this));
        public TodoTaskItem Task(string title) => Tasks.Tasks.Single(t => t.Title == title);
        public string Titles => string.Join(",", Tasks.Tasks.Select(t => t.Title).Order());
        public void Stop() => _wpf.Run(() => System.Threading.Tasks.Task.WhenAll(Tasks.FlushAsync(), Model.FlushActivityAsync())).GetAwaiter().GetResult();
    }

    private (Pc One, Pc Two, string Folder) Linked()
    {
        string folder = NewFolder();
        Pc one = new(wpf, "one", folder), two = new(wpf, "two", folder);
        one.Do(p => p.Tasks.AddTaskWithNaturalLanguage("Milk", null, DateTime.Today));
        two.Do(p => p.Tasks.AddTaskWithNaturalLanguage("Medicine every day", null, DateTime.Today));
        one.Sync(); two.Sync(); one.Sync();
        return (one, two, folder);
    }

    [Fact]
    public void TwoPcsShareTheirTasks()
    {
        var (one, two, folder) = Linked();
        Assert.Equal(("Medicine,Milk", "Medicine,Milk"), (one.Titles, two.Titles));
        Assert.StartsWith("Linked with 1 other PC. Last change", one.Sync());
        Assert.Equal(["MochiDock-records-one.json", "MochiDock-records-two.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());

        // Everything a task has, changed in place.
        var milk = two.Task("Milk");
        one.Do(p =>
        {
            var task = p.Task("Milk");
            p.Tasks.MoveTask(task, new DateTime(2027, 1, 2, 15, 30, 0, DateTimeKind.Local));
            p.Tasks.SetNote(task, "2 l");
            p.Tasks.SetSteps(task, "buy\npay");
            p.Tasks.ToggleStep(task, 1);
            p.Tasks.AddFocusTime(task, 25);
        });
        one.Sync(); two.Sync();
        Assert.Same(milk, two.Task("Milk"));
        Assert.Equal((new DateTime(2027, 1, 2, 15, 30, 0), false, "2 l", 25), (milk.DueTime, milk.AllDay, milk.Note, milk.FocusMinutes));
        Assert.Equal([new TaskStep("buy"), new TaskStep("pay", true)], milk.Steps);

        // Nothing goes back and forth, also after a restart of both.
        one.Sync(); two.Sync();
        var files = Directory.GetFiles(folder).Select(File.ReadAllText).ToList();
        foreach (var pc in new[] { one, two }) { pc.Stop(); pc.Start(); pc.Sync(); }
        Assert.Equal(files, Directory.GetFiles(folder).Select(File.ReadAllText));
    }

    [Fact]
    public void TheDayLogIsWrittenOnPcsAndThePhone()
    {
        var (one, two, folder) = Linked();
        var day = new DateTime(2026, 12, 23);
        string Log(Pc pc) => string.Join("|", DayLog.On(pc.Model.DayLog.Data, day).Select(e => e.Text));
        one.Do(p => p.Model.WriteDayLog(day, "From one"));
        one.Sync(); two.Sync();
        Assert.Equal("From one", Log(two));

        // A file as the phone app writes it.
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string phone = Path.Combine(folder, "MochiDock-records-Phone.json");
        string was = File.ReadAllText(Path.Combine(folder, "MochiDock-records-one.json"));
        using (var mine = System.Text.Json.JsonDocument.Parse(was))
            File.WriteAllText(phone, $$$"""{"Format":"{{{mine.RootElement.GetProperty("Format").GetString()}}}","Pc":"Phone","Groups":["tasks","ticks","prayers","daylog"],"Values":{"DayLog/2026-12-23/0123456789abcdef0123456789abcdef":{"Value":{"At":"2026-12-23T00:00:01","Text":"From the phone"},"Changed":{{{now}}} } } }""");
        one.Sync(); two.Sync();
        Assert.Equal(("From the phone|From one", "From the phone|From one"), (Log(one), Log(two)));

        // Changed on one, deleted on the other; nothing comes back after a restart.
        one.Do(p => p.Model.PutDayLog(day, DayLog.On(p.Model.DayLog.Data, day)[0] with { Text = "Phone, changed" }));
        two.Do(p => p.Model.DeleteDayLog(day, DayLog.On(p.Model.DayLog.Data, day)[1]));
        one.Sync(); two.Sync(); one.Sync();
        foreach (var pc in new[] { one, two }) { pc.Stop(); pc.Start(); pc.Sync(); Assert.Equal("Phone, changed", Log(pc)); }
    }

    [Fact]
    public void ARepeatingTaskTickedOnBothHasOneNext()
    {
        var (one, two, _) = Linked();
        foreach (var pc in new[] { one, two }) pc.Do(p => p.Tasks.ToggleTaskCompleted(p.Task("Medicine")));
        one.Sync(); two.Sync(); one.Sync();
        foreach (var pc in new[] { one, two })
        {
            Assert.Equal("Medicine,Medicine,Milk", pc.Titles);
            var next = Assert.Single(pc.Tasks.Tasks, t => t.Title == "Medicine" && !t.IsCompleted);
            Assert.Equal((DateTime.Today.AddDays(1), true, "every day"), (next.DueTime, next.AllDay, next.RepeatText));
            Assert.NotNull(pc.Tasks.Tasks.Single(t => t.IsCompleted).CompletedAt);
        }
        // Finished tasks elsewhere are not this PC's work.
        Assert.Equal(0, two.Model.Activity.Days.Values.Sum(d => d.TasksDone));
        // Unticking takes the next one back, on both.
        two.Do(p => p.Tasks.ToggleTaskCompleted(p.Tasks.Tasks.Single(t => t.IsCompleted)));
        two.Sync(); one.Sync();
        Assert.Equal("Medicine,Milk", one.Titles);
        Assert.False(one.Task("Medicine").IsCompleted);
    }

    [Fact]
    public void DeletingAndUndoReachTheOtherPc()
    {
        var (one, two, _) = Linked();
        one.Do(p => p.Tasks.DeleteTask(p.Task("Milk")));
        one.Sync(); two.Sync();
        Assert.Equal("Medicine", two.Titles);
        one.Do(p => p.Tasks.UndoRemoval());
        one.Sync(); two.Sync();
        Assert.Equal("Medicine,Milk", two.Titles);
    }

    [Theory, InlineData(null), InlineData("{ damaged")]
    public void AMissingOrDamagedTaskFileDeletesNothing(string? text)
    {
        var (one, two, _) = Linked();
        one.Stop();
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(one.TasksFile)!, "tasks*")) File.Delete(file);
        if (text != null) File.WriteAllText(one.TasksFile, text);
        one.Start();
        Assert.Equal("", one.Titles);
        one.Sync(); two.Sync();
        Assert.Equal(("Medicine,Milk", "Medicine,Milk"), (one.Titles, two.Titles));
        // Only once: what is deleted after that is deleted.
        one.Do(p => p.Tasks.DeleteTask(p.Task("Milk")));
        one.Sync(); two.Sync();
        Assert.Equal("Medicine", two.Titles);
    }

    [Fact]
    public void ALockedTaskFileIsNotLinked()
    {
        var (one, two, _) = Linked();
        one.Stop();
        using (new FileStream(one.TasksFile, FileMode.Open, FileAccess.Read, FileShare.None)) one.Start();
        Assert.StartsWith("This PC's tasks cannot be read", one.Sync());
        two.Sync();
        Assert.Equal("Medicine,Milk", two.Titles);
        one.Start();   // lets the file be written again
    }

    [Fact]
    public void TheCleanupWaitsForTheFirstLook()
    {
        var (one, two, _) = Linked();
        one.Do(p =>
        {
            var milk = p.Task("Milk");
            p.Tasks.ToggleTaskCompleted(milk);
            milk.CompletedAt = milk.CreatedAt = DateTime.Now.AddDays(-40);
            milk.DueTime = null;
            p.Tasks.SaveTasks();
        });
        one.Sync(); two.Sync(); one.Stop(); one.Start();
        void Clean() => one.Do(p =>
        {
            p.Model.Settings.RemoveFinishedTasksAfterDays = 30;
            typeof(MainViewModel).GetMethod("RemoveOldFinishedTasks", Private)!.Invoke(p.Model, null);
        });
        two.Do(p => p.Tasks.ToggleTaskCompleted(p.Task("Milk")));   // opened again while the first PC was off
        two.Sync();
        Clean();
        Assert.Equal("Medicine,Milk", one.Titles);
        one.Sync();
        Clean();
        Assert.False(one.Task("Milk").IsCompleted);
    }

    [Fact]
    public void ATaskThatWasDueBeforeItCameIsNotAnnounced()
    {
        var (one, two, _) = Linked();
        one.Do(p => { p.Tasks.MoveTask(p.Tasks.AddPlainTask("Late"), DateTime.Now.AddMinutes(-3)); p.Tasks.MoveTask(p.Tasks.AddPlainTask("Soon"), DateTime.Now.AddMinutes(4)); });
        one.Sync(); two.Sync();
        var due = wpf.Run(() => (IReadOnlyList<AgendaReminder>)typeof(MainViewModel).GetMethod("DueReminders", Private)!.Invoke(two.Model, null)!);
        Assert.Equal(["Soon"], due.Select(d => two.Tasks.Tasks.Single(t => t.Id == d.TaskId).Title));
    }

    [Fact]
    public void HabitTicksAreSharedButNotTheCare()
    {
        var (one, two, _) = Linked();
        one.Do(p => p.Model.SetHabitDone("h", true));
        one.Sync(); two.Sync();
        Assert.True(two.Model.IsHabitDoneToday("h"));
        Assert.Equal((1, 0), (one.Model.CareStreakNow.Current, two.Model.CareStreakNow.Current));
        two.Do(p => p.Model.SetHabitDone("h", false));
        two.Sync(); one.Sync();
        Assert.False(one.Model.IsHabitDoneToday("h"));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void FastsAndPrayersAreShared(bool damaged)
    {
        var (one, two, _) = Linked();
        var past = DateTime.Today.AddDays(-20);
        one.Do(p =>
        {
            p.Model.Fasting.Data.OpeningQadhaBalance = 5;
            p.Model.Fasting.Data.QadhaDays[ActivityLedger.Key(past)] = FastingPolicy.StatusDone;
            p.Model.PlanFastingDay(DateTime.Today.AddDays(3));
            PrayerLog.Set(p.Model.PrayerLog.Data, past, 1, PrayerMark.Prayed);
            p.Model.PrayerLog.Save();
        });
        two.Do(p => { PrayerLog.Set(p.Model.PrayerLog.Data, past, 2, PrayerMark.Missed); p.Model.PrayerLog.Save(); });
        one.Sync(); two.Sync(); one.Sync();
        if (damaged)
        {
            one.Stop();
            foreach (var name in new[] { "fasting.json", "prayer-log.json" })
            {
                string file = Path.Combine(Path.GetDirectoryName(one.TasksFile)!, name);
                File.Delete(file + ".bak");
                File.WriteAllText(file, "{ damaged");
            }
            one.Start();
            Assert.Empty(one.Model.Fasting.Data.QadhaDays);
            one.Sync(); two.Sync();
        }
        foreach (var pc in new[] { one, two })
        {
            Assert.Equal(4, FastingPolicy.ComputeQadhaSummary(pc.Model.Fasting.Data, DateTime.Today).Remaining);
            Assert.True(pc.Model.IsFastPlannedByHand(DateTime.Today.AddDays(3)));
            Assert.Equal((PrayerMark.Prayed, PrayerMark.Missed), (PrayerLog.Get(pc.Model.PrayerLog.Data, past, 1), PrayerLog.Get(pc.Model.PrayerLog.Data, past, 2)));
        }
        two.Do(p => { p.Model.MarkFastingDay(past, null); PrayerLog.Set(p.Model.PrayerLog.Data, past, 1, PrayerMark.None); p.Model.PrayerLog.Save(); });
        two.Sync(); one.Sync();
        Assert.Equal(5, FastingPolicy.ComputeQadhaSummary(one.Model.Fasting.Data, DateTime.Today).Remaining);
        Assert.Equal(PrayerMark.None, PrayerLog.Get(one.Model.PrayerLog.Data, past, 1));
    }

    [Fact]
    public void OnlyWhatCanBeReadIsTaken()
    {
        string What(string json) => json;
        Assert.True(TaskLink.Usable("Tasks/1/what", What("""{"Title":"A","Created":"2026-12-25T01:02:03Z"}""")));
        Assert.True(TaskLink.Usable("Tasks/1/later", "{}"));
        foreach (var bad in new[] { "{}", "3", """{"Title":"A","Created":"yesterday"}""", """{"Title":"A","Created":"2026-12-25T01:02:03Z","Due":7}""" })
            Assert.False(TaskLink.Usable("Tasks/1/what", bad), bad);
        Assert.False(TaskLink.Usable("Tasks/1/focus", "\"long\""));
        Assert.False(TaskLink.Usable("Tasks/1/steps", "3"));

        // An all-day task keeps its day whatever the time zone, and the texts are the same after a trip through the file.
        var task = new TodoTaskItem { Id = "1", Title = "A", DueTime = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Local), AllDay = true };
        var flat = TaskLink.Flatten([task]);
        Assert.Contains("\"Due\":\"2026-12-26T00:00:00\"", Assert.Single(flat).Value);
        var copy = new TodoTaskItem { Id = "1" };
        TaskLink.Set(copy, "what", flat.Single().Value);
        Assert.Equal(flat, TaskLink.Flatten([copy]));
    }
}
