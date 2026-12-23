using MochiDock.Core;

public class AirAndUvTests
{
    static readonly DateTime Day = new(2026, 12, 22);

    [Fact]
    public void WarnsOncePerDayAndAgainOnlyWhenItGetsWorse()
    {
        var notice = new AirAndUvNotice();
        Assert.Null(notice.Evaluate(Day, 5, 100));
        Assert.Equal("Strong sun · UV 6 High", notice.Evaluate(Day, 6, 120));
        Assert.Equal("Poor air · AQI 120 Unhealthy if sensitive", notice.Evaluate(Day, 7, 120));
        Assert.Null(notice.Evaluate(Day, 7, 140));
        Assert.Equal("Strong sun · UV 8 Very high", notice.Evaluate(Day, 8, null));
        Assert.Null(notice.Evaluate(Day, 7, null));   // falling again
        Assert.Null(notice.Evaluate(Day, null, null));
        Assert.Equal("Strong sun · UV 7 High", notice.Evaluate(Day.AddDays(1), 7, null));
    }

    [Fact]
    public void LevelsChangeWhereTheNamesDo()
    {
        Assert.Equal([IndexLevel.Good, IndexLevel.Moderate, IndexLevel.Elevated, IndexLevel.High, IndexLevel.Severe], new int?[] { 2, 5, 7, 10, 11 }.Select(AirAndUv.UvLevel));
        Assert.Equal([IndexLevel.Good, IndexLevel.Moderate, IndexLevel.Elevated, IndexLevel.High, IndexLevel.Severe], new int?[] { 50, 100, 150, 200, 201 }.Select(AirAndUv.AqiLevel));
        Assert.Equal((IndexLevel.None, IndexLevel.None), (AirAndUv.UvLevel(null), AirAndUv.AqiLevel(null)));
    }

    [Theory]
    [InlineData("""{"current":{"us_aqi":104}}""", 104)]
    [InlineData("""{"current":{"us_aqi":null}}""", null)]
    [InlineData("""{"error":true}""", null)]
    [InlineData("[]", null)]
    public void ReadsTheAirQualityIndex(string json, int? expected) => Assert.Equal(expected, AirAndUv.ParseAqi(json));
}

public class FocusLengthsTests
{
    [Theory]
    [InlineData("25", 25)]
    [InlineData(" 45 min ", 45)]
    [InlineData("120m", 120)]
    [InlineData("0", null)]
    [InlineData("121", null)]
    [InlineData("1.5", null)]
    [InlineData("-5", null)]
    [InlineData("", null)]
    public void ReadsWholeMinutes(string text, int? expected) => Assert.Equal(expected, FocusLengths.Parse(text, FocusLengths.MaxFocus));

    [Fact]
    public void TheClockCountsPastAnHourAndKeepsItsOwnLength()
    {
        Assert.Equal("90:00", FocusLengths.Clock(TimeSpan.FromMinutes(90)));
        Assert.Equal("04:05", FocusLengths.Clock(TimeSpan.FromSeconds(245)));
        var now = DateTimeOffset.UnixEpoch;
        var clock = new PomodoroClock(() => now) { DefaultMinutes = 40 };
        Assert.Equal(40, clock.RemainingTime.TotalMinutes);
        clock.StartWork(90);
        clock.DefaultMinutes = 30;   // a running session is left alone
        now = now.AddMinutes(12);
        clock.Pause();
        now = now.AddMinutes(60);
        Assert.True(clock.IsWork);
        Assert.Equal(12, clock.Elapsed.TotalMinutes);
        clock.Reset();
        Assert.Equal(30, clock.RemainingTime.TotalMinutes);
        clock.StartBreak(5);
        clock.Pause();
        Assert.False(clock.IsWork);
    }
}
