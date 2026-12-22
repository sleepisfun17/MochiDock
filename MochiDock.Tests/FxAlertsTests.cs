using MochiDock.Core;

namespace MochiDock.Tests;

public class FxAlertsTests
{
    [Theory]
    [InlineData("JPY/IDR", "110", 105.2, 110, true)]
    [InlineData("JPY/IDR", "100,5", 105.2, 100.5, false)]
    [InlineData("USD/IDR", "17,000", 16500, 17000, true)]
    [InlineData("USD/IDR", "16.000", 16500, 16000, false)]
    [InlineData("USD/IDR", "16.250,50", 16500, 16250.5, false)]
    [InlineData("USD/IDR", "16 800", 16500, 16800, true)]
    [InlineData("USD/JPY", "150.125", 156.3, 150.125, false)]
    public void TheRateNowDecidesTheDirectionAndWhatAPointMeans(string pair, string text, double rate, double target, bool above)
    {
        var (alert, problem) = FxAlerts.Create(pair, text, (decimal)rate);
        Assert.Null(problem);
        Assert.Equal((pair, (decimal)target, above), (alert!.Pair, alert.Target, alert.Above));
    }

    [Theory]
    [InlineData("", 105.0)]
    [InlineData("abc", 105.0)]
    [InlineData("-5", 105.0)]
    [InlineData("0", 105.0)]
    [InlineData("1100", 105.0)]
    [InlineData("105", 105.0)]
    [InlineData("110", null)]
    public void RefusesWhatCannotBeATarget(string text, double? rate)
    {
        var (alert, problem) = FxAlerts.Create("JPY/IDR", text, (decimal?)rate);
        Assert.Null(alert);
        Assert.False(string.IsNullOrEmpty(problem));
    }

    [Fact]
    public void ReachingWorksInBothDirectionsAndKeepsOneAlertPerShownPair()
    {
        var up = new FxAlert { Pair = "JPY/IDR", Target = 110, Above = true };
        var down = new FxAlert { Pair = "USD/JPY", Target = 150, Above = false, ReachedAt = 149.8m };
        Assert.False(FxAlerts.IsReached(up, 109.99m));
        Assert.True(FxAlerts.IsReached(up, 110m));
        Assert.False(FxAlerts.IsReached(down, 150.01m));
        Assert.True(FxAlerts.IsReached(down, 149.8m));
        Assert.Equal($"USD/JPY fell to {FxPairPolicy.Format(149.8m, "USD/JPY")} · your target was 150", FxAlerts.NoticeText(down));
        var newer = new FxAlert { Pair = "JPY/IDR", Target = 111, Above = true };
        Assert.Equal([down, newer], FxAlerts.Clean([up, down, newer, new FxAlert { Pair = "EUR/USD", Target = 1 }, new FxAlert { Pair = "USD/JPY" }], ["USD/JPY", "JPY/IDR", "USD/IDR"]).OrderBy(a => a.Pair == "JPY/IDR"));
        Assert.Empty(FxAlerts.Clean(null, []));
    }
}
