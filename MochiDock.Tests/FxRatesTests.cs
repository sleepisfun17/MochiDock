using MochiDock.Core;
using Xunit;

namespace MochiDock.Tests;

public class FxRatesTests
{
    [Fact]
    public void CrossRatePrecisionAndChange()
    {
        var q = new FxQuote(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 150m, 15000m);
        Assert.Equal(100m, q.Rate("JPY/IDR"));
        Assert.Equal(150m, q.Rate("USD/JPY"));
        Assert.Equal(15000m, q.Rate("USD/IDR"));
        Assert.Equal(10m, FxMath.Percent(110, 100));
        Assert.Equal(3, FxMath.Precision("USD/JPY"));
        Assert.False(FxMath.WithinBudget(Enumerable.Repeat(DateTimeOffset.UtcNow, 900), DateTimeOffset.UtcNow));
    }
}
