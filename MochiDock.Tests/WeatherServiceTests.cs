using MochiDock.Services;
using Xunit;

namespace MochiDock.Tests;

public class WeatherServiceTests
{
    [Fact]
    public void ParseOpenMeteoForecast_SkipsNullHourlyAndDailyEntries_WithoutFailingForecast()
    {
        var now = new DateTime(2026, 11, 22, 12, 0, 0, DateTimeKind.Local);
        // Open-Meteo writes times in the city's local time (utc_offset_seconds below: Tokyo, UTC+9), so the test does too:
        // the same instants as now + 1, 2, 3 hours on any machine time zone (it used to pass only on a UTC+9 PC).
        var cityNow = new DateTimeOffset(now).ToOffset(TimeSpan.FromSeconds(32400));
        string t1 = cityNow.AddHours(1).ToString("yyyy-MM-ddTHH:00", System.Globalization.CultureInfo.InvariantCulture);
        string t2 = cityNow.AddHours(2).ToString("yyyy-MM-ddTHH:00", System.Globalization.CultureInfo.InvariantCulture);
        string t3 = cityNow.AddHours(3).ToString("yyyy-MM-ddTHH:00", System.Globalization.CultureInfo.InvariantCulture);

        string json = $$"""
        {
          "utc_offset_seconds": 32400,
          "current": {
            "temperature_2m": 18.5,
            "wind_speed_10m": 3.2,
            "weather_code": 2,
            "uv_index": 5.6
          },
          "hourly": {
            "time": ["{{t1}}", "{{t2}}", "{{t3}}"],
            "temperature_2m": [19.0, null, 20.5],
            "weather_code": [1, 3, null],
            "precipitation_probability": [10, null, null]
          },
          "minutely_15": {
            "time": ["{{t1}}", "{{t2}}"],
            "precipitation": [null, 0.4],
            "weather_code": [null, 61]
          },
          "daily": {
            "time": ["2026-11-22", "2026-11-23", "2026-11-24"],
            "temperature_2m_max": [21.0, null, 22.0],
            "temperature_2m_min": [12.0, 13.0, 14.0],
            "weather_code": [1, 3, null],
            "precipitation_probability_max": [20, 50, null],
            "uv_index_max": [7.4, null, null]
          }
        }
        """;

        var info = OpenMeteoForecastParser.Parse(json, "Tokyo", 35.68, 139.76, now);

        Assert.NotNull(info);
        Assert.Equal(18.5f, info!.Temperature);
        Assert.Equal(3.2f, info.WindSpeed);
        Assert.Equal((6, 7), (info.Uv, info.UvMaxToday));
        Assert.Equal("UV 6 High", info.UvText);
        Assert.Equal("", info.AirText);

        // Hourly entry 2 has null temperature_2m and is skipped; entry 3 has null weather_code/rain_prob and defaults safely.
        Assert.Equal(2, info.HourlyList.Count);
        Assert.Equal(19.0f, info.HourlyList[0].Temp);
        Assert.Equal(10, info.HourlyList[0].RainProbability);
        Assert.Equal(20.5f, info.HourlyList[1].Temp);
        Assert.Equal(0, info.HourlyList[1].RainProbability);

        // Daily entry 2 has null temperature_2m_max and is skipped; entry 3 has null code/rain_prob and defaults safely.
        Assert.Equal(2, info.DailyList.Count);
        Assert.Equal("Today", info.DailyList[0].DayName);
        Assert.Equal(20, info.DailyList[0].RainProbability);
        Assert.Equal("Tue", info.DailyList[1].DayName);
        Assert.Equal(0, info.DailyList[1].RainProbability);

        Assert.Equal(2, info.Next15.Count);
        Assert.Equal(0.4, info.Next15[1].Millimetres);
    }

