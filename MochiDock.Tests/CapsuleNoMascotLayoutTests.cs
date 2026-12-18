using MochiDock.Core;

public class CapsuleNoMascotLayoutTests
{
    [Fact]
    public void ClockWeatherWithoutMascotUsesTightBalancedTwoItemPill()
    {
        var withMascot = CapsuleClockLayout.Compute(clockWidth: 36, leftWidth: 22, rightWidth: 52, CapsuleClockAlignment.EqualEdges, space: 12, border: 2.4, hasLeftItem: true);
        var withoutMascot = CapsuleClockLayout.Compute(clockWidth: 36, leftWidth: 22, rightWidth: 52, CapsuleClockAlignment.EqualEdges, space: 12, border: 2.4, hasLeftItem: false);

        // Left column collapses from 76 DIPs down to just rim padding (11 DIPs = 12 - 1 safety half).
        Assert.Equal(11, withoutMascot.LeftColumn, 6);
        Assert.Equal(12, withoutMascot.LeftOuter, 6);
        Assert.Equal(12, withoutMascot.RightOuter, 6);
        Assert.Equal(12, withoutMascot.RightGap, 6);
        Assert.True(withoutMascot.PillWidth < withMascot.PillWidth - 50);
    }

    [Fact]
    public void MeetingCapsuleWithoutMascotReclaimsLeftColumnWidth()
    {
        double withMascot = CapsuleWidths.ForMeeting(140, showMascot: true);
        double withoutMascot = CapsuleWidths.ForMeeting(140, showMascot: false);

        Assert.Equal(withMascot - 34, withoutMascot, 6);
        Assert.Equal(CapsuleWidths.MeetingNoMascotMinWidth, CapsuleWidths.ForMeeting(20, showMascot: false), 6);
    }
}
