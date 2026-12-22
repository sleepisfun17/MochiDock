using MochiDock.Core;

public class AiLimitChartTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    static LimitSample S(double hoursAgo, double five, double week) => new(Now.AddHours(-hoursAgo), "", five, week);

    [Fact]
    public void ReadingsAreDrawnFromOldToNewOnOnePercentScale()
    {
        var g = AiLimitChart.Build(AiLimitChart.InSpan(new[] { S(0, 0.5, 1), S(0.5, 0, 0.5), S(30, 0.9, 0.9) }, 1, Now), 1, Now, 240, 52)!;
        var five = Assert.Single(g.ShortLine);
        Assert.Equal(new ChartPoint(235, 51), five[0]);
        Assert.Equal(new ChartPoint(240, 26), five[1]);
        Assert.Equal(new ChartPoint(240, 1), g.LongLine[0][1]);
        Assert.Null(AiLimitChart.Build(new[] { S(1, 0, 0) }, 1, Now, 240, 52));
        Assert.Null(AiLimitChart.Build(new[] { S(1, 0, 0), S(0, 0, 0) }, 1, Now, 0, 52));
    }

    [Fact]
    public void TimeWithoutReadingsBreaksTheLine()
    {
        var g = AiLimitChart.Build(new[] { S(9, .1, .1), S(8.5, .2, .1), S(5, .1, .1), S(1, .1, .1), S(.5, .1, .1) }, 1, Now, 240, 52)!;
        Assert.Equal(new[] { 2, 1, 2 }, g.ShortLine.Select(r => r.Count));
        Assert.Equal(new[] { 2, 1, 2 }, g.LongLine.Select(r => r.Count));
        Assert.Empty(g.WeeklyResets);
    }

    [Fact]
    public void WeeklyResetsAreMarkedAndSmallCorrectionsAreNot()
    {
        var g = AiLimitChart.Build(new[] { S(20, .1, .80), S(18, .1, .78), S(12, .1, .02), S(6, .1, .1) }, 1, Now, 240, 52)!;
        Assert.Equal(120, Assert.Single(g.WeeklyResets), 6);
    }

    [Fact]
    public void AUsedUpLimitCountsOnceUntilItResets()
    {
        var samples = new[] { S(10, .9, .3), S(9, 1, .35), S(8.8, .99, .35), S(8.6, 1, .35), S(6, 0, .35), S(4, 1, .5), S(1, .2, .5) };
        var summary = AiLimitChart.Summarize(samples);
        Assert.Equal(new AiLimitHistorySummary(2, 0, 1, .5), summary);
        Assert.Equal("Hit the 5h limit 2× · weekly peak 50%", AiLimitChart.Describe(summary));
        Assert.Equal(2, AiLimitChart.Build(samples, 1, Now, 240, 52)!.LimitHits.Count);
        Assert.Equal("5h peak 99% · weekly limit 1×", AiLimitChart.Describe(new(0, 1, .994, 1)));
    }

    [Fact]
    public void HoveringFindsTheNearestReading()
    {
        var samples = new[] { S(12, .62, .18), S(1, .1, .2) };
        Assert.Same(samples[0], AiLimitChart.Nearest(samples, 1, Now, .52));
        Assert.Null(AiLimitChart.Nearest(samples, 1, Now, .75));
        Assert.Null(AiLimitChart.Nearest(Array.Empty<LimitSample>(), 1, Now, .5));
        Assert.EndsWith(" · 5h 62% · weekly 18%", AiLimitChart.PointText(samples[0]));
    }
}
