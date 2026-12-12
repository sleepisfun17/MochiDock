using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// Rows of the Settings Health page and its diagnostics report. Reads the current state of each service; it starts, checks or
/// changes nothing. Call on the UI thread.
/// </summary>
public partial class MainViewModel
{
    public IReadOnlyList<HealthItem> IntegrationHealthItems()
    {
        var calendar = CalendarFeed;
        var calendarState = calendar?.State switch
        {
            CalendarFeedState.Loading => CalendarHealthInput.Loading,
            CalendarFeedState.Updated => CalendarHealthInput.Updated,
            CalendarFeedState.Offline => CalendarHealthInput.Offline,
            CalendarFeedState.Invalid => CalendarHealthInput.Invalid,
            _ => CalendarHealthInput.NotConnected,
        };
        var options = CurrentAutoQuietOptions;
        return
        [
            IntegrationHealth.WhatsApp(_gowaService.Enabled, _gowaService.IsHealthy, _gowaService.ConnectedDeviceName, _gowaService.ConnectionProblem),
            IntegrationHealth.Email(_mailService.IsAvailable, _settings.ImapAccounts.Count,
                (_mailService as CompositeMailService)?.Find<OutlookMailService>()?.Problem),
            IntegrationHealth.NotificationAccess(NotificationAccessAllowed),
            IntegrationHealth.Calendar(calendar?.Feeds.Count ?? 0, calendarState, calendar?.Message),
            IntegrationHealth.Weather(WeatherInfo != null, _settings.WeatherCity),
            IntegrationHealth.CpuTemperature(HardwareStats?.IsCpuTempMeasured == true),
            IntegrationHealth.AutoQuiet(options.DuringMeetings || options.DuringFocus || options.DuringFullScreen, AutoQuietReason),
        ];
    }

    /// <summary>Plain-text report for a bug report. Log lines are redacted when recorded and the whole report is redacted again here.</summary>
    public string BuildDiagnosticsReport() =>
        IntegrationHealth.DiagnosticsReport(
            UpdateCheckService.CurrentVersion,
            Environment.OSVersion.Version.ToString(),
            DateTimeOffset.Now,
            IntegrationHealthItems(),
            AppLog.Recent().Select(e => (e.Time, e.Level, e.Area, e.Message)),
            AppLog.Redact);
}
