using MochiDock.Core;

public class TabOverflowLayoutTests
{
    static readonly double[] Five = { 30, 30, 30, 30, 30 };

    [Fact]
    public void EverythingFitsWithoutAMoreButton()
    {
        var r = TabOverflowLayout.Fit(Five, 150, 30, 0);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Shown);
        Assert.Empty(r.Overflow);
        Assert.False(r.HasOverflow);
    }

    [Fact]
    public void OverflowKeepsRoomForTheMoreButton()
    {
        // 140 wide: all five (150) do not fit; with 30 kept for More, three tabs (90) fit and two go into the menu.
        var r = TabOverflowLayout.Fit(Five, 140, 30, 0);
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
        Assert.Equal(new[] { 3, 4 }, r.Overflow);
        Assert.True(r.HasOverflow);
    }

    [Fact]
    public void TheSelectedTabIsShownEvenAtTheEnd()
    {
        var r = TabOverflowLayout.Fit(Five, 140, 30, 4);
        Assert.Equal(new[] { 0, 1, 4 }, r.Shown);
        Assert.Equal(new[] { 2, 3 }, r.Overflow);
    }

    [Fact]
    public void AWideSelectedTabPushesOutAsManyTabsAsNeeded()
    {
        // The selected tab shows its label (90 wide). 160 wide leaves 130 beside More: four tabs (120) fit, but the selected one
        // needs 90, so the last three that fit make room for it.
        var widths = new double[] { 30, 30, 30, 30, 90 };
        var r = TabOverflowLayout.Fit(widths, 160, 30, 4);
        Assert.Equal(new[] { 0, 4 }, r.Shown);
        Assert.Equal(new[] { 1, 2, 3 }, r.Overflow);
    }

    [Fact]
    public void ASelectedTabThatAlreadyFitsChangesNothing()
    {
        var r = TabOverflowLayout.Fit(Five, 140, 30, 1);
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
    }

    [Fact]
    public void WhenNothingFitsTheSelectedTabStillShows()
    {
        var r = TabOverflowLayout.Fit(Five, 20, 30, 2);
        Assert.Equal(new[] { 2 }, r.Shown);
        Assert.Equal(new[] { 0, 1, 3, 4 }, r.Overflow);
    }

    [Fact]
    public void NoTabsAndUnboundedWidth()
    {
        Assert.Empty(TabOverflowLayout.Fit(Array.Empty<double>(), 100, 30, 0).Shown);
        Assert.Equal(5, TabOverflowLayout.Fit(Five, double.PositiveInfinity, 30, -1).Shown.Count);
    }
}
