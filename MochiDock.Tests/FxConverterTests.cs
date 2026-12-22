using MochiDock.Core;

namespace MochiDock.Tests;

public class FxConverterTests
{
    private static readonly Dictionary<string, decimal> Rates = new() { ["USD/JPY"] = 156m, ["USD/IDR"] = 16500m, ["JPY/IDR"] = 105m };

    [Theory]
    [InlineData("5000 yen", "¥5,000 = $32.05 · Rp 525,000")]
    [InlineData("5.000 JPY", "¥5,000 = $32.05 · Rp 525,000")]
    [InlineData("¥5,000", "¥5,000 = $32.05 · Rp 525,000")]
    [InlineData("5k yen to rupiah", "¥5,000 = Rp 525,000")]
    [InlineData("5000 yen in dollars", "¥5,000 = $32.05")]
    [InlineData("Rp 1.650.000", "Rp 1,650,000 = $100 · ¥15,714.29")]
    [InlineData("1,65 juta rupiah ke usd", "Rp 1,650,000 = $100")]
    [InlineData("$12.50", "$12.50 = ¥1,950 · Rp 206,250")]
    [InlineData("1,234.56 usd to idr", "$1,234.56 = Rp 20,370,240")]
    [InlineData("1.234,56 usd to idr", "$1,234.56 = Rp 20,370,240")]
    [InlineData("0.500 usd to jpy", "$0.50 = ¥78")]
    [InlineData("1 rupiah to usd", "Rp 1 = $0.000061")]
    [InlineData("5000", "¥5,000 = $32.05 · Rp 525,000")]
    [InlineData("5000 to usd", "¥5,000 = $32.05")]
    public void SaysWhatAnAmountIsWorth(string text, string result) => Assert.Equal((result, null), FxConverter.Convert(text, Rates, "JPY"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("yen")]
    [InlineData("0 yen")]
    [InlineData("1.2.3 yen")]
    [InlineData("$5 yen")]
    [InlineData("5 beans")]
    [InlineData("5 yen to beans")]
    [InlineData("5 yen to yen")]
    [InlineData("9999999999999999999999999999999999 yen")]
    [InlineData("999999999999 billion yen")]
    public void ExplainsWhatItCannotRead(string? text)
    {
        var (result, problem) = FxConverter.Convert(text, Rates, "JPY");
        Assert.Null(result);
        Assert.NotNull(problem);
    }

    [Fact]
    public void OnlyUsesTheRatesThatAreShown()
    {
        Assert.Equal("Wait for the rates to load", FxConverter.Convert("5 yen", new Dictionary<string, decimal>(), "JPY").Problem);
        Assert.Contains("EUR", FxConverter.Convert("5 euros", Rates, "JPY").Problem);
        var apart = new Dictionary<string, decimal> { ["USD/JPY"] = 156m, ["EUR/IDR"] = 19000m };
        Assert.Equal("¥156 = $1", FxConverter.Convert("156 yen", apart, "JPY").Result);
        Assert.Contains("do not connect", FxConverter.Convert("156 yen to idr", apart, "JPY").Problem);
        // One step through another currency, and a shared symbol means the currency that is shown.
        var chain = new Dictionary<string, decimal> { ["CNY/USD"] = 0.14m, ["USD/SGD"] = 1.3m };
        Assert.Equal("¥100 = $14 · S$18.20", FxConverter.Convert("¥100", chain, "CNY").Result);
    }
}
