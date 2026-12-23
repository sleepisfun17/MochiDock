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
    // The two lines, the color, the progress (0 to 1) of a running job, and the AI tool whose logo replaces the icon.
    private string _noticeTitle = "";
    private string _noticeDetail = "";
    private NoticeTone _noticeTone;
    private double? _noticeProgress;
    private string _noticeProviderId = "";
    private string _noticeToolTip = "";
    private string? _noticeModule;
    private bool _hardwarePresentationSuppressed;
    private string? _lastCompanionNoticeSpeech;

    /// <summary>Puts a notice in the capsule's notice slot for <paramref name="seconds"/>, replacing whatever it showed. The caller raises the change.</summary>
    private void ShowCapsuleNotice(CapsuleNoticeKind kind, string text, int seconds = 8, string? module = null, MochiDock.Core.AgendaReminder? meeting = null)
    {
        _noticeKind = kind;
        _noticeModule = module;
        (_noticeTitle, _noticeDetail) = CapsuleNoticePolicy.Lines(text);
        _noticeTone = CapsuleNoticePolicy.Tone(kind);
        _noticeProgress = null;
        _noticeProviderId = "";
        _noticeToolTip = "";
        _agentNews = [];
        _noticeMeeting = meeting?.Occurrence is null ? null : meeting;
        HasMeetingReminderJoinLink = CurrentMeetingReminderLink() is not null;
        _noticeTask = meeting is { TaskId.Length: > 0 } ? meeting : null;
        _hardwareNoticeText = text;
        _hardwareNoticeUntil = DateTimeOffset.UtcNow.AddSeconds(seconds);
        StartHardwareNoticeTimer(seconds);
    }

    /// <summary>The same, with the two lines given apart, and a tone, a progress or an AI tool's logo when the kind's own look does not fit.</summary>
    private void ShowTwoLineNotice(CapsuleNoticeKind kind, string title, string detail, int seconds = 8, NoticeTone? tone = null, double? progress = null, string provider = "", string? module = null)
    {
        ShowCapsuleNotice(kind, CapsuleNoticePolicy.OneLine(title, detail), seconds, module);
        _noticeTitle = title;
        _noticeDetail = detail;
        if (tone is { } chosen) _noticeTone = chosen;
        _noticeProgress = progress;
        _noticeProviderId = provider;
    }

    private void ClearCapsuleNotice()
    {
        _agentNews = [];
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
    public string HardwareNoticeToolTip => string.IsNullOrEmpty(_noticeToolTip)
        ? CapsuleNoticePolicy.ToolTip(_noticeKind, Updates.CanInstall)
        : _noticeToolTip + "\n" + CapsuleNoticePolicy.ToolTip(_noticeKind, Updates.CanInstall);
    public string HardwareNoticeTitle => _noticeTitle;
    public string HardwareNoticeDetail => _noticeDetail;
    public NoticeTone HardwareNoticeTone => _noticeTone;
    public CapsuleNoticeKind HardwareNoticeKind => _noticeKind;
    public string HardwareNoticeProviderId => _noticeProviderId;
    public bool HasHardwareNoticeProgress => _noticeProgress is not null;
    public double HardwareNoticeProgress => _noticeProgress ?? 0;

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
        OnPropertyChanged(nameof(HardwareNoticeTitle));
        OnPropertyChanged(nameof(HardwareNoticeDetail));
        OnPropertyChanged(nameof(HardwareNoticeTone));
        OnPropertyChanged(nameof(HardwareNoticeKind));
        OnPropertyChanged(nameof(HardwareNoticeProviderId));
        OnPropertyChanged(nameof(HasHardwareNoticeProgress));
        OnPropertyChanged(nameof(HardwareNoticeProgress));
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

    /// <param name="progress">0 to 1, or null while it is not known.</param>
    public void UpdateDownloadNotice(string text, string detail = "", double? progress = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        ShowTwoLineNotice(CapsuleNoticeKind.Download, text, detail, seconds: 300, progress: progress);   // replaced by the next update or the result
        NotifyHardwareNotice(raiseCompanionSpeech: false);
    }

    public void CompleteDownloadNotice(bool succeeded, string? detail = null)
    {
        ShowCapsuleNotice(CapsuleNoticeKind.Download, succeeded
            ? (string.IsNullOrWhiteSpace(detail) ? "Download complete · Click to view" : detail)
            : "Download failed · Click for details");
        _noticeTone = succeeded ? NoticeTone.Good : NoticeTone.Problem;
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
            ShowTwoLineNotice(CapsuleNoticeKind.HardwareAlert, $"{metric.Item1} {metric.Item2!.Value:0}{metric.Item4}", $"Your limit is {metric.Item3:0}{metric.Item4}");
        }
        if (_hardwarePresentationSuppressed || IsNotificationInMainPill || IsPrayerReminderVisible || (!CapsuleNoticePolicy.IgnoresHardwareMute(_noticeKind) && !ShouldShowNotification("Hardware"))) _hardwareNoticeUntil = default;
        if (IsHardwareNoticeVisible != wasVisible || !string.Equals(_hardwareNoticeText, wasText, StringComparison.Ordinal)) NotifyHardwareNotice();
    }
}
