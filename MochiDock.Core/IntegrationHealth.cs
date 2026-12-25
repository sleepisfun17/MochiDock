using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MochiDock.Core;

/// <summary>How one integration is doing. <see cref="Estimated"/> works but with a lower-quality source (CPU temperature from load).</summary>
public enum HealthState { Ok, Attention, Estimated, Off, Unknown }

/// <summary>One row of the Health page: what it is, how it is doing, a short detail and the settings section that fixes it.</summary>
public sealed record HealthItem(string Name, HealthState State, string Detail, string SectionId);

/// <summary>Calendar feed state as the Health page sees it (the app maps its own feed state onto this).</summary>
public enum CalendarHealthInput { NotConnected, Loading, Updated, Offline, Invalid }

/// <summary>
/// Builds the Health page rows from plain inputs, so every rule is testable without the services. The app reads each service's
/// state, calls these, and shows the rows; nothing here starts, checks or changes an integration.
/// </summary>
public static class IntegrationHealth
{
    public static HealthItem WhatsApp(bool enabled, bool connected, string? deviceName, string? problem)
    {
        if (!enabled) return new("WhatsApp", HealthState.Off, "Turned off.", SettingsSections.WhatsApp);
        if (connected)
            return new("WhatsApp", HealthState.Ok, string.IsNullOrWhiteSpace(deviceName) ? "Connected." : $"Connected: {deviceName.Trim()}.", SettingsSections.WhatsApp);
        return new("WhatsApp", HealthState.Attention,
            string.IsNullOrWhiteSpace(problem) ? "Not connected. Check the GOWA server and link your phone." : $"Not connected ({problem.Trim()}).",
            SettingsSections.WhatsApp);
    }

    /// <summary><paramref name="problem"/> is a mail source that has stopped (the Outlook helper), even if another one works.</summary>
    public static HealthItem Email(bool available, int imapAccounts, string? problem = null)
    {
        if (!string.IsNullOrWhiteSpace(problem)) return new("Email", HealthState.Attention, problem.Trim(), SettingsSections.Email);
        if (available) return new("Email", HealthState.Ok, "Ready.", SettingsSections.Email);
        return imapAccounts > 0
            ? new("Email", HealthState.Attention, "Accounts are set up but no mail source answers. Check the account details.", SettingsSections.Email)
            : new("Email", HealthState.Off, "No mail account, Outlook or Mailspring is watched.", SettingsSections.Email);
    }

    /// <summary><paramref name="accessAllowed"/> is null while Windows has not answered yet.</summary>
    public static HealthItem NotificationAccess(bool? accessAllowed) => accessAllowed switch
    {
        true => new("Notification access", HealthState.Ok, "Discord and other apps can be read.", SettingsSections.OtherApps),
        false => new("Notification access", HealthState.Attention,
            "Windows denies access, so Discord and other apps stay silent. Allow it in Windows Settings > Privacy & security > Notifications. MochiDock connects by itself within a few seconds. Restart it if it does not.", SettingsSections.OtherApps),
        _ => new("Notification access", HealthState.Unknown, "Waiting for Windows to answer.", SettingsSections.OtherApps),
    };

    public static HealthItem Calendar(int feeds, CalendarHealthInput state, string? message)
    {
        if (feeds <= 0) return new("Calendar", HealthState.Off, "No calendar connected.", SettingsSections.Calendar);
        string count = feeds == 1 ? "1 calendar" : $"{feeds} calendars";
        return state switch
        {
            CalendarHealthInput.Updated => new("Calendar", HealthState.Ok, $"{count} up to date.", SettingsSections.Calendar),
            CalendarHealthInput.Loading => new("Calendar", HealthState.Unknown, $"{count} loading.", SettingsSections.Calendar),
            CalendarHealthInput.Offline => new("Calendar", HealthState.Attention, $"{count}: offline, showing the last copy.", SettingsSections.Calendar),
            CalendarHealthInput.Invalid => new("Calendar", HealthState.Attention,
                string.IsNullOrWhiteSpace(message) ? "A calendar link was not accepted." : message.Trim(), SettingsSections.Calendar),
            _ => new("Calendar", HealthState.Off, "No calendar connected.", SettingsSections.Calendar),
        };
    }

