using MochiDock.Core;

public class FxFreshnessTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T13:06:00Z");

    [Fact] public void SlowSourceWithAFreshFetchIsNotStaleAndShowsTheRateTime()
    {
        var age = FxFreshness.Judge(Now.AddHours(-3), Now.AddMinutes(-1), Now, "Yahoo Finance");
        Assert.False(age.Stale);
        Assert.True(age.ShowRateTime);
    }

    [Theory]
    [InlineData(35, false)]
    [InlineData(36, true)]
    public void StaleDependsOnTheFetchAge(int minutes, bool stale) =>
        Assert.Equal(stale, FxFreshness.Judge(Now.AddMinutes(-minutes), Now.AddMinutes(-minutes), Now, "Yahoo Finance").Stale);

    [Theory]
    [InlineData("Yahoo Finance", 120, false)]
    [InlineData("Yahoo Finance", 121, true)]
    [InlineData("ExchangeRate-API", 2880, false)]
    [InlineData("ExchangeRate-API", 2881, true)]
    public void RateTimeAppearsOnceTheSourceIsOld(string provider, int minutes, bool shown) =>
        Assert.Equal(shown, FxFreshness.Judge(Now.AddMinutes(-minutes), Now, Now, provider).ShowRateTime);

    [Fact] public void OlderFallbackNeverReplacesANewerYahooQuote() =>
        Assert.False(FxFreshness.FallbackReplaces(Now.AddHours(-3), "Yahoo Finance", Now.AddHours(-13), "ExchangeRate-API"));

    [Fact] public void NewerFallbackReplacesAnOlderQuote() =>
        Assert.True(FxFreshness.FallbackReplaces(Now.AddDays(-2), "Yahoo Finance", Now.AddHours(-13), "ExchangeRate-API"));

    [Fact] public void EqualSourceTimeOnlyRefreshesTheSameProvider()
    {
        Assert.True(FxFreshness.FallbackReplaces(Now, "Fawaz", Now, "Fawaz"));
        Assert.False(FxFreshness.FallbackReplaces(Now, "Yahoo Finance", Now, "Fawaz"));
    }

    [Fact] public void TimesAreLocalWithUtcAlongside()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test+7", TimeSpan.FromHours(7), "test", "test");
        Assert.Equal("2026-12-07 17:05 (local, UTC+07:00) · 10:05 UTC",
            FxFreshness.LocalAndUtc(DateTimeOffset.Parse("2026-12-07T10:05:00Z"), zone));
        Assert.Equal("2026-12-08 03:00 (local, UTC+07:00) · 2026-12-07 20:00 UTC",
            FxFreshness.LocalAndUtc(DateTimeOffset.Parse("2026-12-07T20:00:00Z"), zone));
        Assert.Equal("17:05", FxFreshness.ShortTime(DateTimeOffset.Parse("2026-12-07T10:05:00Z"), zone, false));
    }

    [Fact] public void RepeatedFailuresAreLoggedOncePerCooldownOrWhenTheyChange()
    {
        var throttle = new FxLogThrottle();
        Assert.True(throttle.ShouldLog("USD/IDR", "HTTP 429", Now));
        Assert.False(throttle.ShouldLog("USD/IDR", "HTTP 429", Now.AddMinutes(30)));
        Assert.True(throttle.ShouldLog("USD/IDR", "timeout", Now.AddMinutes(31)));
        Assert.True(throttle.ShouldLog("USD/IDR", "timeout", Now.AddMinutes(91)));
        throttle.Clear("USD/IDR");
        Assert.True(throttle.ShouldLog("USD/IDR", "timeout", Now.AddMinutes(92)));
    }
}
