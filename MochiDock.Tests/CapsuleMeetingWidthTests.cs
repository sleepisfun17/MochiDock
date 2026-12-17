using MochiDock.Core;

public class CapsuleMeetingWidthTests
{
    [Fact]
    public void TheCapsuleGrowsWithTheMeetingText()
    {
        Assert.Equal(CapsuleWidths.MeetingMinWidth, CapsuleWidths.ForMeeting(40));
        Assert.Equal(354, CapsuleWidths.ForMeeting(260));
        Assert.Equal(CapsuleWidths.MeetingMaxWidth, CapsuleWidths.ForMeeting(600));
    }
}
