using System;
using System.Windows.Threading;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private readonly MochiDock.Core.HardwareAlertPolicy _hardwareAlerts = new();
    private readonly DispatcherTimer _hardwareNoticeTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private DateTimeOffset _hardwareNoticeUntil;
    private string _hardwareNoticeText = "";
    // What the notice slot shows (its click target and tooltip), and the Stats module a sustained-heat notice is about.
    private CapsuleNoticeKind _noticeKind;
    private string? _noticeModule;
    private bool _hardwarePresentationSuppressed;
    private string? _lastCompanionNoticeSpeech;

    /// <summary>Puts a notice in the capsule's notice slot for <paramref name="seconds"/>, replacing whatever it showed. The caller raises the change.</summary>
    private void ShowCapsuleNotice(CapsuleNoticeKind kind, string text, int seconds = 8, string? module = null, MochiDock.Core.AgendaReminder? meeting = null)
    {
        _noticeKind = kind;
        _noticeModule = module;
        _noticeMeeting = meeting?.Occurrence is null ? null : meeting;
        HasMeetingReminderJoinLink = CurrentMeetingReminderLink() is not null;
        _noticeTask = meeting is { TaskId.Length: > 0 } ? meeting : null;
        _hardwareNoticeText = text;
        _hardwareNoticeUntil = DateTimeOffset.UtcNow.AddSeconds(seconds);
        StartHardwareNoticeTimer(seconds);
    }

    private void ClearCapsuleNotice()
    {
        _hardwareNoticeUntil = default;
        _noticeKind = CapsuleNoticeKind.None;
        _noticeModule = null;
        _noticeMeeting = null;
        _noticeTask = null;
        HasMeetingReminderJoinLink = false;
    }

    public void SetHardwarePresentationSuppressed(bool suppressed)
    {
        _hardwarePresentationSuppressed = suppressed;
        if (suppressed)
        {
            _hardwareNoticeUntil = default;
            NotifyHardwareNotice();
        }
    }

    public bool IsHardwareNoticeVisible =>
        !_hardwarePresentationSuppressed &&
        (EnableHardwareAlerts || !CapsuleNoticePolicy.NeedsHardwareAlerts(_noticeKind)) &&
        !_isWorkstationLocked &&
        _displayAwake &&
        !_wasGaming &&
        !IsNotificationInMainPill &&
        !IsPrayerReminderVisible &&
        (CapsuleNoticePolicy.IgnoresHardwareMute(_noticeKind) || ShouldShowNotification("Hardware")) &&
        DateTimeOffset.UtcNow < _hardwareNoticeUntil;

    public string HardwareNoticeText => _hardwareNoticeText;
    public string HardwareNoticeToolTip => CapsuleNoticePolicy.ToolTip(_noticeKind, Updates.CanInstall);

    private void StartHardwareNoticeTimer(int seconds)
    {
        _hardwareNoticeTimer.Stop();
        _hardwareNoticeTimer.Interval = TimeSpan.FromSeconds(seconds);
        _hardwareNoticeTimer.Start();
    }

    private void NotifyHardwareNotice(bool raiseCompanionSpeech = true)
    {
        OnPropertyChanged(nameof(IsHardwareNoticeVisible));
        OnPropertyChanged(nameof(IsMinimalDotActive));
        OnPropertyChanged(nameof(IsCompactTextVisible));
        OnPropertyChanged(nameof(HardwareNoticeText));
        OnPropertyChanged(nameof(HardwareNoticeToolTip));
        OnPropertyChanged(nameof(HasMeetingReminderJoinLink));
        OnPropertyChanged(nameof(HasTaskReminderActions));
        OnPropertyChanged(nameof(CompactCapsuleText));
        OnPropertyChanged(nameof(HasCompactLyricRomaji));
        OnPropertyChanged(nameof(IsAudioWaveformVisible));
        if (raiseCompanionSpeech && IsHardwareNoticeVisible && !string.IsNullOrWhiteSpace(_hardwareNoticeText))
        {
            if (!string.Equals(_hardwareNoticeText, _lastCompanionNoticeSpeech, StringComparison.Ordinal))
            {
                _lastCompanionNoticeSpeech = _hardwareNoticeText;
                RaiseCompanionSpeech(_hardwareNoticeText, 6000);
            }
        }
        else if (!IsHardwareNoticeVisible || string.IsNullOrWhiteSpace(_hardwareNoticeText))
        {
            _lastCompanionNoticeSpeech = null;
        }
    }

    public void ShowFirstRunCapsuleNotice()
    {
        if (!IsFirstRunWelcomeVisible || IsNotificationInMainPill || IsPrayerArrivalVisible || IsPrayerReminderVisible || IsHardwareNoticeVisible) return;
        ShowCapsuleNotice(CapsuleNoticeKind.Welcome, "Welcome to MochiDock · Hover to explore", 12);
        NotifyHardwareNotice();
    }

    public void UpdateDownloadNotice(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        ShowCapsuleNotice(CapsuleNoticeKind.Download, text, seconds: 300);   // progress: replaced by the next update or the result
        NotifyHardwareNotice(raiseCompanionSpeech: false);
    }

    public void CompleteDownloadNotice(bool succeeded, string? detail = null)
    {
        ShowCapsuleNotice(CapsuleNoticeKind.Download, succeeded
            ? (string.IsNullOrWhiteSpace(detail) ? "Download complete · Click to view" : detail)
            : "Download failed · Click for details");
        NotifyHardwareNotice(raiseCompanionSpeech: true);
        if (succeeded && EnableSounds) SoundService.PlayNotificationSound();
    }

    /// <summary>A click on the capsule notice: ends it and opens what it was about.</summary>
    public void OpenHardwareNotice()
    {
        var kind = _noticeKind;
        var module = _noticeModule;
        ClearCapsuleNotice();
        NotifyHardwareNotice();
        switch (kind)
        {
            case CapsuleNoticeKind.SustainedHeat when module != null: StatsChartSpan = "24h"; SelectSystemModule(module); ShowHardware(false); break;
            case CapsuleNoticeKind.Welcome: PrepareHoverExpand(); IsExpanded = true; break;
            case CapsuleNoticeKind.Download: ShowDownloads(false); break;
            case CapsuleNoticeKind.WeekReview: ShowWeek(false); break;
            case CapsuleNoticeKind.Update: ShowSettings(false); if (Updates.CanInstall) _ = Updates.InstallAsync(); break;
            case CapsuleNoticeKind.Agenda: AcknowledgeShownReminders(); ShowToday(false); break;
            case CapsuleNoticeKind.Weather: ShowWeather(false); break;
            case CapsuleNoticeKind.Fasting: ShowPrayer(false); break;
            case CapsuleNoticeKind.AiUsage: ShowAiUsage(false); break;
            case CapsuleNoticeKind.DeviceBattery: SelectSystemModule("Battery"); ShowHardware(false); break;
            case CapsuleNoticeKind.Network: SelectSystemModule("Network"); ShowHardware(false); break;
            case CapsuleNoticeKind.Timer: ShowPomodoro(false); break;
            case CapsuleNoticeKind.FxRate: OpenCard(IslandCardType.FxRates, false); break;
            case CapsuleNoticeKind.LowDisk: SelectSystemModule("Drives"); ShowHardware(false); break;
            case CapsuleNoticeKind.PhoneText: ShowFileShelf(false); break;
            case CapsuleNoticeKind.Habit: OpenCard(IslandCardType.Countdowns, false); break;
            default: ShowHardware(false); break;   // hardware alerts and the PUBG result
        }
    }

    private void CheckHardwareAlerts()
    {
        var now = DateTimeOffset.UtcNow;
        bool wasVisible = IsHardwareNoticeVisible;
        string wasText = _hardwareNoticeText;
        if (!EnableHardwareAlerts || _isWorkstationLocked || !_displayAwake)
        {
            if (CapsuleNoticePolicy.IsHardwareAlert(_noticeKind) || _isWorkstationLocked || !_displayAwake) ClearCapsuleNotice();
            _hardwareAlerts.ResetContinuity();
            if (IsHardwareNoticeVisible != wasVisible || !string.Equals(_hardwareNoticeText, wasText, StringComparison.Ordinal)) NotifyHardwareNotice();
            return;
        }
        var s = HardwareStats;
        double cpuHot = MochiDock.Core.SettingsValidation.ClampTempColorThreshold(_settings.CpuTempHotThreshold, MochiDock.Core.SettingsValidation.DefaultCpuTempHot);
        double gpuHot = MochiDock.Core.SettingsValidation.ClampTempColorThreshold(_settings.GpuTempHotThreshold, MochiDock.Core.SettingsValidation.DefaultGpuTempHot);
        foreach (var metric in new[] { ("CPU usage", s.CpuUsageReading, _settings.CpuAlertThreshold, "%"), ("GPU usage", s.GpuUsageReading, _settings.GpuAlertThreshold, "%"), ("CPU temperature", s.CpuTemperatureReading, cpuHot, "°C"), ("GPU temperature", s.GpuTemperatureReading, gpuHot, "°C") })
        {
            if (!_hardwareAlerts.Evaluate(metric.Item1, metric.Item2, metric.Item3, now)) continue;
            if (_hardwarePresentationSuppressed || _wasGaming || IsNotificationInMainPill || IsPrayerReminderVisible || !ShouldShowNotification("Hardware")) continue;
            ShowCapsuleNotice(CapsuleNoticeKind.HardwareAlert, $"{metric.Item1} {metric.Item2!.Value:0}{metric.Item4}");
        }
        if (_hardwarePresentationSuppressed || IsNotificationInMainPill || IsPrayerReminderVisible || (!CapsuleNoticePolicy.IgnoresHardwareMute(_noticeKind) && !ShouldShowNotification("Hardware"))) _hardwareNoticeUntil = default;
        if (IsHardwareNoticeVisible != wasVisible || !string.Equals(_hardwareNoticeText, wasText, StringComparison.Ordinal)) NotifyHardwareNotice();
    }
}