    public static HealthItem Weather(bool hasWeather, string? city)
    {
        string place = string.IsNullOrWhiteSpace(city) ? "your city" : city.Trim();
        return hasWeather
            ? new("Weather", HealthState.Ok, $"Forecast for {place}.", SettingsSections.Location)
            : new("Weather", HealthState.Attention, $"No forecast for {place} yet. Check the city name and the connection.", SettingsSections.Location);
    }

    /// <summary>CPU temperature is measured only with a sensor driver; otherwise it is an estimate and display-only.</summary>
    public static HealthItem CpuTemperature(bool measured) => measured
        ? new("CPU temperature", HealthState.Ok, "Measured by the CPU sensor.", SettingsSections.Hardware)
        : new("CPU temperature", HealthState.Estimated, "Estimated from CPU load. The optional PawnIO driver gives a real reading.", SettingsSections.Hardware);

    public static HealthItem AutoQuiet(bool anyOptionOn, HoldReason holding)
    {
        if (!anyOptionOn) return new("Automatic quiet", HealthState.Off, "Turned off.", SettingsSections.Notifications);
        return holding == HoldReason.None
            ? new("Automatic quiet", HealthState.Ok, "Ready. Nothing is held right now.", SettingsSections.Notifications)
            : new("Automatic quiet", HealthState.Ok, $"Holding pop-ups: {HoldLabel(holding)}.", SettingsSections.Notifications);
    }

    private static string HoldLabel(HoldReason reason) => reason switch
    {
        HoldReason.Meeting => "in a meeting",
        HoldReason.Focus => "focus session",
        HoldReason.FullScreen => "full screen or presenting",
        HoldReason.QuietHours => "quiet hours",
        HoldReason.Snooze => "snoozed",
        _ => "no",
    };

    public static string StateLabel(HealthState state) => state switch
    {
        HealthState.Ok => "Working",
        HealthState.Attention => "Needs attention",
        HealthState.Estimated => "Estimated",
        HealthState.Off => "Off",
        _ => "Checking",
    };

    /// <summary>One line over the list: how many rows need attention, or that everything that is on works.</summary>
    public static string Summary(IReadOnlyCollection<HealthItem> items)
    {
        int attention = items.Count(i => i.State == HealthState.Attention);
        if (attention > 0) return attention == 1 ? "1 integration needs attention." : $"{attention} integrations need attention.";
        int on = items.Count(i => i.State != HealthState.Off);
        return on == 0 ? "No integrations are turned on." : "Everything that is turned on is working.";
    }

    /// <summary>
    /// Plain-text report for a bug report: version, Windows version, each row and the recent log lines. Every line passes through
    /// <paramref name="redact"/>, so a secret that slipped into a detail or a log message is masked before it reaches the clipboard.
    /// </summary>
    public static string DiagnosticsReport(string appVersion, string windowsVersion, DateTimeOffset now, IEnumerable<HealthItem> items,
        IEnumerable<(DateTimeOffset Time, string Level, string Area, string Message)> log, Func<string, string> redact)
    {
        var sb = new StringBuilder();
        void Line(string text) => sb.Append(redact(text)).Append("\r\n");

        Line($"MochiDock {appVersion}");
        Line($"Windows {windowsVersion}");
        Line($"Report time {now:yyyy-MM-dd HH:mm zzz}");
        Line("");
        Line("Integrations");
        foreach (var item in items)
            Line($"- {item.Name}: {StateLabel(item.State)}. {item.Detail}");
        Line("");
        var entries = log.ToList();
        Line(entries.Count == 0 ? "Recent log: empty" : "Recent log");
        foreach (var e in entries)
            Line($"{e.Time:yyyy-MM-dd HH:mm:ss} {e.Level} [{e.Area}] {e.Message}");
        return sb.ToString();
    }
}
