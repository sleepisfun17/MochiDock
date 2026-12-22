using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MochiDock.Controls;
using MochiDock.Core;
using MochiDock.Models;
using MochiDock.Services;
using MochiDock.ViewModels;

namespace MochiDock.AppTests;

[Collection(WpfCollection.Name)]
public sealed class MeetingReminderTests(WpfFixture wpf)
{
    private static readonly DateTime Now = new(2026, 12, 4, 12, 0, 0);
    private const string FirstLink = "https://meet.google.com/abc-defg-hij";
    private const string UpdatedLink = "https://meet.google.com/uvw-xyzz-abc";
    private const string OtherLink = "https://meet.google.com/klm-nopq-rst";

    [Fact]
    public void ClickingJoinUsesTheCurrentLinkForTheNamedMeetingAndAcknowledgesOnlyThatMeeting() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var first = Meeting("First meeting", Now.AddMinutes(-1), FirstLink);
        var other = Meeting("Other meeting", Now, OtherLink);
        var firstReminder = fixture.Show(first, other);
        Assert.Equal("First meeting now (+1)", fixture.Model.HardwareNoticeText);
        Assert.Equal(Visibility.Visible, fixture.Join.Visibility);

        // The click must read the current snapshot even before its change notification reaches the dispatcher.
        fixture.SetSnapshot([other, first with { JoinUrl = UpdatedLink }]);
        fixture.ClickJoin();

        Assert.Equal(UpdatedLink, Assert.Single(fixture.Opened));
        Assert.Equal(firstReminder.ItemKey, Assert.Single(fixture.Acknowledged));
        Assert.False(fixture.Model.IsHardwareNoticeVisible);
        Assert.False(fixture.Model.IsExpanded);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalendarRefreshHidesJoinWhenTheMeetingDisappearsOrItsLinkBecomesUnsupported(bool replaceWithUnsupportedLink) => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var meeting = Meeting("First meeting", Now, FirstLink);
        var duplicateOnAnotherCalendar = meeting with { CalendarSourceId = "other-feed", JoinUrl = OtherLink };
        fixture.Show(meeting, Meeting("Other meeting", Now, OtherLink));
        Assert.Equal(Visibility.Visible, fixture.Join.Visibility);