    [Fact]
    public void ParseOpenMeteoForecast_ReadsSecondaryMetricsAndPressureTrend()
    {
        var now = new DateTime(2026, 11, 22, 12, 0, 0, DateTimeKind.Local);
        var cityNow = new DateTimeOffset(now).ToOffset(TimeSpan.FromSeconds(32400));
        string tMinus3 = cityNow.AddHours(-3).ToString("yyyy-MM-ddTHH:00", System.Globalization.CultureInfo.InvariantCulture);
        string t0 = cityNow.ToString("yyyy-MM-ddTHH:00", System.Globalization.CultureInfo.InvariantCulture);
        string sunrise = "2026-11-22T06:25";
        string sunset = "2026-11-22T16:42";

        string json = $$"""
        {
          "utc_offset_seconds": 32400,
          "current": {
            "temperature_2m": 14.2,
            "apparent_temperature": 11.8,
            "relative_humidity_2m": 53,
            "surface_pressure": 1011.2,
            "wind_speed_10m": 8.1,
            "wind_gusts_10m": 12.4,
            "wind_direction_10m": 270,
            "weather_code": 1,
            "uv_index": 3.0
          },
          "hourly": {
            "time": ["{{tMinus3}}", "{{t0}}"],
            "temperature_2m": [13.0, 14.2],
            "weather_code": [1, 1],
            "surface_pressure": [1014.0, 1011.2]
          },
          "daily": {
            "time": ["2026-11-22"],
            "temperature_2m_max": [16.0],
            "temperature_2m_min": [8.0],
            "weather_code": [1],
            "sunrise": ["{{sunrise}}"],
            "sunset": ["{{sunset}}"]
          }
        }
        """;

        var info = OpenMeteoForecastParser.Parse(json, "Hamamatsu", 34.71, 137.73, now);

        Assert.NotNull(info);
        Assert.Equal(11.8, info!.FeelsLike);
        Assert.Equal(53, info.Humidity);
        Assert.Equal(1011.2, info.PressureHpa);
        Assert.Equal(MochiDock.Core.PressureTrend.Falling, info.PressureTrend);
        Assert.Equal("12°", info.FeelsLikeText);
        Assert.Equal("53%", info.HumidityText);
        Assert.Equal("1011 hPa ↓", info.PressureText);
        Assert.Contains("Falling", info.PressureToolTip);
        Assert.NotNull(info.Sunrise);
        Assert.NotNull(info.Sunset);
        Assert.True(info.HasDetailMetrics);
        Assert.Contains("Feels 12°", info.PrivacyDetailsText);
        Assert.Contains("Humidity 53%", info.PrivacyDetailsText);
        Assert.Contains("1011 hPa ↓", info.PrivacyDetailsText);
    }

