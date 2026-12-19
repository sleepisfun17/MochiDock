using System;
using MochiDock.Core;

public class AiUsageBackoffTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 5)]
    [InlineData(3, 10)]
    [InlineData(4, 15)]
    [InlineData(40, 15)]
    [InlineData(0, 2)]
    public void WaitGrowsUntilTheCap(int failures, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), AiUsageBackoff.Delay(failures));

    [Fact]
    public void RetryAfterWinsWhenLongerButStaysCapped()
    {
        Assert.Equal(TimeSpan.FromMinutes(7), AiUsageBackoff.Delay(1, TimeSpan.FromMinutes(7)));
        Assert.Equal(TimeSpan.FromMinutes(5), AiUsageBackoff.Delay(2, TimeSpan.FromSeconds(30)));
        Assert.Equal(AiUsageBackoff.Longest, AiUsageBackoff.Delay(1, TimeSpan.FromHours(3)));
    }
}
