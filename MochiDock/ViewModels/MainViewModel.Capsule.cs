using MochiDock.Models;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>
/// What the capsule shows: its text and icon, the games chip, the change notifications for the capsule state, and the header badge.
/// </summary>
public partial class MainViewModel
{
    public string GamesChipText => MochiDock.Core.GamesChipStatus.Format(_hardwareStats.ActiveGameName, _hardwareStats.ActiveGameTitle, _hardwareStats.CurrentFps, IsStatsPinnedToCapsule).Text;
    public string GamesChipToolTip => MochiDock.Core.GamesChipStatus.Format(_hardwareStats.ActiveGameName, _hardwareStats.ActiveGameTitle, _hardwareStats.CurrentFps, IsStatsPinnedToCapsule).ToolTip;

    public void RaiseCapsuleStateChanged()
    {
        OnPropertyChanged(nameof(CompactLineSeconds));
        OnPropertyChanged(nameof(HasActiveWhatsApp));
        OnPropertyChanged(nameof(HasActiveDiscord));
        OnPropertyChanged(nameof(HasActiveApps));
        OnPropertyChanged(nameof(HasActiveEmail));
        OnPropertyChanged(nameof(HasActiveMedia));
        OnPropertyChanged(nameof(CanRetryLyrics));
        OnPropertyChanged(nameof(NotificationCount));
        OnPropertyChanged(nameof(IsNotificationInMainPill));
        OnPropertyChanged(nameof(HasSingleNotification));
        OnPropertyChanged(nameof(HasCompanionBubble));
        OnPropertyChanged(nameof(HasMultipleActivities));
        OnPropertyChanged(nameof(IsMinimalDotActive));
        OnPropertyChanged(nameof(IsCompactTextVisible));
        OnPropertyChanged(nameof(IsRestingClockPill));
        OnPropertyChanged(nameof(CompactCapsuleText));
        OnPropertyChanged(nameof(CompactCapsuleIconType));
        OnPropertyChanged(nameof(CompanionBubbleType));
        OnPropertyChanged(nameof(CompanionBubbleBadge));
        OnPropertyChanged(nameof(CompanionBubbleColor));
        OnPropertyChanged(nameof(CompanionExtraCountText));
        OnPropertyChanged(nameof(HasCompanionExtraCount));
        OnPropertyChanged(nameof(RotationPositionText));
        OnPropertyChanged(nameof(ShowRotationPosition));
        OnPropertyChanged(nameof(IsNotificationTakeover));
        OnPropertyChanged(nameof(IsCompactMarqueeEnabled));
        OnPropertyChanged(nameof(IsWeatherInMainPill));
        OnPropertyChanged(nameof(IsWeatherInGamingReadout));
        OnPropertyChanged(nameof(WeatherPillText));
        OnPropertyChanged(nameof(IsPomodoroInMainPill));
        OnPropertyChanged(nameof(IsMicMutedIconVisible));
        OnPropertyChanged(nameof(PomodoroPillText));
        OnPropertyChanged(nameof(IsBothPomodoroAndWeatherInMainPill));
        NotifyPrayerPresentation();
    }

    public bool IsMinimalDotActive => MochiDock.Core.DockVisibilityPolicy.ShouldUseMinimalDot(
        MochiDock.Core.DockVisibilityPolicy.Parse(_settings?.DockVisibilityMode),
        IsNotificationInMainPill || IsPrayerArrivalVisible || IsPrayerReminderVisible || IsHardwareNoticeVisible || IsStatsShownInCapsule);

    public bool IsCompactTextVisible => !IsMinimalDotActive;

    public string CompactCapsuleIconType
    {
        get
        {
            if (_wasGaming) return "Gaming";
            if (_isStatsPinnedToCapsule) return _hardwareStats.IsGamingMode ? "Gaming" : "Desktop";

            if (IsNotificationInMainPill && CurrentRotationItem.HasValue)
            {
                return CurrentRotationItem.Value switch
                {
                    IslandCardType.WhatsApp => "WhatsApp",
                    IslandCardType.Discord => "Discord",
                    IslandCardType.Apps => "Apps",
                    IslandCardType.Email => "Email",
                    _ => ""
                };
            }

            if (HasActiveMedia) return "Media";
            if (IsMeetingInMainPill) return "Meeting";
            if (IsPomodoroInMainPill) return "Pomodoro";
            if (IsWeatherInMainPill) return "Weather";
            return "";
        }
    }

    /// <summary>Prefixes the sender on every non-empty line so per-line marquee cycling keeps context.</summary>
    private static string PrefixEachLine(string? sender, string? message)
    {
        var lines = (message ?? "").Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return $"{sender}: ";
        return string.Join("\n", lines.Select(l => $"{sender}: {l}"));
    }

    // The account that received the message is named only while several accounts are linked.
    private string? CapsuleWhatsAppSender()
    {
        var message = WhatsApp.Current;
        if (message == null) return null;
        return HasMultipleWhatsAppAccounts && !string.IsNullOrWhiteSpace(message.AccountName) ? $"{message.Sender} · {message.AccountName}" : message.Sender;
    }

