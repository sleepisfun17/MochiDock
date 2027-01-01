using MochiDock.Core;
using MochiDock.Services;

/// <summary>The phone app has the same rules and nearly the same words; its tests use the same days.</summary>
public class WindTests
{
    private static List<(DateTime, Wind)> Hours(DateTime from, params double[] speeds) => [.. speeds.Select((s, i) => (from.AddHours(i), new Wind(s, s * 1.3, 270)))];
    private static readonly DateTime Seven = new(2027, 1, 4, 7, 0, 0);
    private static WindOutlook Outlook(DateTime from, params double[] speeds) => Winds.Outlook(Hours(from, speeds), from)!;

    [Theory]
    [InlineData(3.4, 7.4, WindLevel.Light)]
    [InlineData(3.5, null, WindLevel.Breezy)]
    [InlineData(2.0, 8.0, WindLevel.Breezy)]
    [InlineData(6.5, null, WindLevel.Strong)]
    [InlineData(5.0, 12.0, WindLevel.Strong)]
    [InlineData(9.5, null, WindLevel.VeryStrong)]
    [InlineData(4.0, 15.0, WindLevel.VeryStrong)]
    public void LevelsGoByTheNumbersShown(double speed, double? gust, WindLevel level) => Assert.Equal(level, new Wind(speed, gust, null).Level);

    [Fact]
    public void TextNamesTheDirectionItComesFrom()
    {
        Assert.Equal("Strong: 7 m/s, gusts 11, from the west", new Wind(6.6, 11.2, 268).Text);
        Assert.Equal("Light: 3 m/s, from the north", new Wind(3.4, null, 350).Text);
        Assert.Equal("Very strong: 10 m/s", new Wind(9.5, null, null).Text);
        Assert.Equal(["north", "northeast", "north"], new[] { 0, 23, 360 }.Select(d => new Wind(1, null, d).FromName));
    }

    [Fact]
    public void OutlookNamesTheHours()
    {
        // The hour of 6 m/s in between does not end the strong stretch.
        var ride = Outlook(Seven, 2, 2, 5, 8, 6, 9, 5, 2, 1);
        Assert.Equal(new WindOutlook("Strong wind 10:00 to 13:00, up to 9 m/s, gusts 12", WindLevel.Strong, "Easier to ride before 09:00 and after 14:00", 270), ride);
        Assert.EndsWith("gusts 12\nEasier to ride before 09:00 and after 14:00", ride.ToolTip);
        Assert.Equal(new WindOutlook("Strong wind until 09:00, up to 11 m/s, gusts 14", WindLevel.VeryStrong, "Easier to ride after 10:00", 270), Outlook(Seven, 8, 11, 4, 2, 2));
        Assert.Equal(("Strong wind for the next 2 hours, up to 8 m/s, gusts 10", (string?)null), (Outlook(Seven, 8, 8).Text, Outlook(Seven, 8, 8).Easier));
        Assert.Equal("Breezy wind from tomorrow 01:00, up to 5 m/s, gusts 7", Outlook(Seven.AddHours(16), 1, 1, 5).Text);
        Assert.Equal("Strong wind tomorrow 00:00 to 01:00, up to 8 m/s, gusts 10", Outlook(Seven.AddHours(15), 1, 1, 8, 1, 1).Text);
        Assert.Equal("Light wind for the next 2 hours", Outlook(Seven, 1, 2).Text);
        Assert.Null(Winds.Outlook([], Seven));
    }

    [Fact]
    public void TheTaskbarShowsGustsBehindTheSpeedAndTheDirection()
    {
        var weather = new TaskbarSnapshot { WindMetersPerSecond = 4.8, WindGustMetersPerSecond = 8.2, WindFrom = 285 };
        TaskbarBlock Block(TaskbarSnapshot s, bool gusts = true) => Assert.Single(TaskbarReadouts.Build(s, new TaskbarOptions { WeatherWind = true, WeatherGusts = gusts }));
        Assert.Equal(("→ 5/8 m/s", "→ ", "wind 5 m/s, gusts 8"), (Block(weather).Top, Block(weather).TopLabel, Block(weather).Tooltip));
        Assert.Equal("→ 5 m/s", Block(weather, gusts: false).Top);
        Assert.Equal("↘ 5 m/s", Block(weather with { WindGustMetersPerSecond = null, WindFrom = null }).Top);
        Assert.Empty(TaskbarReadouts.Build(weather, new TaskbarOptions { WeatherGusts = true }));   // gusts alone say nothing
        Assert.Equal("↓↙←↖↑↗→↘↓", string.Concat(Enumerable.Range(0, 9).Select(i => new Wind(1, null, i * 45).Arrow)));
        Assert.Equal(["12:00 to 17:00", "until 09:00"], new[] { "Strong wind 12:00 to 17:00, up to 10 m/s", "Strong wind until 09:00, up to 8 m/s" }.Select(t => new WindOutlook(t, WindLevel.Strong, null, null).When));
    }

    [Fact]
    public void WindyGetsOnlyARoundedPosition()
    {
        Assert.Equal("https://www.windy.com/?35.68,-139.77,10", Winds.WindyUrl(35.6812, -139.7671));
        Assert.Null(Winds.WindyUrl(0, 0));
        Assert.True(ShellLaunchPolicy.TryNormalizeUri(Winds.WindyUrl(35.6812, -139.7671), out _));
    }

    [Fact]
    public void TheForecastHasWindAndSkipsWhatIsMissing()
    {
        string At(int hour) => new DateTimeOffset(Seven.AddHours(hour)).ToOffset(TimeSpan.FromHours(9)).ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture);
        string json = $$"""
        {"utc_offset_seconds":32400,"current":{"temperature_2m":4,"wind_speed_10m":2.1,"wind_gusts_10m":5.3,"wind_direction_10m":285},
         "hourly":{"time":["{{At(0)}}","{{At(1)}}","{{At(2)}}"],"temperature_2m":[4,5,6],"weather_code":[0,0,0],"wind_speed_10m":[2.1,null,9.6],"wind_gusts_10m":[4,5],"wind_direction_10m":[285,0,290]},
         "daily":{"time":["2027-01-04","2027-01-05"],"temperature_2m_max":[11,9],"temperature_2m_min":[3,2],"weather_code":[0,0],"wind_speed_10m_max":[10.2,null],"wind_gusts_10m_max":[15.1,3],"wind_direction_10m_dominant":[285,1]}
        }
        """;
        var info = OpenMeteoForecastParser.Parse(json, "Hamamatsu", 34.71, 137.73, Seven)!;
        Assert.Equal([new Wind(2.1, 4, 285), null, new Wind(9.6, null, 290)], info.HourlyList.Select(h => h.Wind));
        Assert.Equal([new Wind(10.2, 15.1, 285), null], info.DailyList.Select(d => d.Wind));
        Assert.Equal("/15", info.DailyList[0].Wind!.GustText);
        Assert.Equal((WindLevel.VeryStrong, 290), (info.WindOutlook!.Level, info.WindOutlook.From));
        Assert.Equal((5.3, 285), (info.WindGust, info.WindFrom));
        Assert.True(info.HasWindyMap);
    }
}
