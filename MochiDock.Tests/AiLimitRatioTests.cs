using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class AiLimitRatioTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static LimitSample S(int minutesAgo, double shortUsed, double longUsed, string key = "") =>
        new(Now.AddMinutes(-minutesAgo), key, shortUsed, longUsed);

    [Fact]
    public void PairsMatchFiveHourAndSevenDayBarsPerGroup()
    {
        var pairs = AiLimitRatio.Pair(new (string, double)[]
        {
            ("5 hours", 0.4), ("7 days", 0.1), ("Opus, 7 days", 0.2),
            ("Gemini, 5 hours", 0.5), ("Gemini, 7 days", 0.3), ("Argon, 7 days", 0.9),
        });
        Assert.Equal(2, pairs.Count);
        Assert.Contains(pairs, p => p.Key == "" && p.Short == 0.4 && p.Long == 0.1);
        Assert.Contains(pairs, p => p.Key == "Gemini" && p.Short == 0.5 && p.Long == 0.3);
    }

    [Fact]
    public void WeeklyRiseOverFiveHourRiseGivesTheShare()
    {
        // 5h climbs 0.40 while the week climbs 0.04: a full window is 10% of the week.
        var samples = new[] { S(30, 0.0, 0.10), S(20, 0.20, 0.12), S(10, 0.40, 0.14) };
        var estimate = AiLimitRatio.Estimate(samples, currentLong: 0.14, Now)!;
        Assert.Equal(0.10, estimate.WeeklyShare, 3);
        Assert.Equal(10.0, estimate.WindowsPerWeek, 2);
        Assert.Equal(8.6, estimate.WindowsLeft, 2);
    }

    [Fact]
    public void TooLittleMovementShowsNothing()
    {
        Assert.Null(AiLimitRatio.Estimate(new[] { S(10, 0.0, 0.10), S(5, 0.10, 0.11) }, 0.11, Now));
        Assert.Null(AiLimitRatio.Estimate(new[] { S(10, 0.0, 0.10), S(5, 0.50, 0.10) }, 0.10, Now));   // the week did not move
    }

    [Fact]
    public void ResetsGapsAndOldPairsAreSkipped()
    {
        var samples = new[]
        {
            S(200, 0.0, 0.10), S(190, 0.50, 0.15),   // valid: 5h +0.50, week +0.05
            S(100, 0.90, 0.40), S(95, 0.05, 0.40),   // 5h reset: skipped
            S(60, 0.05, 0.40), S(10, 0.60, 0.90),    // 50-minute gap: skipped
            S(9, 0.60, 0.90), S(3, 0.70, 0.91),      // valid: 5h +0.10, week +0.01
        };
        var estimate = AiLimitRatio.Estimate(samples, 0.91, Now)!;
        Assert.Equal(0.10, estimate.WeeklyShare, 3);   // only the two valid pairs count
    }

    [Fact]
    public void ValidPairsAroundAResetStillCount()
    {
        var samples = new[]
        {
            S(60, 0.0, 0.10), S(50, 0.50, 0.15),
            S(40, 0.05, 0.15),                       // reset
            S(30, 0.55, 0.20),
        };
        var estimate = AiLimitRatio.Estimate(samples, 0.20, Now)!;
        Assert.Equal(0.10, estimate.WeeklyShare, 3);
    }

    [Fact]
    public void PairsOlderThanAWeekAreIgnored()
    {
        var samples = new[] { new LimitSample(Now.AddDays(-9), "", 0.0, 0.0), new LimitSample(Now.AddDays(-9).AddMinutes(5), "", 0.8, 0.4) };
        Assert.Null(AiLimitRatio.Estimate(samples, 0.4, Now));
    }

    [Fact]
    public void RepeatsInsideTheHeartbeatAreRedundant()
    {
        var last = S(5, 0.2, 0.1);
        Assert.True(AiLimitRatio.IsRedundant(last, S(0, 0.2, 0.1)));
        Assert.False(AiLimitRatio.IsRedundant(last, S(0, 0.3, 0.1)));
        Assert.False(AiLimitRatio.IsRedundant(S(15, 0.2, 0.1), S(0, 0.2, 0.1)));
        Assert.False(AiLimitRatio.IsRedundant(null, S(0, 0.2, 0.1)));
    }

    [Fact]
    public void DescribeIsShortAndNamesTheGroupWhenThereAreSeveral()
    {
        Assert.Equal("5h ≈ 9.0% of weekly · 3.1 full windows left", AiLimitRatio.Describe(new LimitRatioEstimate(0.09, 11.1, 3.1)));
        Assert.Equal("Gemini: 5h ≈ 12% of weekly · 15 full windows left", AiLimitRatio.Describe(new LimitRatioEstimate(0.12, 8.3, 15.2), "Gemini"));
    }
}