    public string CompactCapsuleText
    {
        get
        {
            if(IsPrayerArrivalVisible)return PrayerArrivalTitle;
            if(IsPrayerReminderVisible)return PrayerReminderText;
            if(IsHardwareNoticeVisible)return HardwareNoticeText;
            if (_wasGaming || (_isStatsPinnedToCapsule && _hardwareStats.IsGamingMode))
            {
                if (GamingCapsuleNotice is { } gamingNotice) return gamingNotice;
                // Compact game readout: [FPS fps | GPU X% · Y° | CPU Z%]
                string pingPart = _settings.ShowPingInGameCapsule && _hardwareStats.NetworkPingMs >= 0 ? $"{_hardwareStats.NetworkPingMs} ms  |  " : "";
                string fpsPart = (_hardwareStats.CurrentFps > 0 ? $"{_hardwareStats.CurrentFps} fps  |  " : "") + pingPart;
                string gpuTempPart = _hardwareStats.GpuTemp > 0 && _hardwareStats.IsGpuTempMeasured ? $" · {_hardwareStats.GpuTemp:0}°" : "";
                string cpuTempPart = _hardwareStats.CpuTemp > 0 && _hardwareStats.IsCpuTempMeasured ? $" · {_hardwareStats.CpuTemp:0}°" : "";
                return $"{fpsPart}GPU {_hardwareStats.GpuUsage:0}%{gpuTempPart}  |  CPU {_hardwareStats.CpuUsage:0}%{cpuTempPart}";
            }

            if (_isStatsPinnedToCapsule)
            {
                return $"CPU {_hardwareStats.CpuUsage:0}% · RAM {_hardwareStats.UsedRamGb:0.#} / {_hardwareStats.TotalRamGb:0} GB";
            }

            if (IsNotificationInMainPill && CurrentRotationItem.HasValue)
            {
                return CurrentRotationItem.Value switch
                {
                    IslandCardType.WhatsApp => PrefixEachLine(CapsuleWhatsAppSender(), WhatsApp.Current?.Message),
                    IslandCardType.Discord => PrefixEachLine(CurrentDiscord?.Sender, CurrentDiscord?.Message),
                    IslandCardType.Apps => PrefixEachLine(_currentApp?.Title, _currentApp?.Message),
                    IslandCardType.Email => $"{CurrentEmail?.Sender}: {(CurrentEmail?.Subject ?? "").Replace("\r", " ").Replace("\n", " ")}",
                    _ => ""
                };
            }

            if (HasActiveMedia && _currentMedia.IsPlaying)
            {
                if (!string.IsNullOrWhiteSpace(_currentLyricLine)) { return _currentLyricLine; } return MochiDock.Core.MediaPresentation.TitleArtist(_currentMedia.Title,_currentMedia.Artist);
            }

            if (IsMeetingInMainPill)
            {
                return MeetingCountdownText;
            }

            if (IsPomodoroInMainPill)
            {
                return PomodoroPillText;
            }

            if (IsWeatherInMainPill)
            {
                return CurrentTimeText;
            }
            if (IsPrayerBesideClock)
            {
                return CurrentTimeText;   // the prayer badge sits beside the clock, like the weather
            }

            // Resting state: the digital clock next to Mochi. Never blanked while expanded: the compact container is
            // already collapsed then, and returning "" left the capsule clock empty after collapsing until the next minute tick.
            if (!_wasGaming && !_isStatsPinnedToCapsule)
            {
                return CurrentTimeText;
            }

            return "";
        }
    }

    public void TogglePinStatsToCapsule()
    {
        IsStatsPinnedToCapsule = !IsStatsPinnedToCapsule;
    }

    public string HeaderBadgeText => _activeCardType switch
    {
        IslandCardType.WhatsApp => "WHATSAPP",
        IslandCardType.Discord => "DISCORD",
        IslandCardType.Apps => string.IsNullOrWhiteSpace(_currentApp?.AppName) ? "APPS" : _currentApp.AppName.ToUpperInvariant(),
        IslandCardType.Email => CurrentEmail?.ClientSource is { Length: > 0 } source ? source.ToUpperInvariant() : "EMAIL",
        IslandCardType.Settings => "SETTINGS",
        IslandCardType.Hardware => "HARDWARE",
        IslandCardType.Weather => "WEATHER",
        IslandCardType.Pomodoro => "POMODORO",
        _ => string.IsNullOrWhiteSpace(_currentMedia.AppSource) ? "MEDIA" : _currentMedia.AppSource.ToUpperInvariant()
    };

    public string HeaderBadgeBrush => _activeCardType switch
    {
        IslandCardType.WhatsApp => "#25D366",
        IslandCardType.Discord => "#5865F2",
        IslandCardType.Apps => "#8E8E98",
        IslandCardType.Email => "#0A84FF",
        IslandCardType.Settings => "#9E9EA8",
        IslandCardType.Hardware => "#FF9F0A",
        IslandCardType.Weather => "#0A84FF",
        IslandCardType.Pomodoro => "#FF5252",
        _ => "#1DB954" // Accent green
    };
}
