using System;
using MochiDock.Core;
using MochiDock.Models;

namespace MochiDock.ViewModels;

public partial class MainViewModel
{
    private readonly Action<AppSettings> _saveNavigationSettings;

    private string ValidManualCard() => MochiDock.Core.NavigationPolicy.Card(_settings.LastActiveCardType, ValidCardAvailable);

    public void NavigateManually(IslandCardType card)
    {
        string selected = MochiDock.Core.NavigationPolicy.Card(card.ToString(), ValidCardAvailable);
        _isTransientCompanionView = false;
        _cardBeforeNotificationTakeover = null;
        if (_settings.LastActiveCardType != selected)
        {
            _settings.LastActiveCardType = selected;
            _saveNavigationSettings(_settings);
        }
        ActiveCardType = Enum.Parse<IslandCardType>(selected);
    }

    private bool ValidCardAvailable(string name) => name switch
    {
        "WhatsApp" => HasActiveWhatsApp, "Email" => HasActiveEmail, "Discord" => HasActiveDiscord, "Apps" => HasActiveApps,
        "Hardware" => ShowStatsTab, "Weather" => ShowWeatherTab, "Pomodoro" => ShowPomodoroTab,
        "Prayer" => EnablePrayerTimes, "FileShelf" => ShowFileShelfTab,
        "Clipboard" => ShowClipboardTab, "Today" => ShowTodayTab, "FxRates" => ShowFxRatesTab,
        "AiUsage" => ShowAiUsageTab,
        "Script" => ShowScriptTab, "Downloads" => ShowDownloadsTab,
        "Countdowns" => ShowCountdownsTab, "Week" => ShowWeekTab, "Room" => ShowRoomTab,
        "Games" => ShowGamesTab,
        "QuickControls" => ShowQuickControlsTab,
        _ => true
    };

    public IslandCardType ActiveCardType
    {
        get => _activeCardType;
        set
        {
            if (_activeCardType != value)
            {
                var oldType = _activeCardType;
                _activeCardType = value;

                OnPropertyChanged();
                OnPropertyChanged(nameof(HeaderBadgeText));
                OnPropertyChanged(nameof(HeaderBadgeBrush));
                NotifyActiveCardState(oldType);
                NotifyActiveCardState(value);
                SyncMediaTimelineActive();
                UpdateActivityFace();
                RefreshHistoryCharts(force: true);
            }
        }
    }

    private void NotifyActiveCardState(IslandCardType card)
    {
        switch (card)
        {
            case IslandCardType.Media: OnPropertyChanged(nameof(IsMediaActive)); break;
            case IslandCardType.WhatsApp: OnPropertyChanged(nameof(IsWhatsAppActive)); break;
            case IslandCardType.Discord: OnPropertyChanged(nameof(IsDiscordActive)); break;
            case IslandCardType.Apps: OnPropertyChanged(nameof(IsAppsActive)); break;
            case IslandCardType.Email: OnPropertyChanged(nameof(IsEmailActive)); break;
            case IslandCardType.Settings: OnPropertyChanged(nameof(IsSettingsActive)); break;
            case IslandCardType.Hardware: OnPropertyChanged(nameof(IsHardwareActive)); break;
            case IslandCardType.Today: OnPropertyChanged(nameof(IsTodayActive)); break;
            case IslandCardType.FxRates: OnPropertyChanged(nameof(IsFxRatesActive)); break;
            case IslandCardType.AiUsage: OnPropertyChanged(nameof(IsAiUsageActive)); break;
            case IslandCardType.Script: OnPropertyChanged(nameof(IsScriptActive)); break;
            case IslandCardType.Downloads: OnPropertyChanged(nameof(IsDownloadsActive)); break;
            case IslandCardType.Countdowns: OnPropertyChanged(nameof(IsCountdownsActive)); break;
            case IslandCardType.Week: OnPropertyChanged(nameof(IsWeekActive)); break;
            case IslandCardType.Room: OnPropertyChanged(nameof(IsRoomActive)); break;
            case IslandCardType.Games: OnPropertyChanged(nameof(IsGamesActive)); break;
            case IslandCardType.QuickControls: OnPropertyChanged(nameof(IsQuickControlsActive)); break;
            case IslandCardType.Summary: OnPropertyChanged(nameof(IsSummaryActive)); break;
            case IslandCardType.Weather: OnPropertyChanged(nameof(IsWeatherActive)); break;
            case IslandCardType.Pomodoro: OnPropertyChanged(nameof(IsPomodoroActive)); break;
            case IslandCardType.Prayer: OnPropertyChanged(nameof(IsPrayerActive)); break;
            case IslandCardType.FileShelf: OnPropertyChanged(nameof(IsFileShelfActive)); break;
            case IslandCardType.Clipboard: OnPropertyChanged(nameof(IsClipboardActive)); break;
        }
    }

