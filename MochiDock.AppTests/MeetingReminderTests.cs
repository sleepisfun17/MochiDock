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

        public ReminderFixture()
        {
            AppResources.Load();
            SetField("_settings", new AppSettings { EnablePrayerTimes = false, EnableAgendaReminders = false, EnableDesktopCompanion = false, QuietHoursEnabled = false });
            SetField("_displayAwake", true);
            SetField("_notificationQueue", new List<IslandCardType>());
            SetField("_hardwareNoticeTimer", _noticeTimer);
            SetField("_acknowledgedReminders", Acknowledged);
            SetField("<Updates>k__BackingField", new UpdatesViewModel(Model));
            SetField("_openMeetingReminderLink", (Func<string, bool>)(url => { Opened.Add(url); return true; }));
            SetSnapshot([]);
            InvokeModel("SetReminderCalendar", _feed);
            var view = new CapsuleNoticeReadout { DataContext = Model };
            Join = (Button)view.FindName("MeetingReminderJoinButton");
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
