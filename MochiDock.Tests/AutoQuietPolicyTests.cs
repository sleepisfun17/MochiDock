using MochiDock.Core;

namespace MochiDock.Tests;

public class AutoQuietPolicyTests
{
    static readonly AutoQuietOptions All = new(true, true, true);

    [Fact]
    public void NothingHoldsWhenAllOptionsAreOff()
    {
        Assert.Equal(HoldReason.None, AutoQuietPolicy.Decide(default, CalendarActivityKind.Meeting, focusSessionWorking: true, fullScreenOrPresenting: true, gameRunning: false));
    }

    [Theory]
    [InlineData(CalendarActivityKind.Meeting, false, false, HoldReason.Meeting)]
    [InlineData(CalendarActivityKind.Working, true, false, HoldReason.Focus)]
    [InlineData(CalendarActivityKind.None, false, true, HoldReason.FullScreen)]
    [InlineData(CalendarActivityKind.Meeting, true, true, HoldReason.Meeting)]   // a meeting names the summary over focus
    [InlineData(CalendarActivityKind.Eating, false, false, HoldReason.None)]      // only meetings hold, not other calendar activities
    public void EachSituationHoldsWhenItsOptionIsOn(CalendarActivityKind activity, bool focus, bool fullScreen, HoldReason expected)
    {
        Assert.Equal(expected, AutoQuietPolicy.Decide(All, activity, focus, fullScreen, gameRunning: false));
    }

    [Fact]
    public void EachOptionOnlyCoversItsOwnSituation()
    {
        Assert.Equal(HoldReason.None, AutoQuietPolicy.Decide(new(false, true, true), CalendarActivityKind.Meeting, false, false, false));
        Assert.Equal(HoldReason.None, AutoQuietPolicy.Decide(new(true, false, true), CalendarActivityKind.None, true, false, false));
        Assert.Equal(HoldReason.None, AutoQuietPolicy.Decide(new(true, true, false), CalendarActivityKind.None, false, true, false));
    }

    [Fact]
    public void AGameIsNeverHeldAsAFullScreenApp()
    {
        // With Do not disturb while gaming off, game-time notifications must stay visible.
        Assert.Equal(HoldReason.None, AutoQuietPolicy.Decide(All, CalendarActivityKind.None, false, fullScreenOrPresenting: true, gameRunning: true));
        Assert.Equal(HoldReason.Meeting, AutoQuietPolicy.Decide(All, CalendarActivityKind.Meeting, false, true, gameRunning: true));
    }

    [Fact]
    public void QuietReasonPrefersSnoozeThenQuietHours()
    {
        var night = new DateTime(2026, 12, 4, 23, 0, 0);
        Assert.Equal(HoldReason.Snooze, AutoQuietPolicy.QuietReason(night, night.AddMinutes(5), true, "22:00", "07:00"));
        Assert.Equal(HoldReason.QuietHours, AutoQuietPolicy.QuietReason(night, default, true, "22:00", "07:00"));
        Assert.Equal(HoldReason.None, AutoQuietPolicy.QuietReason(night, default, false, "22:00", "07:00"));
        Assert.Equal(HoldReason.None, AutoQuietPolicy.QuietReason(night.AddHours(-12), default, true, "22:00", "07:00"));
    }

    [Fact]
    public void EveryReasonHasASummaryHeading()
    {
        foreach (var reason in Enum.GetValues<HoldReason>())
        {
            var (title, subtitle) = AutoQuietPolicy.SummaryHeading(reason);
            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.EndsWith(":", subtitle);
        }
    }
}

public class MissedNotificationsTests
{
    [Fact]
    public void CountsPerAppInAFixedOrderWithPlurals()
    {
        var missed = new MissedNotifications();
        missed.Add("Email", "✉️ a", HoldReason.Meeting);
        missed.Add("WhatsApp", "💬 b", HoldReason.Meeting);
        missed.Add("WhatsApp", "💬 c", HoldReason.Meeting);
        missed.Add("Apps", "📱 d", HoldReason.Focus);

        Assert.Equal(["2 WhatsApp messages", "1 app notification", "1 email"], missed.Details());
        Assert.Equal(4, missed.Total);
        Assert.Equal(HoldReason.Focus, missed.Reason);   // the latest reason titles the summary
    }

    [Fact]
    public void KeepsOnlyTheLatestPreviews()
    {
        var missed = new MissedNotifications();
        for (int i = 0; i < MissedNotifications.MaxPreviews + 5; i++) missed.Add("Discord", "p" + i, HoldReason.Snooze);
        Assert.Equal(MissedNotifications.MaxPreviews, missed.Previews.Count);
        Assert.Equal("p5", missed.Previews[0]);
        Assert.Equal(MissedNotifications.MaxPreviews + 5, missed.Count("Discord"));
    }

    [Fact]
    public void ClearEmptiesEverything()
    {
        var missed = new MissedNotifications();
        missed.Add("Email", "x", HoldReason.QuietHours);
        missed.Clear();
        Assert.True(missed.IsEmpty);
        Assert.Empty(missed.Details());
        Assert.Empty(missed.Previews);
        Assert.Equal(HoldReason.None, missed.Reason);
    }

    [Fact]
    public void AHeldNotificationNeedsAReason() =>
        Assert.Throws<ArgumentException>(() => new MissedNotifications().Add("Email", "x", HoldReason.None));
}