    [Fact]
    public void WeatherMetrics_PressureTrendAndFormatting()
    {
        Assert.Equal(MochiDock.Core.PressureTrend.Rising, MochiDock.Core.WeatherMetrics.PressureTrendFrom(1016.0, 1014.0));
        Assert.Equal(MochiDock.Core.PressureTrend.Falling, MochiDock.Core.WeatherMetrics.PressureTrendFrom(1010.0, 1012.0));
        Assert.Equal(MochiDock.Core.PressureTrend.Steady, MochiDock.Core.WeatherMetrics.PressureTrendFrom(1012.5, 1012.0));
        Assert.Equal(MochiDock.Core.PressureTrend.Steady, MochiDock.Core.WeatherMetrics.PressureTrendFrom(null, 1012.0));
        Assert.Equal("↑", MochiDock.Core.WeatherMetrics.TrendArrow(MochiDock.Core.PressureTrend.Rising));
        Assert.Equal("↓", MochiDock.Core.WeatherMetrics.TrendArrow(MochiDock.Core.PressureTrend.Falling));
        Assert.Equal("→", MochiDock.Core.WeatherMetrics.TrendArrow(MochiDock.Core.PressureTrend.Steady));
        Assert.Equal("Rising", MochiDock.Core.WeatherMetrics.TrendName(MochiDock.Core.PressureTrend.Rising));
        Assert.Equal("Falling", MochiDock.Core.WeatherMetrics.TrendName(MochiDock.Core.PressureTrend.Falling));
        Assert.Equal("Steady", MochiDock.Core.WeatherMetrics.TrendName(MochiDock.Core.PressureTrend.Steady));
        Assert.Equal("—", MochiDock.Core.WeatherMetrics.FormatFeelsLike(null));
        Assert.Equal("—", MochiDock.Core.WeatherMetrics.FormatHumidity(null));
        Assert.Equal("—", MochiDock.Core.WeatherMetrics.FormatPressure(null, MochiDock.Core.PressureTrend.Steady));
        Assert.Equal("Surface pressure", MochiDock.Core.WeatherMetrics.FormatPressureToolTip(null, MochiDock.Core.PressureTrend.Steady));
        Assert.Equal("—", MochiDock.Core.WeatherMetrics.FormatSunTimes(null, null));
        Assert.Equal("↑ 06:30", MochiDock.Core.WeatherMetrics.FormatSunTimes(new DateTime(2026, 1, 1, 6, 30, 0), null));
        Assert.Equal("↓ 17:15", MochiDock.Core.WeatherMetrics.FormatSunTimes(null, new DateTime(2026, 1, 1, 17, 15, 0)));

        Assert.Equal("", MochiDock.Core.WeatherMetrics.FeelsLikeLabel(null));
        Assert.Equal("Cold", MochiDock.Core.WeatherMetrics.FeelsLikeLabel(2));
        Assert.Equal("Cool", MochiDock.Core.WeatherMetrics.FeelsLikeLabel(12));
        Assert.Equal("Mild", MochiDock.Core.WeatherMetrics.FeelsLikeLabel(22));
        Assert.Equal("Warm", MochiDock.Core.WeatherMetrics.FeelsLikeLabel(30));
        Assert.Equal(0.0, MochiDock.Core.WeatherMetrics.FeelsLikeProgress(null));
        Assert.Equal(0.5, MochiDock.Core.WeatherMetrics.FeelsLikeProgress(15), 2);

        Assert.Equal("", MochiDock.Core.WeatherMetrics.HumidityLabel(null));
        Assert.Equal("Dry", MochiDock.Core.WeatherMetrics.HumidityLabel(20));
        Assert.Equal("Comfortable", MochiDock.Core.WeatherMetrics.HumidityLabel(50));
        Assert.Equal("Humid", MochiDock.Core.WeatherMetrics.HumidityLabel(80));
        Assert.Equal(0.53, MochiDock.Core.WeatherMetrics.HumidityProgress(53), 2);
        Assert.Equal(0.5, MochiDock.Core.WeatherMetrics.PressureProgress(1010), 2);

        Assert.Equal("", MochiDock.Core.WeatherMetrics.CardinalShort(null));
        Assert.Equal("N", MochiDock.Core.WeatherMetrics.CardinalShort(0));
        Assert.Equal("W", MochiDock.Core.WeatherMetrics.CardinalShort(270));
        Assert.Equal("NW", MochiDock.Core.WeatherMetrics.CardinalShort(315));

        var rise = new DateTime(2026, 11, 22, 6, 0, 0);
        var set = new DateTime(2026, 11, 22, 18, 0, 0);
        Assert.Equal((false, 0.0), MochiDock.Core.WeatherMetrics.SunArcProgress(null, set, rise));
        Assert.Equal((false, 0.0), MochiDock.Core.WeatherMetrics.SunArcProgress(rise, set, rise.AddHours(-1)));
        Assert.Equal((true, 0.5), MochiDock.Core.WeatherMetrics.SunArcProgress(rise, set, rise.AddHours(6)));
        Assert.Equal((false, 1.0), MochiDock.Core.WeatherMetrics.SunArcProgress(rise, set, set.AddHours(1)));
    }
}