    private void OpenCard(IslandCardType card, bool rememberSelection = true)
    {
        if (rememberSelection) NavigateManually(card); else ActiveCardType = card;
        IsExpanded = true;
    }

    public void ShowMedia(bool rememberSelection = true)
    {
        RefreshAudioDeviceName();
        if (rememberSelection) NavigateManually(IslandCardType.Media); else ActiveCardType = IslandCardType.Media;
        MascotMood = CurrentMedia.IsPlaying ? MascotMood.Music : MascotMood.Idle;
        IsExpanded = true;
    }

    public void ShowWhatsApp(bool rememberSelection = true)
    {
        if (rememberSelection) NavigateManually(IslandCardType.WhatsApp); else ActiveCardType = IslandCardType.WhatsApp;
        MascotMood = MascotMood.Alert;
        IsExpanded = true;
    }

    public void ShowEmail(bool rememberSelection = true)
    {
        if (rememberSelection) NavigateManually(IslandCardType.Email); else ActiveCardType = IslandCardType.Email;
        MascotMood = MascotMood.Alert;
        IsExpanded = true;
    }

    public void ShowDiscord(bool rememberSelection = true)
    {
        if (rememberSelection) NavigateManually(IslandCardType.Discord); else ActiveCardType = IslandCardType.Discord;
        MascotMood = MascotMood.Alert;
        IsExpanded = true;
    }

    public void ShowSettings(bool rememberSelection = true) => OpenCard(IslandCardType.Settings, rememberSelection);
    public void ShowWeather(bool rememberSelection = true) => OpenCard(IslandCardType.Weather, rememberSelection);
    public void ShowPomodoro(bool rememberSelection = true) => OpenCard(IslandCardType.Pomodoro, rememberSelection);
    public void ShowPrayer(bool rememberSelection = true) => OpenCard(IslandCardType.Prayer, rememberSelection);
    public void ShowFileShelf(bool rememberSelection = true) { OnPropertyChanged(nameof(PhoneDropAddresses)); if (rememberSelection) NavigateManually(IslandCardType.FileShelf); else ActiveCardType = IslandCardType.FileShelf; IsExpanded = true; }
    public void ShowClipboard(bool rememberSelection = true) => OpenCard(IslandCardType.Clipboard, rememberSelection);
    public void ShowAiUsage(bool rememberSelection = true) => OpenCard(IslandCardType.AiUsage, rememberSelection);
    public void ShowScript(bool rememberSelection = true) => OpenCard(IslandCardType.Script, rememberSelection);
    public void ShowDownloads(bool rememberSelection = true) => OpenCard(IslandCardType.Downloads, rememberSelection);
    public void ShowCountdowns(bool rememberSelection = true) => OpenCard(IslandCardType.Countdowns, rememberSelection);
    public void ShowWeek(bool rememberSelection = true) => OpenCard(IslandCardType.Week, rememberSelection);
    public void ShowGames(bool rememberSelection = true) => OpenCard(IslandCardType.Games, rememberSelection);
    public void ShowQuickControls() { NavigateManually(IslandCardType.QuickControls); IsExpanded = true; }
    public void ShowRoom(bool rememberSelection = true) => OpenCard(IslandCardType.Room, rememberSelection);

    public string ActiveSystemModule
    {
        get => MochiDock.Core.NavigationPolicy.Module(_settings.ActiveSystemModule);
        set
        {
            value = MochiDock.Core.NavigationPolicy.Module(value);
            if (_settings.ActiveSystemModule != value)
            {
                _settings.ActiveSystemModule = value;
                _saveNavigationSettings(_settings);
                NotifySystemModuleSelection();
            }
        }
    }

    private void NotifySystemModuleSelection()
    {
        OnPropertyChanged(nameof(ActiveSystemModule));
        OnPropertyChanged(nameof(IsCpuModuleActive));
        OnPropertyChanged(nameof(IsGpuModuleActive));
        OnPropertyChanged(nameof(IsMemoryModuleActive));
        OnPropertyChanged(nameof(IsDrivesModuleActive));
        OnPropertyChanged(nameof(IsNetworkModuleActive));
        OnPropertyChanged(nameof(IsGamesModuleActive));
        OnPropertyChanged(nameof(IsBatteryModuleActive));
        UpdateActivityFace();
        RefreshHistoryCharts(force: true);
    }

    public bool IsCpuModuleActive => ActiveSystemModule == "CPU";
    public bool IsGpuModuleActive => ActiveSystemModule == "GPU";
    public bool IsMemoryModuleActive => ActiveSystemModule == "Memory";
    public bool IsDrivesModuleActive => ActiveSystemModule == "Drives";
    public bool IsNetworkModuleActive => ActiveSystemModule == "Network";
    public bool IsGamesModuleActive => ActiveSystemModule == "Games";

    public void SelectSystemModule(string module) => ActiveSystemModule = module;
}
