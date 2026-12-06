using MochiDock.Core;

public class TabOverflowLayoutTests
{
    static readonly double[] Five = { 30, 30, 30, 30, 30 };

    [Fact]
    public void EverythingFitsWithoutAMoreButton()
    {
        // 5 * 30 + 60 active reserve = 210 <= 210: all tabs fit with no More button.
        var r = TabOverflowLayout.Fit(Five, 60, 210, 30);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Shown);
        Assert.Empty(r.Overflow);
        Assert.False(r.HasOverflow);
    }

    [Fact]
    public void OverflowKeepsRoomForMoreButtonAndActiveReserve()
    {
        // 200 wide: 150 + 60 > 200, so reserve 30 for More + 60 for active label => 110 budget => 3 tabs (90) fit, 2 overflow.
        var r = TabOverflowLayout.Fit(Five, 60, 200, 30);
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
        Assert.Equal(new[] { 3, 4 }, r.Overflow);
        Assert.True(r.HasOverflow);
    }

    [Fact]
    public void CutoffIsContiguousPrefixAndSuffixRegardlessOfOrder()
    {
        var widths = new double[] { 28, 32, 28, 30, 34 };
        var r = TabOverflowLayout.Fit(widths, 70, 190, 28);
        // Budget = 190 - 28 - 70 = 92 => 28 + 32 + 28 = 88 <= 92 (3 tabs), +30 = 118 > 92.
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
        Assert.Equal(new[] { 3, 4 }, r.Overflow);
    }

    [Fact]
    public void WhenBudgetFitsNoTabsAllGoToOverflow()
    {
        var r = TabOverflowLayout.Fit(Five, 60, 80, 30);
        Assert.Empty(r.Shown);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Overflow);
        Assert.True(r.HasOverflow);
    }

    [Fact]
    public void NoTabsAndUnboundedWidth()
    {
        Assert.Empty(TabOverflowLayout.Fit(Array.Empty<double>(), 60, 100, 30).Shown);
        Assert.Equal(5, TabOverflowLayout.Fit(Five, 60, double.PositiveInfinity, 30).Shown.Count);
    }
}
