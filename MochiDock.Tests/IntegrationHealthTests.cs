using MochiDock.Core;

namespace MochiDock.Tests;

public class IntegrationHealthTests
{
    [Fact]
    public void WhatsAppStates()
    {
        Assert.Equal(HealthState.Off, IntegrationHealth.WhatsApp(false, true, "Phone", null).State);
        var ok = IntegrationHealth.WhatsApp(true, true, " Pixel ", null);
        Assert.Equal(HealthState.Ok, ok.State);
        Assert.Equal("Connected: Pixel.", ok.Detail);
        var bad = IntegrationHealth.WhatsApp(true, false, null, "port in use");
        Assert.Equal(HealthState.Attention, bad.State);
        Assert.Contains("port in use", bad.Detail);
        Assert.Equal(SettingsSections.WhatsApp, bad.SectionId);
    }

    [Fact]
    public void EmailNeedsAttentionOnlyWhenAccountsAreSetUp()
    {
        Assert.Equal(HealthState.Ok, IntegrationHealth.Email(true, 0).State);
        Assert.Equal(HealthState.Off, IntegrationHealth.Email(false, 0).State);
        Assert.Equal(HealthState.Attention, IntegrationHealth.Email(false, 2).State);
    }

    [Theory]
    [InlineData(true, HealthState.Ok)]
    [InlineData(false, HealthState.Attention)]
    [InlineData(null, HealthState.Unknown)]
    public void NotificationAccess(bool? allowed, HealthState expected) =>
        Assert.Equal(expected, IntegrationHealth.NotificationAccess(allowed).State);

    [Theory]
    [InlineData(0, CalendarHealthInput.Updated, HealthState.Off)]
    [InlineData(1, CalendarHealthInput.Updated, HealthState.Ok)]
    [InlineData(2, CalendarHealthInput.Loading, HealthState.Unknown)]
    [InlineData(1, CalendarHealthInput.Offline, HealthState.Attention)]
    [InlineData(1, CalendarHealthInput.Invalid, HealthState.Attention)]
    public void CalendarStates(int feeds, CalendarHealthInput state, HealthState expected) =>
        Assert.Equal(expected, IntegrationHealth.Calendar(feeds, state, null).State);

    [Fact]
    public void CalendarInvalidShowsTheFeedMessage() =>
        Assert.Equal("Link expired", IntegrationHealth.Calendar(1, CalendarHealthInput.Invalid, " Link expired ").Detail);

    [Fact]
    public void CpuTemperatureWithoutSensorIsAnEstimate()
    {
        Assert.Equal(HealthState.Ok, IntegrationHealth.CpuTemperature(true).State);
        var estimate = IntegrationHealth.CpuTemperature(false);
        Assert.Equal(HealthState.Estimated, estimate.State);
        Assert.Equal(SettingsSections.Hardware, estimate.SectionId);
    }

    [Fact]
    public void AutoQuietShowsWhatIsHeld()
    {
        Assert.Equal(HealthState.Off, IntegrationHealth.AutoQuiet(false, HoldReason.Meeting).State);
        Assert.Contains("Nothing is held", IntegrationHealth.AutoQuiet(true, HoldReason.None).Detail);
        Assert.Contains("in a meeting", IntegrationHealth.AutoQuiet(true, HoldReason.Meeting).Detail);
    }

    [Fact]
    public void SummaryCountsAttention()
    {
        var off = IntegrationHealth.Email(false, 0);
        var ok = IntegrationHealth.Email(true, 0);
        var bad = IntegrationHealth.Weather(false, "Tokyo");
        Assert.Equal("No integrations are turned on.", IntegrationHealth.Summary([off]));
        Assert.Equal("Everything that is turned on is working.", IntegrationHealth.Summary([off, ok, IntegrationHealth.CpuTemperature(false)]));
        Assert.Equal("1 integration needs attention.", IntegrationHealth.Summary([ok, bad]));
        Assert.Equal("2 integrations need attention.", IntegrationHealth.Summary([bad, bad]));
    }

    [Fact]
    public void EverySectionIdExists()
    {
        HealthItem[] all =
        [
            IntegrationHealth.WhatsApp(true, true, null, null), IntegrationHealth.Email(true, 0), IntegrationHealth.NotificationAccess(true),
            IntegrationHealth.Calendar(1, CalendarHealthInput.Updated, null), IntegrationHealth.Weather(true, null),
            IntegrationHealth.CpuTemperature(true), IntegrationHealth.AutoQuiet(true, HoldReason.None),
        ];
        Assert.All(all, i => Assert.NotNull(SettingsSections.Find(i.SectionId)));
    }

    [Fact]
    public void DiagnosticsReportRedactsEveryLine()
    {
        var now = new DateTimeOffset(2026, 12, 4, 9, 30, 0, TimeSpan.Zero);
        string report = IntegrationHealth.DiagnosticsReport("1.2.3", "10.0.26100", now,
            [IntegrationHealth.WhatsApp(true, false, null, "token=SECRET")],
            [(now, "Warn", "Mail", "password=hunter2")],
            s => s.Replace("SECRET", "***").Replace("hunter2", "***"));

        Assert.StartsWith("MochiDock 1.2.3\r\n", report);
        Assert.Contains("Windows 10.0.26100", report);
        Assert.Contains("- WhatsApp: Needs attention.", report);
        Assert.Contains("Warn [Mail] password=***", report);
        Assert.DoesNotContain("SECRET", report);
        Assert.DoesNotContain("hunter2", report);
    }

    [Fact]
    public void DiagnosticsReportSaysWhenTheLogIsEmpty()
    {
        string report = IntegrationHealth.DiagnosticsReport("1", "10", DateTimeOffset.Now, [], [], s => s);
        Assert.Contains("Recent log: empty", report);
    }

    [Theory]
    [InlineData("integrations")]
    [InlineData("diagnostics")]
    [InlineData("health")]
    public void HealthDeepLinks(string target) => Assert.Equal(SettingsSections.Health, SettingsSections.Resolve(target));
}
