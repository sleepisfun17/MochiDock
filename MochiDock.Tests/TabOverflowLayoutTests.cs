using MochiDock.Core;

public class TabOverflowLayoutTests
{
    static readonly double[] Five = { 30, 30, 30, 30, 30 };
    static readonly double[] FiveStrip = { 60, 60, 60, 60, 60 };
    static readonly double[] FiveOverflow = { 76, 76, 76, 76, 76 };

    [Fact]
    public void EverythingFitsWithoutAMoreButton()
    {
        // 5 * 30 + 60 strip reserve = 210 <= 210: all tabs fit with no More button.
        var r = TabOverflowLayout.Fit(Five, FiveStrip, FiveOverflow, 210, 30);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Shown);
        Assert.Empty(r.Overflow);
        Assert.False(r.HasOverflow);
    }

    [Fact]
    public void NoOverflowUsesStripReserveNotMorePillReserve()
    {
        // 215 wide: 5 * 30 + 60 = 210 <= 215 (fits without More!), even though 5 * 30 + 76 = 226 > 215.
        var r = TabOverflowLayout.Fit(Five, FiveStrip, FiveOverflow, 215, 30);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Shown);
        Assert.Empty(r.Overflow);
        Assert.False(r.HasOverflow);
    }

    [Fact]
    public void OverflowKeepsRoomForMoreButtonAndReserve()
    {
        // 200 wide: 150 + 60 > 200. With k=3, 90 + 30 + max(60, 76) = 196 <= 200; k=4 needs 120 + 30 + 76 = 226 > 200.
        var r = TabOverflowLayout.Fit(Five, FiveStrip, FiveOverflow, 200, 30);
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
        Assert.Equal(new[] { 3, 4 }, r.Overflow);
        Assert.True(r.HasOverflow);
    }

    [Fact]
    public void WideStripLabelDoesNotInflateShortOverflowTabs()
    {
        // Tab 1 has a wide strip label (80), while overflow tabs 3 & 4 are short (40 strip, 56 overflow).
        // With k=3: 90 + 30 + max(80, 56) = 200 <= 200, whereas reserving 80+16=96 would falsely drop tab 2.
        var strip = new double[] { 40, 80, 40, 40, 40 };
        var ovf = new double[] { 56, 96, 56, 56, 56 };
        var r = TabOverflowLayout.Fit(Five, strip, ovf, 200, 30);
        Assert.Equal(new[] { 0, 1, 2 }, r.Shown);
        Assert.Equal(new[] { 3, 4 }, r.Overflow);
    }

    [Fact]
    public void WhenBudgetFitsNoTabsAllGoToOverflow()
    {
        var r = TabOverflowLayout.Fit(Five, FiveStrip, FiveOverflow, 80, 30);
        Assert.Empty(r.Shown);
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, r.Overflow);
        Assert.True(r.HasOverflow);
    }

    [Fact]
    public void NoTabsAndUnboundedWidth()
    {
        Assert.Empty(TabOverflowLayout.Fit(Array.Empty<double>(), Array.Empty<double>(), Array.Empty<double>(), 100, 30).Shown);
        Assert.Equal(5, TabOverflowLayout.Fit(Five, FiveStrip, FiveOverflow, double.PositiveInfinity, 30).Shown.Count);
    }
}