        AgendaEvent[] refreshed = replaceWithUnsupportedLink
            ? [meeting with { JoinUrl = "https://example.test/call" }, duplicateOnAnotherCalendar]
            : [duplicateOnAnotherCalendar];
        Task.Run(() => fixture.SetSnapshot(refreshed, notify: true)).GetAwaiter().GetResult();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Loaded, new Action(() => { }));

        Assert.Equal(Visibility.Collapsed, fixture.Join.Visibility);
        Assert.True(fixture.Model.IsHardwareNoticeVisible);
        fixture.ClickJoin();
        Assert.Empty(fixture.Opened);
        Assert.Empty(fixture.Acknowledged);
    });

    [Fact]
    public void ExpiredReminderCannotLaunchEvenBeforeTheTimerClearsIt() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        fixture.Show(Meeting("First meeting", Now, FirstLink));
        Assert.Equal(Visibility.Visible, fixture.Join.Visibility);

        fixture.Expire();
        fixture.ClickJoin();

        Assert.False(fixture.Model.IsHardwareNoticeVisible);
        Assert.Empty(fixture.Opened);
        Assert.Empty(fixture.Acknowledged);
    });

    [Fact]
    public void JoiningFromTheZeroLeadReminderLeavesTheMeetingUnacknowledged() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var reminder = fixture.Show([Meeting("First meeting", Now, FirstLink)], leadMinutes: 0);
        Assert.Equal(ReminderStage.Before, reminder.Stage);

        fixture.ClickJoin();

        Assert.Equal(FirstLink, Assert.Single(fixture.Opened));
        Assert.Empty(fixture.Acknowledged);
    });

    // ---- A task reminder: Done and +10 min in the place of Join ------------------------------------------------------

    [Fact]
    public void DoneTicksOffTheNamedTaskAndEndsTheNotice() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var (first, other) = (fixture.AddTask("Send report", 0), fixture.AddTask("Other task", 1));
        fixture.ShowTasks();
        Assert.Equal(Visibility.Visible, fixture.TaskButtons.Visibility);
        Assert.Equal(Visibility.Collapsed, fixture.Join.Visibility);
        fixture.SavePicture("task-reminder");

        fixture.Click("TaskReminderDoneButton");
        Assert.Equal((true, false), (first.IsCompleted, other.IsCompleted));
        Assert.False(fixture.Model.IsHardwareNoticeVisible);
        fixture.Click("TaskReminderDoneButton");   // a second click must not untick it
        Assert.True(first.IsCompleted);
    });

    [Fact]
    public void TenMinutesLaterMovesTheTaskAndItsNextReminderIsWhenItIsDue() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var task = fixture.AddTask("Send report", 0);
        fixture.ShowTasks();
        fixture.Click("TaskReminderLaterButton");
        Assert.InRange((task.DueTime!.Value - DateTime.Now).TotalMinutes, 9.8, 10);
        Assert.False(task.IsCompleted);
        Assert.StartsWith("Moved to ", fixture.Model.HardwareNoticeText);
        Assert.Equal(Visibility.Collapsed, fixture.TaskButtons.Visibility);
        Assert.Empty(fixture.DueNow());   // no "in 10 min" half a minute after the click
    });

    [Fact]
    public void TheButtonsGoWhenTheTaskIsDealtWithElsewhereOrTheNoticeEnds() => wpf.Run(() =>
    {
        using var fixture = new ReminderFixture();
        var task = fixture.AddTask("Send report", 0);
        fixture.ShowTasks();
        fixture.Model.SnoozeTask(task, TaskSnoozePreset.Hour1);
        Assert.Equal(Visibility.Collapsed, fixture.TaskButtons.Visibility);
        fixture.Click("TaskReminderDoneButton");
        Assert.False(task.IsCompleted);
    });

    private static AgendaEvent Meeting(string title, DateTime start, string url) =>
        new(title, title, start, start.AddHours(1), false, "", url) { CalendarSourceId = "feed" };

    // The main view model normally composes hardware, network and persistence services. Populate only the notice inputs.
    private sealed class ReminderFixture : IDisposable
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly DispatcherTimer _noticeTimer = new();
        private readonly CalendarFeedService _feed = (CalendarFeedService)RuntimeHelpers.GetUninitializedObject(typeof(CalendarFeedService));

        public MainViewModel Model { get; } = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        public List<string> Opened { get; } = [];
        public HashSet<string> Acknowledged { get; } = [];
        public Button Join { get; }
        public StackPanel TaskButtons { get; }
        private readonly CapsuleNoticeReadout _view;
        private readonly TasksService _tasks;

        public ReminderFixture()
        {
            AppResources.Load();
            SetField("_settings", new AppSettings { EnablePrayerTimes = false, EnableAgendaReminders = false, EnableDesktopCompanion = false, QuietHoursEnabled = false });
            SetField("_displayAwake", true);
            SetField("_currentMedia", new MediaInfo());   // the short faces read it when their timers end, seconds after the test
            SetField("_notificationQueue", new List<IslandCardType>());
            SetField("_hardwareNoticeTimer", _noticeTimer);
            SetField("_acknowledgedReminders", Acknowledged);
            SetField("_shownReminders", new HashSet<string>());
            _tasks = new TasksService();
            _tasks.Tasks.Clear();
            SetField("_tasksService", _tasks);
            SetField("_workBreak", Activator.CreateInstance(typeof(MainViewModel).GetField("_workBreak", Private)!.FieldType)!);
            SetField("_activity", new ActivityStore());
            SetField("<Updates>k__BackingField", new UpdatesViewModel(Model));
            SetField("_openMeetingReminderLink", (Func<string, bool>)(url => { Opened.Add(url); return true; }));
            SetSnapshot([]);
            InvokeModel("SetReminderCalendar", _feed);
            var view = _view = new CapsuleNoticeReadout { DataContext = Model };
            Join = (Button)view.FindName("MeetingReminderJoinButton");
            TaskButtons = (StackPanel)view.FindName("TaskReminderButtons");
        }

        public TodoTaskItem AddTask(string title, int minute)
        {
            typeof(MainViewModel).GetProperty(nameof(MainViewModel.CalendarFeed))!.SetValue(Model, null);   // the bare feed above has no list of calendars
            var task = new TodoTaskItem { Title = title, DueTime = DateTime.Now.AddMinutes(-2 + minute) };
            _tasks.Tasks.Add(task);
            return task;
        }

        public IReadOnlyList<AgendaReminder> DueNow() =>
            (IReadOnlyList<AgendaReminder>)typeof(MainViewModel).GetMethod("DueReminders", Private)!.Invoke(Model, null)!;

        public void ShowTasks()
        {
            InvokeModel("ShowAgendaReminder", DueNow());
            _noticeTimer.Stop();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Loaded, new Action(() => { }));   // the bindings start
        }

        public void Click(string button) => ((Button)_view.FindName(button)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        public void SavePicture(string name)
        {
            double width = _view.MeasureCapsuleWidth() - 72;
            _view.Measure(new Size(width, 32));
            _view.Arrange(new Rect(0, 0, width, 32));
            _view.UpdateLayout();
            CardPicture.Save(_view, width, 32, name);
        }

        public AgendaReminder Show(params AgendaEvent[] events) => Show(events, leadMinutes: 10);

        public AgendaReminder Show(AgendaEvent[] events, int leadMinutes)
        {
            SetSnapshot(events);
            var due = AgendaReminderPolicy.Due(events, [], Now, leadMinutes, new HashSet<string>());
            InvokeModel("ShowAgendaReminder", due);
            _noticeTimer.Stop();
            return due[0];
        }

        public void SetSnapshot(AgendaEvent[] events, bool notify = false)
        {
            typeof(CalendarFeedService).GetProperty(nameof(CalendarFeedService.Events))!.SetValue(_feed, events);
            if (notify) typeof(CalendarFeedService).GetMethod("RaiseChanged", Private)!.Invoke(_feed, null);
        }

        public void Expire() => SetField("_hardwareNoticeUntil", DateTimeOffset.UtcNow.AddSeconds(-1));

        public void ClickJoin() => Join.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        private void SetField(string name, object value) => typeof(MainViewModel).GetField(name, Private)!.SetValue(Model, value);

        private void InvokeModel(string name, params object[] args) => typeof(MainViewModel).GetMethod(name, Private)!.Invoke(Model, args);

        public void Dispose()
        {
            _noticeTimer.Stop();
            InvokeModel("StopAgendaReminders");
        }
    }
}
