using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public sealed class ListWheelPolicyTests
{
    private readonly ListWheelPolicy _policy = new();
    private bool Notch(bool overSlider, long ms, double y = 50, bool canScroll = true, bool shift = false) =>
        _policy.ChangesSlider(overSlider, canScroll, shift, 100, y, ms);

    [Fact]
    public void PointingAtASliderChangesItWithoutAClick()
    {
        Assert.True(Notch(true, 1000));
        Assert.True(Notch(true, 1050));
    }

    [Fact]
    public void AScrollKeepsScrollingWhenASliderPassesUnderThePointer()
    {
        Assert.False(Notch(false, 1000));
        for (long ms = 1100; ms <= 3000; ms += 100) Assert.False(Notch(true, ms));
    }

    [Fact]
    public void APauseOrAMoveGivesTheWheelToTheSlider()
    {
        Assert.False(Notch(false, 1000));
        Assert.True(Notch(true, 1000 + ListWheelPolicy.PauseMs));
        Assert.False(Notch(false, 2000));
        Assert.True(Notch(true, 2050, y: 50 + ListWheelPolicy.MoveTolerance + 1));
    }

    [Fact]
    public void AListThatFitsAndShiftAlwaysChangeTheSlider()
    {
        Assert.False(Notch(false, 1000, canScroll: false));
        Assert.True(Notch(true, 1050, canScroll: false));
        Assert.False(Notch(false, 1100));
        Assert.True(Notch(true, 1150, shift: true));
        Assert.False(Notch(false, 1200, shift: true));
    }
}
