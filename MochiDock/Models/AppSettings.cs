namespace MochiDock.Models;

public class AppSettings
{
    public bool ShowFxRatesTab { get; set; } = false;
    public bool ShowTodayTab { get; set; }
    public bool EnableDeviceBatteries { get; set; }
    public bool ShowDeviceBatteryBackground { get; set; }
    /// <summary>Logs total power in the background (session energy and history). On by default; turning it off keeps the history.</summary>
    public bool EnablePowerLogging { get; set; } = true;
    /// <summary>Interface size in percent (80 to 200): an app-only zoom on top of Windows display scaling. Read it through <c>InterfaceScale.Clamp</c>.</summary>
    public int InterfaceScalePercent { get; set; } = 100;
    /// <summary>The PC's other power consumers (board, memory, drives, fans...) with estimated watts; their sum replaces the fixed allowance. Empty until detected.</summary>
    public List<MochiDock.Core.PowerComponent> PowerComponents { get; set; } = new();
    public List<string> HiddenDeviceBatteryKeys { get; set; } = new();
    public bool ShowDeviceBatteriesOnTaskbar { get; set; } = true;
    // The taskbar readout items, order, placement and styling (Settings > Taskbar), off until chosen. Monitor and offsets are kept per PC (SettingsTransfer.ThisPcKeys).
    public bool TaskbarItemsMigrated { get; set; }
    public bool TaskbarShowCpuLoad { get; set; }
    public bool TaskbarShowCpuTemp { get; set; }
    public bool TaskbarShowGpuLoad { get; set; }
    public bool TaskbarShowGpuTemp { get; set; }
    public bool TaskbarShowMemory { get; set; }
    public bool TaskbarShowDisk { get; set; }
    public bool TaskbarShowUpload { get; set; }
    public bool TaskbarShowDownload { get; set; }
    public bool TaskbarShowPrayer { get; set; }
    public bool TaskbarShowWeatherTemp { get; set; }
    public bool TaskbarShowWeatherWind { get; set; }
    public bool TaskbarShowWeatherGusts { get; set; }
    public bool TaskbarShowAiUsage { get; set; }
    public bool TaskbarAiMonoIcons { get; set; }
    public List<string> TaskbarBlockOrder { get; set; } = new(MochiDock.Core.TaskbarReadouts.DefaultOrderNames);
    public Dictionary<string, string> TaskbarBlockZones { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string TaskbarMonitor { get; set; } = "";
    /// <summary>Per-monitor taskbar readout mode keyed by monitor hardware ID: "Auto", "RightOnly", or "Off".</summary>
    public Dictionary<string, string> TaskbarMonitorModes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string TaskbarPlacement { get; set; } = "LeftOfTray";
    public int TaskbarOffsetPx { get; set; }
    public int TaskbarLeftOffsetPx { get; set; }
    public int TaskbarVerticalOffsetPx { get; set; }
    public string TaskbarFontFamily { get; set; } = "";
    public double TaskbarFontSize { get; set; }
    public bool TaskbarFontBold { get; set; }
    public int TaskbarBlockSpacing { get; set; }
    public bool TaskbarStableWidth { get; set; } = true;
    public string TaskbarLabelColor { get; set; } = "";
    public string TaskbarValueColor { get; set; } = "";
    public string TaskbarNetworkArrows { get; set; } = "Arrow";
    public string TaskbarNetworkUnit { get; set; } = "Bytes";
    public bool TaskbarCompactLabels { get; set; }
    public int TaskbarRefreshSeconds { get; set; } = 1;
    public string TaskbarBatteryLayout { get; set; } = "Auto";
    public string TaskbarPrayerDisplay { get; set; } = "TimeAndRemaining";
    public int TaskbarPrayerApproachMinutes { get; set; } = 10;
    public int TaskbarPrayerElapsedMinutes { get; set; } = 15;
    public int TaskbarPrayerAlternateSeconds { get; set; } = MochiDock.Core.TaskbarStyle.DefaultPrayerAlternateSeconds;
    public string TaskbarPrayerAlertStyle { get; set; } = "Pill";
    public string TaskbarWeatherIcon { get; set; } = "Emoji";
    public bool ShowAiUsageTab { get; set; } = false;
    public bool ShowScriptTab { get; set; } = false;
    public bool ShowDownloadsTab { get; set; } = false;
    public bool ShowCountdownsTab { get; set; } = false;
    public bool ShowWeekTab { get; set; } = false;
    public bool ShowRoomTab { get; set; } = false;
    /// <summary>The Games tab: launch tiles with playtime. Off by default.</summary>
    public bool ShowGamesTab { get; set; } = false;
    /// <summary>The Controls tab: Wi-Fi and Bluetooth switches and the built-in display brightness. Off by default.</summary>
    public bool ShowQuickControlsTab { get; set; } = false;
    /// <summary>Show a separate system tray icon that opens the Control Center flyout right above the tray. Local per PC.</summary>
    public bool ShowControlCenterTrayIcon { get; set; } = false;
    public List<MochiDock.Core.BrightnessPreset> BrightnessPresets { get; set; } = MochiDock.Core.BrightnessPresets.Defaults();
    /// <summary>Named desktop presets (Settings > Scenes). The starter scenes are off until the user turns them on.</summary>
    public List<DeskScene> DeskScenes { get; set; } = MochiDock.Models.DeskScenes.Defaults();
    public List<MochiDock.Core.GameShortcut> GameShortcuts { get; set; } = new();
    // No longer read: countdowns now come from the linked calendar. Kept so manual entries saved by earlier versions are not lost.
    public List<MochiDock.Core.Countdown> Countdowns { get; set; } = new();
    /// <summary>The user's daily habits (the Countdowns tab). The habit ticks are in the activity ledger, not here.</summary>
    public List<MochiDock.Core.HabitDefinition> Habits { get; set; } = new();
    /// <summary>The Countdowns tab adds the next public holiday (the Calendar section's countries) and the birthday by itself.</summary>
    public bool CountdownNextHoliday { get; set; } = true;
    public bool CountdownBirthday { get; set; } = true;
    /// <summary>A one-off capsule notice when a new week starts and last week's review is ready (Settings > Notifications).</summary>
    public bool WeekReviewNotice { get; set; } = true;
    /// <summary>One capsule notice in the evening, from <see cref="HabitReminderTime"/> on, while a habit is not ticked.</summary>
    public bool EnableHabitReminder { get; set; }
    public string HabitReminderTime { get; set; } = MochiDock.Core.HabitReminder.DefaultTime;
    /// <summary>The accessory the mascot wears, chosen in the Room; worn only once unlocked (MochiDock.Core.AccessoryCatalog).</summary>
    public string MascotAccessory { get; set; } = "";
    public bool HideInFullscreen { get; set; }
    /// <summary>OLED care: shift the compact pill by a few pixels every few minutes and dim it after <see cref="OledDimAfterMinutes"/> without input. Off by default.</summary>
    public bool OledCareEnabled { get; set; }
    /// <summary>Minutes without input before OLED care dims the compact pill; 0 never dims (MochiDock.Core.OledCarePolicy.DimAfterChoices).</summary>
    public int OledDimAfterMinutes { get; set; } = MochiDock.Core.OledCarePolicy.DefaultDimAfterMinutes;
    /// <summary>Whether OLED care also covers the taskbar readout (only has an effect while <see cref="OledCareEnabled"/> is on). On by default.</summary>
    public bool OledCareTaskbar { get; set; } = true;
    public bool EnableHardwareAlerts { get; set; } = true;
    public bool LowDiskNotice { get; set; } = true;
    public int LowDiskLimitGb { get; set; } = MochiDock.Core.LowDisk.DefaultLimitGb;
    /// <summary>The day each drive was last told to be almost full (yyyy-MM-dd).</summary>
    public Dictionary<string, string> LowDiskToldOn { get; set; } = new();
    /// <summary>Poll GPU temperature, clock and power through LibreHardwareMonitorLib (AMD ADL / GPU driver APIs). Turn off if a display driver or another monitor (HWiNFO64, FanControl) conflicts; GPU load and VRAM still use Windows counters / NVML.</summary>
    public bool EnableGpuHardwareSensors { get; set; } = true;
    /// <summary>Performance profile for this PC: "Auto" (enables Low-Resource mode on Battery Saver or tier-0/1 GPUs), "Normal", or "LowResource".</summary>
    public string PerformanceMode { get; set; } = "Auto";
    // Silent capsule notices when the charger is connected / removed and when the battery runs low (laptops only).
    public bool EnablePowerAlerts { get; set; } = true;
    public double? IslandHorizontalRatio { get; set; } = null;
    public bool ExcludeFromScreenCapture { get; set; } = false;

    // AI Usage Preferences
    public bool EnableAiUsageAlerts { get; set; } = false;
    /// <summary>How the capsule shows running AI agents: Off, Dot or Bubble (<see cref="MochiDock.Core.AgentIndicatorStyle"/>).</summary>
    public string AgentIndicatorStyle { get; set; } = "Bubble";
    /// <summary>What the working agent does ("Thinking", "Editing") takes the weather's place in the capsule.</summary>
    public bool ShowAgentStatusInCapsule { get; set; } = true;
    /// <summary>Also show the Agents Bubble at the desktop companion.</summary>
    public bool AgentsBubbleOnCompanion { get; set; } = false;
    public List<string> HiddenAiProviders { get; set; } = new();

    // Script / Teleprompter Preferences
    public int ScriptWpm { get; set; } = 140;
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? ExtensionData { get; set; }
    // Display & Window
    public string TargetMonitor { get; set; } = "";
    public double TopMargin { get; set; } = 4;
    public const double DefaultGamingTopOffset = 150;
    public double GamingTopOffset { get; set; } = DefaultGamingTopOffset;
    /// <summary>Configured gaming offset, or the default when unset or non-positive.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double EffectiveGamingTopOffset => GamingTopOffset > 0 ? GamingTopOffset : DefaultGamingTopOffset;
    public string DockStyle { get; set; } = "Floating"; // "Floating" or "Notch"
    /// <summary>Compact dock visibility mode: "Always", "AutoHide", "AutoHideMaximized", or "MascotOnly".</summary>
    public string DockVisibilityMode { get; set; } = "Always";

    // Telemetry & Pin States
    public bool IsStatsPinnedToCapsule { get; set; } = false;
    public bool IsHardwareGamingMode { get; set; } = true;
    public bool GameOverlayReadoutPeeks { get; set; } = false; // Inactive legacy preference retained for settings round-trip compatibility.
    public string ActiveSystemModule { get; set; } = "CPU"; // "CPU", "GPU", "Memory", "Drives", "Network", "Games"
    public bool IsExpandedPinned { get; set; } = false;
    public string LastActiveCardType { get; set; } = "Media";
    public string FxHistorySpan { get; set; } = "7D"; // "7D", "1M", "1Y"
    /// <summary>The FX card's three "BASE/QUOTE" pairs. Read it through <c>FxPairPolicy.Normalize</c>; old files without the key get the defaults.</summary>
    public List<string> FxPairs { get; set; } = new(MochiDock.Core.FxPairPolicy.Defaults);
    /// <summary>Rate targets that were not reached yet, at most one per pair.</summary>
    public List<MochiDock.Core.FxAlert> FxAlerts { get; set; } = new();

    // Display Resolution & Gaming Click-Through
    /// <summary>Gaming resolution for the hotkey and tray, e.g. "1728x1080". Empty (new installs) = the display's own 16:10 suggestion, see GamingResolutionOptions.Resolve.</summary>
    public string PreferredGamingResolution { get; set; } = "";
    public bool EnableGamingClickThrough { get; set; } = true;
    public bool EnableResolutionHotkey { get; set; } = true;
    /// <summary>Record FPS statistics for each gaming session and show a summary when it ends.</summary>
    public bool EnableGameSessionSummary { get; set; } = true;
    /// <summary>Host pinged during games to measure network quality (the route to it, not the game server).</summary>
    public string PingHost { get; set; } = "1.1.1.1";
    /// <summary>Hosts tried, in order, when the ping host does not answer (comma separated); empty for none. A lost connection is only reported when all of them fail.</summary>
    public string PingBackupHosts { get; set; } = "8.8.8.8, 9.9.9.9";
    /// <summary>Show the ping next to the FPS in the pinned gaming capsule.</summary>
    public bool ShowPingInGameCapsule { get; set; }
    /// <summary>Remind the player to take a break every this many minutes of one gaming session; 0 = off, otherwise 60, 90 or 120.</summary>
    public int BreakReminderMinutes { get; set; }
    /// <summary>While League of Legends is played, read the match result and kills/deaths/assists from the game's official local API.</summary>
    public bool EnableLolMatchStats { get; set; } = true;
    /// <summary>After a PUBG session, look the match up in the official PUBG API (needs a player name and an API key saved in Windows Credential Manager).</summary>
    public bool EnablePubgStats { get; set; } = true;
    /// <summary>The in-game player name (the PUBG API is case-sensitive).</summary>
    public string PubgPlayerName { get; set; } = "";
    /// <summary>steam, kakao, xbox or psn.</summary>
    public string PubgPlatform { get; set; } = "steam";
    /// <summary>Per-game changes (resolution, click-through, notifications) applied while that game is played.</summary>
    public List<MochiDock.Core.GameProfile> GameProfiles { get; set; } = new();
    /// <summary>Process names the user marked as "Not a game" so they never trigger gaming mode or playtime tracking.</summary>
    public List<string> NotGameProcesses { get; set; } = new();
    /// <summary>Shows the Riot account switcher (one saved sign-in per game). Off by default.</summary>
    public bool EnableRiotSwitcher { get; set; }
    /// <summary>Custom Games tab icons for the built-in Riot tiles; empty uses the game's own icon.</summary>
    public string RiotLeagueIconPath { get; set; } = "";
    public string RiotValorantIconPath { get; set; } = "";
    /// <summary>Last size of the Advanced Settings window in DIPs; 0 means use the default size.</summary>
    public double SettingsWindowWidth { get; set; }
    public double SettingsWindowHeight { get; set; }
    /// <summary>Global shortcut that toggles the display resolution, for example "Ctrl+Alt+R".</summary>
    public string ResolutionHotkey { get; set; } = "Ctrl+Alt+R";
    /// <summary>Global shortcuts that resize the active window to a preset size and centre it (replaces the AutoHotkey WindowResizer script).</summary>
    public bool EnableWindowSizeShortcuts { get; set; } = false;
    public List<MochiDock.Core.WindowSizePreset> WindowSizePresets { get; set; } = MochiDock.Core.WindowSizing.Defaults();
    /// <summary>Shortcut that swaps the active window's width and height.</summary>
    public bool EnableWindowFlip { get; set; } = true;
    public string WindowFlipHotkey { get; set; } = MochiDock.Core.WindowSizing.DefaultFlipHotkey;

    // Mascot & Smart Modes
    /// <summary>People and chats whose notifications are shown during games even though "Do not disturb while gaming" is on.</summary>
    public List<MochiDock.Core.GamingAllowEntry> GamingAllowList { get; set; } = new();
    public bool EnableGamingDnd { get; set; } = true;
    public bool EnableOvernightGreeting { get; set; } = true;
    /// <summary>Remind before a calendar event or a task with a due time starts.</summary>
    public bool EnableAgendaReminders { get; set; } = true;
    /// <summary>Minutes before the start; one of 0, 5, 10, 15, 30.</summary>
    public int AgendaReminderLeadMinutes { get; set; } = 10;
    /// <summary>What a reminder does while a fullscreen app hides the dock: "Off", "Sound" or "SoundAndNotification".</summary>
    public string HiddenReminderFallback { get; set; } = "SoundAndNotification";
    /// <summary>Remind about an open task again when it is due and 10 and 30 minutes after, until you acknowledge it or tick it off.</summary>
    public bool RemindOverdueTasks { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;

    // Privacy Screen (Soft Lock)
    public bool EnablePrivacyScreenHotkey { get; set; } = true;
    public string PrivacyScreenHotkey { get; set; } = MochiDock.Core.PrivacyScreenPolicy.DefaultHotkey;
    public bool PrivacyScreenPureBlack { get; set; } = false;
    public string PrivacyScreenPinHash { get; set; } = "";
    public string PrivacyScreenSize { get; set; } = "Medium";
    /// <summary>What the displays other than the main one do while the privacy screen is up: Black, Dim or Off.</summary>
    public string PrivacyScreenOtherDisplays { get; set; } = "Black";
    public string PrivacyScreenNotificationDetail { get; set; } = "CountsOnly";
    public bool PrivacyScreenShowWhatsApp { get; set; } = true;
    public bool PrivacyScreenShowEmail { get; set; } = true;
    public bool PrivacyScreenShowDiscord { get; set; } = true;
    public bool PrivacyScreenShowApps { get; set; } = true;
    public bool PrivacyScreenShowMedia { get; set; } = true;
    public bool PrivacyScreenShowWeather { get; set; } = true;
    public bool PrivacyScreenShowNextPrayer { get; set; } = true;
    public bool PrivacyScreenShowNextMeeting { get; set; } = true;

    // Audio Output Hotkey
    public bool EnableAudioSwitchHotkey { get; set; } = false;
    public string AudioSwitchHotkey { get; set; } = MochiDock.Core.AudioMixer.DefaultSwitchHotkey;
    public List<string> AudioCycleDeviceIds { get; set; } = new();
    /// <summary>Mouse-wheel volume change per notch (1, 2, 5, or 10%) across the dock capsule, Media, Controls, mixer, and tray icon.</summary>
    public int VolumeScrollStep { get; set; } = MochiDock.Core.AudioMixer.DefaultVolumeScrollStep;
    /// <summary>Per-app volume and mute locks enforced across app launches, Store updates and output device switches. Local per PC.</summary>
    public List<MochiDock.Core.AppVolumeLock> PinnedAppVolumes { get; set; } = new();

    // Control Center Flyout Hotkey
    public bool EnableControlCenterHotkey { get; set; } = false;
    public string ControlCenterHotkey { get; set; } = MochiDock.Core.AppVolumePolicy.DefaultControlCenterHotkey;

    // The command box; the names are from when this shortcut only added tasks (off by default)
    public bool EnableQuickAddTaskHotkey { get; set; } = false;
    public bool EnableMicMuteHotkey { get; set; }
    public string MicMuteHotkey { get; set; } = MochiDock.Core.MicMute.DefaultHotkey;
    public bool ShowMicMutedIcon { get; set; } = true;
    public bool EnableScreenTextHotkey { get; set; }
    public string ScreenTextHotkey { get; set; } = MochiDock.Core.ScreenSelection.DefaultHotkey;
    /// <summary>Copy a color from the screen.</summary>
    public bool EnableColorPickerHotkey { get; set; }
    public string ColorPickerHotkey { get; set; } = MochiDock.Core.ScreenColor.DefaultHotkey;
    public string QuickAddTaskHotkey { get; set; } = MochiDock.Core.CommandInput.DefaultHotkey;
    public bool EnableClipboardPickerHotkey { get; set; }
    public string ClipboardPickerHotkey { get; set; } = MochiDock.Core.ClipboardPolicy.DefaultPickerHotkey;

    // Messaging Integrations
    /// <summary>Ask GitHub for a newer release 30 seconds after startup and then every 4 hours. Read-only; the user installs updates themselves.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Open the local dashboard pipe (\\.\pipe\MochiDock.Dashboard) for WigiDash, Stream Deck and similar tools. Off by default; local-only.</summary>
    public bool EnableDashboardPipe { get; set; }
    /// <summary>When the last update check finished (UTC), for display only.</summary>
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>The newest version the "update available" capsule notice has shown for, so each version is announced once.</summary>
    public string LastAnnouncedUpdate { get; set; } = "";
    /// <summary>The update version whose dot, banner and notice the user dismissed; a newer release shows them again.</summary>
    public string DismissedUpdateVersion { get; set; } = "";
    /// <summary>The last app version whose post-update What's New banner was dismissed (local-only).</summary>
    public string LastSeenVersion { get; set; } = "";
    /// <summary>WhatsApp (GOWA) is opt-in: off means no GOWA process, event listener or polling. See <see cref="MigrateWhatsAppOptIn"/>.</summary>
    public bool EnableWhatsApp { get; set; }
    /// <summary>Set once the opt-in switch was introduced; fresh installs start with it set (and WhatsApp off).</summary>
    public bool WhatsAppOptInMigrated { get; set; }
    /// <summary>Set once the user dismisses the first-run welcome cue.</summary>
    public bool OnboardingDismissed { get; set; }
    public string GowaMode { get; set; } = "Local"; // "Local" or "Remote"
    public string RemoteGowaUrl { get; set; } = "";
    /// <summary>Secret the shared GOWA server must present when it forwards read receipts to this PC (generated automatically).</summary>
    public string RemoteWebhookToken { get; set; } = "";
    public int GowaPort { get; set; } = 3099;
    public int WebhookPort { get; set; } = 47823;
    public bool FilterAds { get; set; } = true;
    /// <summary>Announce new mail from classic Outlook. Off: MochiDock does not connect to Outlook at all.</summary>
    public bool EnableOutlookMail { get; set; } = true;
    /// <summary>Watch only the Outlook folders listed in OutlookTrackedFolders (with their subfolders), not every Inbox.</summary>
    public bool OutlookOnlyListedFolders { get; set; }
    /// <summary>Outlook folders (besides every Inbox) to watch together with all their subfolders. Edit in settings.json.</summary>
    public List<string> OutlookTrackedFolders { get; set; } = new();
    /// <summary>IMAP mailboxes (Gmail, Yahoo, iCloud...) watched for new mail. Passwords are not stored here; see <c>MailCredentialStore</c>.</summary>
    public List<MochiDock.Core.ImapAccount> ImapAccounts { get; set; } = new();
    public bool IgnoreArchivedChats { get; set; } = true;
    public bool MuteAllWhatsAppGroups { get; set; } = false;
    public List<string> MutedWhatsAppChatJids { get; set; } = new();
    /// <summary>WhatsApp does not tell MochiDock which groups were muted in the app, so this switch inverts the rule: only the groups in <see cref="WhatsAppAllowedGroups"/> notify.</summary>
    public bool WhatsAppOnlyListedGroups { get; set; }
    /// <summary>Group chat ids (or "device|chat" with several accounts) that notify while <see cref="WhatsAppOnlyListedGroups"/> is on.</summary>
    public List<string> WhatsAppAllowedGroups { get; set; } = new();
    /// <summary>Same inversion for direct chats: only the people on the notify list (<see cref="WhatsAppAllowedGroups"/>) notify.</summary>
    public bool WhatsAppOnlyListedPeople { get; set; }
    /// <summary>Chat id to display name, saved by the chat picker so the muted and notify lists show names instead of ids.</summary>
    public Dictionary<string, string> WhatsAppChatNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Short names for linked WhatsApp accounts by GOWA device id (for example "irfan-jp" -> "JP"); see WhatsAppAccountAlias.</summary>
    public Dictionary<string, string> WhatsAppAccountAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Notification controls
    public bool MuteEmail { get; set; }
    public bool MuteDiscord { get; set; }
    /// <summary>Mutes the Apps card (notifications from <see cref="WatchedApps"/>).</summary>
    public bool MuteApps { get; set; }
    /// <summary>When true, forwards all Windows toast notifications (except Discord and MochiDock) to the Apps card.</summary>
    public bool WatchAllApps { get; set; }
    /// <summary>Apps whose Windows notifications are shown on the Apps card. Empty (the default) turns the card off.</summary>
    public List<MochiDock.Core.WatchedApp> WatchedApps { get; set; } = new();
    public bool MuteWhatsApp { get; set; }
    public bool AutoExpandNotificationsOnArrival { get; set; } = false; // Minimal capsule notice by default (expand on hover)
    public bool QuietHoursEnabled { get; set; }
    public string QuietHoursStart { get; set; } = "22:00";
    public string QuietHoursEnd { get; set; } = "07:00";
    public long SnoozeUntilTicks { get; set; }
    /// <summary>The focus timer's lengths in minutes (<see cref="MochiDock.Core.FocusLengths"/>).</summary>
    public int FocusMinutes { get; set; } = MochiDock.Core.FocusLengths.DefaultFocus;
    public int LongFocusMinutes { get; set; } = MochiDock.Core.FocusLengths.DefaultLongFocus;
    public int FocusBreakMinutes { get; set; } = MochiDock.Core.FocusLengths.DefaultBreak;
    /// <summary>Start the break by itself when a focus session ends.</summary>
    public bool AutoStartFocusBreak { get; set; }
    /// <summary>Automatic quiet: hold notifications while a calendar event classified as a meeting is in progress.</summary>
    public bool AutoQuietDuringMeetings { get; set; }
    /// <summary>Automatic quiet: hold notifications during a Pomodoro work session (not during breaks or while paused).</summary>
    public bool AutoQuietDuringFocus { get; set; }
    /// <summary>Automatic quiet: hold notifications while Windows reports a full-screen app or presentation mode (games excluded).</summary>
    public bool AutoQuietDuringFullScreen { get; set; }
    /// <summary>When automatic quiet, quiet hours or snooze end, summarise what arrived meanwhile instead of dropping it silently.</summary>
    public bool ShowQuietSummary { get; set; } = true;
    /// <summary>Count down to a calendar meeting in the resting capsule (10 minutes before until 5 minutes after it starts).</summary>
    public bool ShowMeetingCountdown { get; set; } = true;

    // Capsule customization and hardware alerts
    private string capsuleTheme = "Default";
    public string CapsuleTheme { get => capsuleTheme; set => capsuleTheme = MochiDock.Core.ThemePolicy.Normalize(value); }
    // Who is drawn: Auto (Kuro in KuroNight, Mochi elsewhere), Mochi, Kuro or Shiro. Old settings files without the key load as Auto.
    private string mascot = "Auto";
    public string Mascot { get => mascot; set => mascot = MochiDock.Core.MascotChoice.Normalize(value); }
    private string mascotBadgeStyle = nameof(MochiDock.Core.MascotBadgeStyle.Charm);
    /// <summary>How the mascot status badge is drawn: "Charm" (3D squircle), "Bubble" (3D speech bubble), "Sticker" (3D die-cut silhouette) or "Off".</summary>
    public string MascotBadgeStyle { get => mascotBadgeStyle; set => mascotBadgeStyle = MochiDock.Core.MascotBadge.NormalizeStyle(value); }
    /// <summary>Draw the tiny nose and :3 mouth on the cat mascots (Kuro and Shiro). Legacy fallback when <see cref="MascotMouths"/> has no per-mascot entry.</summary>
    public bool ShowCatMouth { get; set; } = true;
    /// <summary>Independent per-mascot mouth/beak toggles keyed by canonical mascot name (Kuro, Shiro, PenguinMochi, Usagi, Shiba, Kuma).</summary>
    public Dictionary<string, bool> MascotMouths { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public double CapsuleScrollSpeed { get; set; } = 35;
    public double CpuAlertThreshold { get; set; } = 90;
    public double GpuAlertThreshold { get; set; } = 90;
    /// <summary>Keep a 24-hour Stats history on disk (a light reading every 15 s while unlocked and the screen is on).</summary>
    public bool RecordStatsHistory { get; set; } = true;
    /// <summary>The Stats charts' span: "2m" (the live readings) or "24h" (the saved history).</summary>
    public string StatsChartSpan { get; set; } = "2m";
    /// <summary>Sustained-heat alert: a measured CPU or GPU temperature at or above this for <see cref="SustainedHeatMinutes"/>.</summary>
    public double SustainedHeatThreshold { get; set; } = 80;
    public int SustainedHeatMinutes { get; set; } = 10;
    public double TemperatureAlertThreshold { get; set; } = 85;
    /// <summary>Set once <see cref="TemperatureAlertThreshold"/> has been migrated to separate CPU/GPU limits.</summary>
    public bool TempThresholdsMigrated { get; set; }
    /// <summary>Gaming capsule &amp; alert temperature thresholds (°C): orange from Warm, red/alert from Hot (measured readings only).</summary>
    public double CpuTempWarmThreshold { get; set; } = MochiDock.Core.SettingsValidation.DefaultCpuTempWarm;
    public double CpuTempHotThreshold { get; set; } = MochiDock.Core.SettingsValidation.DefaultCpuTempHot;
    public double GpuTempWarmThreshold { get; set; } = MochiDock.Core.SettingsValidation.DefaultGpuTempWarm;
    public double GpuTempHotThreshold { get; set; } = MochiDock.Core.SettingsValidation.DefaultGpuTempHot;

    // Weather
    public string WeatherCity { get; set; } = "Tokyo";
    /// <summary>Draw the mascot in the capsule, the expanded header and the notice capsules. Off gives a plain pill; the Desktop Companion has its own switch.</summary>
    public bool ShowMascot { get; set; } = true;
    /// <summary>Mochi shows more faces (angry, hot, freezing, dizzy, drained) for overdue items, temperature, load and battery.</summary>
    public bool ExpressiveMochi { get; set; } = true;
    /// <summary>Use a calm soft bounce instead of the whirlwind spin when Mochi changes expression.</summary>
    public bool CalmMascotTransitions { get; set; } = false;
    /// <summary>Opt-in: drive Mochi's Music bounce from the default audio output's peak meter while music plays (off while gaming or hidden).</summary>
    public bool AudioReactiveMascot { get; set; } = false;
    /// <summary>Floating Desktop Companion mascot window.</summary>
    public bool EnableDesktopCompanion { get; set; } = false;
    public double? CompanionLeft { get; set; } = null;
    public double? CompanionTop { get; set; } = null;
    public string CompanionSize { get; set; } = "Medium";
    public bool CompanionLockPosition { get; set; } = false;
    public bool CompanionSpeechBubbles { get; set; } = true;
    /// <summary>The user's birthday as "MM-dd" (empty: none). Mochi wears a party hat all day.</summary>
    public string BirthdayMonthDay { get; set; } = "";
    /// <summary>User-assigned mascot status badges keyed by calendar event title (trimmed, case-insensitive) or calendar name.</summary>
    public Dictionary<string, string> CalendarTitleActivities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> CalendarFeedActivities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool ShowWeatherInCapsule { get; set; } = true;
    /// <summary>A short capsule notice when rain, snow or a thunderstorm is expected within the hour.</summary>
    public bool RainSoonNotice { get; set; } = true;
    /// <summary>A capsule notice when the UV index or the air quality index is high.</summary>
    public bool AirAndUvNotice { get; set; }
    /// <summary>Warn in the capsule when the internet connection is lost, comes back or keeps timing out. The ping hosts do the probing, only while this is on.</summary>
    public bool NetworkStatusAlerts { get; set; } = true;
    /// <summary>Resting capsule with weather: "EqualEdges" (clock exactly centred, Mochi and the weather at the edges) or "EvenSpacing" (the same space before, between and after the three items). "EqualGaps" from an earlier build reads as EvenSpacing.</summary>
    public string CapsuleClockLayout { get; set; } = "EqualEdges";
    /// <summary>How dates are shown: "Automatic" (Windows region), "YearFirst" (2026/11/19 木), "DayFirst", "MonthFirst" or "Iso". See <see cref="MochiDock.Core.DateDisplay"/>.</summary>
    public string DateFormat { get; set; } = "Automatic";

    // Feature Tabs Visibility & Order (Header Bar)
    public List<string> HeaderTabOrder { get; set; } = new(MochiDock.Core.HeaderTabOrder.DefaultOrderNames);
    public bool ShowStatsTab { get; set; } = true;
    public bool ShowWeatherTab { get; set; } = true;
    public bool ShowPomodoroTab { get; set; } = false;
    /// <summary>Set once the former Tasks tab was merged into Today (see <see cref="MigrateTasksTab"/>).</summary>
    public bool TasksTabMerged { get; set; }
    public bool ShowFileShelfTab { get; set; } = false;
    public bool ShowClipboardTab { get; set; } = false;
    public bool PersistPinnedClipboard { get; set; } = false;
    /// <summary>List copied images in the Clipboard card too (in memory only).</summary>
    public bool KeepClipboardImages { get; set; }

    // Lyrics & Pronunciation
    public bool ShowLyricsPronunciation { get; set; } = true;
    public bool ShowLyricsFurigana { get; set; } = true;
    // Lyric timing shift in milliseconds; positive = lines appear earlier. Clamped to +/-5000 on load.
    public int LyricsOffsetMs { get; set; } = 0;
    // Fetch and show synced lyrics; turning it off also stops lyric lookups.
    public bool EnableSyncedLyrics { get; set; } = true;
    // Short UI sounds (notification pop, mascot). Prayer audio has its own Tone / Silent setting.
    public bool EnableSounds { get; set; } = true;
    // Level of those sounds in percent, on top of the Windows volume mixer. Clamped to 0-100 on load.
    public int NotificationVolume { get; set; } = 100;
    /// <summary>A new notification shows in the capsule for a few seconds, then settles into a small bubble until it is read or cleared.</summary>
    public bool AutoSettleNotifications { get; set; } = true;

    // Prayer Times
    public bool EnablePrayerTimes { get; set; } = false;
    /// <summary>The optional log of the five daily prayers in the Prayer tab.</summary>
    public bool EnablePrayerLog { get; set; } = false;
    /// <summary>The Ramadan and qadha fasting tracker in the Prayer tab and the Today calendar.</summary>
    public bool EnableFastingTracker { get; set; } = false;
    /// <summary>A capsule notice after Isha when the next day has a planned fast.</summary>
    public bool EnableFastingReminder { get; set; } = true;
    /// <summary>Minutes before imsak for a notice on Ramadan mornings; 0 is off.</summary>
    public int ImsakReminderMinutes { get; set; }
    public string PrayerCalculationMethod { get; set; } = "Kemenag"; // "Kemenag", "MWL", "ISNA", "Egypt", "UmmAlQura"
    public bool EnableAdhanAudio { get; set; } = false;
    public string PrayerAudioWavPath { get; set; } = "";
    public int PrayerAudioVersion { get; set; }
    public int PrayerAudioVolume { get; set; } = MochiDock.Core.PrayerTime.DefaultVolumePercent;
    public string PrayerSoundMode { get; set; } = "Tone"; // "Adzan", "Tone", "Silent"
    public bool EnablePrayerPreNotification { get; set; } = true;
    public bool ShowPrayerInCapsule { get; set; } = true;

    // Calendar Holidays
    public bool ShowJapanHolidays { get; set; } = false;
    public bool ShowIndonesiaHolidays { get; set; } = false;
    /// <summary>Which country counts as local days off when both JP and ID holidays are enabled: "both", "jp", or "id".</summary>
    public string PrimaryHolidayCountry { get; set; } = "both";
    /// <summary>Indonesia's joint leave (cuti bersama) counts as a day off; off because employers may choose not to give it.</summary>
    public bool CountJointLeaveAsDayOff { get; set; } = false;
    /// <summary>The user's own days off, recommended leave days and work days. The list is replaced on a change, never edited in place.</summary>
    public List<MochiDock.Core.MyDay> MyDays { get; set; } = new();
    /// <summary>Tasks that repeat on weekdays skip the user's own days off and come on own work days.</summary>
    public bool WeekdayTasksFollowMyDays { get; set; } = false;
    /// <summary>The shared folder that links MyDays with other PCs; empty is off.</summary>
    public string MyDaysFolder { get; set; } = "";
    /// <summary>The groups of settings this PC shares through <see cref="MyDaysFolder"/> (<see cref="MochiDock.Core.LinkGroups"/>).</summary>
    public List<string> LinkedGroups { get; set; } = new();
    /// <summary>Takes text a phone sent into <see cref="MyDaysFolder"/>, and sends copied text there ("Send to phone").</summary>
    public bool EnableClipboardLink { get; set; }
    /// <summary>The city of the second clock in the Today card, one of SecondClock.Cities; empty is off.</summary>
    public string SecondClockCity { get; set; } = "";
    /// <summary>The Log page of the Today card: lines the user writes for a day, and the tasks finished on it.</summary>
    public bool EnableDayLog { get; set; } = false;
    /// <summary>The World clock page of the Today card.</summary>
    public bool EnableWorldClock { get; set; } = false;
    /// <summary>Its cities below the user's own time, at most WorldClock.MaxCities.</summary>
    public List<MochiDock.Core.WorldClockCity> WorldClockCities { get; set; } = new();
    /// <summary>Days after which finished tasks are removed; 0 keeps them.</summary>
    public int RemoveFinishedTasksAfterDays { get; set; }
    public bool WeekStartsOnMonday { get; set; } = false;
    public bool DownloadAudioFormat { get; set; } = false;
    public string DownloadDirectory { get; set; } = "";

    /// <summary>
    /// One-time migration: WhatsApp became opt-in. Someone who already linked a device (local session data) or uses a remote server
    /// keeps it on; everyone else starts with it off.
    /// </summary>
    public void MigrateWhatsAppOptIn(bool hadGowaSession)
    {
        if (WhatsAppOptInMigrated) return;
        WhatsAppOptInMigrated = true;
        if (hadGowaSession || string.Equals(GowaMode, "Remote", StringComparison.OrdinalIgnoreCase)) EnableWhatsApp = true;
    }

    /// <summary>
    /// One-time migration: the Tasks tab is now part of Today. Someone who had the Tasks tab on (it was on by default) keeps a tab
    /// with their tasks by turning Today on; someone who had hidden it is left alone. The old key is dropped from the unknown-field bag.
    /// </summary>
    public void MigrateTasksTab()
    {
        if (TasksTabMerged) return;
        TasksTabMerged = true;
        bool hadTasksTab = true;
        if (ExtensionData != null && ExtensionData.TryGetValue("ShowTasksTab", out var old))
        {
            hadTasksTab = old.ValueKind != System.Text.Json.JsonValueKind.False;
            ExtensionData.Remove("ShowTasksTab");
        }
        if (hadTasksTab) ShowTodayTab = true;
    }

    /// <summary>
    /// One-time migration from coarse taskbar block switches (TaskbarShowSystem, TaskbarShowMemoryDisk, TaskbarShowNetwork, TaskbarShowWeather)
    /// to per-item checkboxes. Drops the legacy keys from the unknown-field bag.
    /// </summary>
    public void MigrateTaskbarItems()
    {
        if (TaskbarItemsMigrated) return;
        TaskbarItemsMigrated = true;
        if (ExtensionData == null) return;

        bool TakeFlag(string key)
        {
            if (!ExtensionData.TryGetValue(key, out var val)) return false;
            ExtensionData.Remove(key);
            return val.ValueKind == System.Text.Json.JsonValueKind.True;
        }

        if (TakeFlag("TaskbarShowSystem"))
            TaskbarShowCpuLoad = TaskbarShowCpuTemp = TaskbarShowGpuLoad = TaskbarShowGpuTemp = true;
        if (TakeFlag("TaskbarShowMemoryDisk"))
            TaskbarShowMemory = TaskbarShowDisk = true;
        if (TakeFlag("TaskbarShowNetwork"))
            TaskbarShowUpload = TaskbarShowDownload = true;
        if (TakeFlag("TaskbarShowWeather"))
            TaskbarShowWeatherTemp = TaskbarShowWeatherWind = true;
    }

    /// <summary>
    /// One-time migration from the old single <see cref="TemperatureAlertThreshold"/> to per-component CPU/GPU limits.
    /// Legacy files with a non-default threshold apply it as both Red limits while fresh installs keep the separate defaults.
    /// </summary>
    public void MigrateTempThresholds()
    {
        if (TempThresholdsMigrated) return;
        TempThresholdsMigrated = true;
        var migrated = MochiDock.Core.SettingsValidation.MigrateLegacyTempThresholds(
            TemperatureAlertThreshold, CpuTempWarmThreshold, CpuTempHotThreshold, GpuTempWarmThreshold, GpuTempHotThreshold);
        CpuTempWarmThreshold = migrated.CpuWarm;
        CpuTempHotThreshold = migrated.CpuHot;
        GpuTempWarmThreshold = migrated.GpuWarm;
        GpuTempHotThreshold = migrated.GpuHot;
    }

    /// <summary>
    /// Coalesces null collections/strings (e.g. from hand-edited or imported JSON) and clamps out-of-range values
    /// so startup and runtime consumers never fail on missing or null fields.
    /// </summary>
    public void Normalize()
    {
        DownloadDirectory ??= "";
        AgentIndicatorStyle = MochiDock.Core.AgentsBubble.ParseStyle(AgentIndicatorStyle).ToString();
        PowerComponents ??= new();
        PowerComponents.RemoveAll(p => p is null);
        HiddenDeviceBatteryKeys ??= new();
        HiddenDeviceBatteryKeys.RemoveAll(string.IsNullOrWhiteSpace);

        TaskbarBlockOrder ??= new(MochiDock.Core.TaskbarReadouts.DefaultOrderNames);
        TaskbarBlockOrder.RemoveAll(string.IsNullOrWhiteSpace);
        HeaderTabOrder = MochiDock.Core.HeaderTabOrder.NormalizeOrder(HeaderTabOrder).Select(t => t.ToString()).ToList();
        TaskbarBlockZones = TaskbarBlockZones is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(TaskbarBlockZones.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        HiddenAiProviders ??= new();
        MascotAccessory ??= "";
        Countdowns ??= new();
        GameShortcuts = MochiDock.Core.GameShortcuts.Normalize(GameShortcuts);
        Countdowns.RemoveAll(c => c is null);
        Habits ??= new();
        if (!MochiDock.Core.TimeInput.TryParse(HabitReminderTime, out _)) HabitReminderTime = MochiDock.Core.HabitReminder.DefaultTime;
        Habits.RemoveAll(h => h is null);
        HiddenAiProviders.RemoveAll(string.IsNullOrWhiteSpace);

        FxPairs = MochiDock.Core.FxPairPolicy.Normalize(FxPairs).ToList();
        FxAlerts = MochiDock.Core.FxAlerts.Clean(FxAlerts, FxPairs);
        LowDiskToldOn ??= new();
        BrightnessPresets = MochiDock.Core.BrightnessPresets.Normalize(BrightnessPresets);
        DeskScenes = MochiDock.Models.DeskScenes.Normalize(DeskScenes);

        GameProfiles ??= new();
        GameProfiles.RemoveAll(p => p is null);

        NotGameProcesses ??= new();
        NotGameProcesses.RemoveAll(string.IsNullOrWhiteSpace);

        TaskbarMonitorModes ??= new(StringComparer.OrdinalIgnoreCase);

        WindowSizePresets ??= MochiDock.Core.WindowSizing.Defaults();
        WindowSizePresets.RemoveAll(p => p is null);

        GamingAllowList ??= new();
        GamingAllowList.RemoveAll(e => e is null);

        AudioCycleDeviceIds ??= new();
        AudioCycleDeviceIds.RemoveAll(string.IsNullOrWhiteSpace);

        OutlookTrackedFolders ??= new();
        OutlookTrackedFolders.RemoveAll(string.IsNullOrWhiteSpace);

        ImapAccounts ??= new();
        ImapAccounts.RemoveAll(a => a is null);
        foreach (var account in ImapAccounts)
        {
            account.Address = (account.Address ?? "").Trim();
            account.Host = (account.Host ?? "").Trim();
        }

        MutedWhatsAppChatJids ??= new();
        MutedWhatsAppChatJids.RemoveAll(string.IsNullOrWhiteSpace);
        WhatsAppAllowedGroups ??= new();
        WhatsAppAllowedGroups.RemoveAll(string.IsNullOrWhiteSpace);

        WhatsAppChatNames = WhatsAppChatNames is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(WhatsAppChatNames.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        WhatsAppAccountAliases = WhatsAppAccountAliases is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(WhatsAppAccountAliases.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        WatchedApps ??= new();
        WatchedApps.RemoveAll(a => a is null);

        CalendarTitleActivities = CalendarTitleActivities is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(CalendarTitleActivities.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        CalendarFeedActivities = CalendarFeedActivities is null
            ? new(StringComparer.OrdinalIgnoreCase)
            : new(CalendarFeedActivities.Where(kv => !string.IsNullOrWhiteSpace(kv.Key) && kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

        TaskbarMonitor ??= "";
        TaskbarPlacement ??= "LeftOfTray";
        TaskbarFontFamily ??= "";
        TaskbarLabelColor ??= "";
        TaskbarValueColor ??= "";
        TaskbarNetworkArrows ??= "Arrow";
        TaskbarNetworkUnit ??= "Bytes";
        TaskbarBatteryLayout ??= "Auto";
        TaskbarPrayerDisplay ??= "TimeAndRemaining";
        TaskbarPrayerAlertStyle = MochiDock.Core.TaskbarStyle.FormatPrayerAlertStyle(MochiDock.Core.TaskbarStyle.ParsePrayerAlertStyle(TaskbarPrayerAlertStyle));
        TaskbarPrayerAlternateSeconds = MochiDock.Core.TaskbarStyle.ClampPrayerAlternateSeconds(TaskbarPrayerAlternateSeconds);
        TaskbarWeatherIcon ??= "Emoji";
        TargetMonitor ??= "";
        DockStyle = string.IsNullOrWhiteSpace(DockStyle) ? "Floating" : DockStyle;
        DockVisibilityMode = string.IsNullOrWhiteSpace(DockVisibilityMode) ? "Always" : DockVisibilityMode;
        PerformanceMode = MochiDock.Core.PerformancePolicy.ParseMode(PerformanceMode).ToString();
        ActiveSystemModule = string.IsNullOrWhiteSpace(ActiveSystemModule) ? "CPU" : ActiveSystemModule;
        LastActiveCardType = string.IsNullOrWhiteSpace(LastActiveCardType) ? "Media" : LastActiveCardType;
        FxHistorySpan = string.IsNullOrWhiteSpace(FxHistorySpan) ? "7D" : FxHistorySpan;
        PreferredGamingResolution ??= "";
        PingHost = string.IsNullOrWhiteSpace(PingHost) ? "1.1.1.1" : PingHost;
        PingBackupHosts ??= "8.8.8.8, 9.9.9.9";
        PubgPlayerName ??= "";
        RiotLeagueIconPath ??= "";
        RiotValorantIconPath ??= "";
        PubgPlatform = string.IsNullOrWhiteSpace(PubgPlatform) ? "steam" : PubgPlatform;
        ResolutionHotkey = string.IsNullOrWhiteSpace(ResolutionHotkey) ? "Ctrl+Alt+R" : ResolutionHotkey;
        WindowFlipHotkey = string.IsNullOrWhiteSpace(WindowFlipHotkey) ? MochiDock.Core.WindowSizing.DefaultFlipHotkey : WindowFlipHotkey;
        HiddenReminderFallback = string.IsNullOrWhiteSpace(HiddenReminderFallback) ? "SoundAndNotification" : HiddenReminderFallback;
        PrivacyScreenHotkey = string.IsNullOrWhiteSpace(PrivacyScreenHotkey) ? MochiDock.Core.PrivacyScreenPolicy.DefaultHotkey : PrivacyScreenHotkey;
        PrivacyScreenPinHash ??= "";
        PrivacyScreenSize = MochiDock.Core.PrivacyScreenPolicy.NormalizeSize(PrivacyScreenSize);
        PrivacyScreenOtherDisplays = MochiDock.Core.OtherDisplays.NormalizeMode(PrivacyScreenOtherDisplays);
        PrivacyScreenNotificationDetail = MochiDock.Core.PrivacyScreenPolicy.NormalizeNotificationDetail(PrivacyScreenNotificationDetail);
        AudioSwitchHotkey = string.IsNullOrWhiteSpace(AudioSwitchHotkey) ? MochiDock.Core.AudioMixer.DefaultSwitchHotkey : AudioSwitchHotkey;
        ControlCenterHotkey = string.IsNullOrWhiteSpace(ControlCenterHotkey) ? MochiDock.Core.AppVolumePolicy.DefaultControlCenterHotkey : ControlCenterHotkey;
        PinnedAppVolumes = MochiDock.Core.AppVolumePolicy.NormalizeLocks(PinnedAppVolumes);
        QuickAddTaskHotkey = string.IsNullOrWhiteSpace(QuickAddTaskHotkey) ? MochiDock.Core.CommandInput.DefaultHotkey : QuickAddTaskHotkey;
        ClipboardPickerHotkey = string.IsNullOrWhiteSpace(ClipboardPickerHotkey) ? MochiDock.Core.ClipboardPolicy.DefaultPickerHotkey : ClipboardPickerHotkey;
        MicMuteHotkey = string.IsNullOrWhiteSpace(MicMuteHotkey) ? MochiDock.Core.MicMute.DefaultHotkey : MicMuteHotkey;
        ScreenTextHotkey = string.IsNullOrWhiteSpace(ScreenTextHotkey) ? MochiDock.Core.ScreenSelection.DefaultHotkey : ScreenTextHotkey;
        ColorPickerHotkey = string.IsNullOrWhiteSpace(ColorPickerHotkey) ? MochiDock.Core.ScreenColor.DefaultHotkey : ColorPickerHotkey;
        LastAnnouncedUpdate ??= "";
        DismissedUpdateVersion ??= "";
        LastSeenVersion ??= "";
        MascotMouths = MochiDock.Core.MascotMouthPolicy.Normalize(MascotMouths);
        GowaMode = string.IsNullOrWhiteSpace(GowaMode) ? "Local" : GowaMode;
        RemoteGowaUrl ??= "";
        RemoteWebhookToken ??= "";
        QuietHoursStart = string.IsNullOrWhiteSpace(QuietHoursStart) ? "22:00" : QuietHoursStart;
        QuietHoursEnd = string.IsNullOrWhiteSpace(QuietHoursEnd) ? "07:00" : QuietHoursEnd;
        StatsChartSpan = string.IsNullOrWhiteSpace(StatsChartSpan) ? "2m" : StatsChartSpan;
        WeatherCity = string.IsNullOrWhiteSpace(WeatherCity) ? "Tokyo" : WeatherCity;
        CompanionSize = string.IsNullOrWhiteSpace(CompanionSize) ? "Medium" : CompanionSize;
        BirthdayMonthDay ??= "";
        CapsuleClockLayout = string.IsNullOrWhiteSpace(CapsuleClockLayout) ? "EqualEdges" : CapsuleClockLayout;
        DateFormat = string.IsNullOrWhiteSpace(DateFormat) ? "Automatic" : DateFormat;
        PrayerCalculationMethod = string.IsNullOrWhiteSpace(PrayerCalculationMethod) ? "Kemenag" : PrayerCalculationMethod;
        PrayerAudioWavPath ??= "";
        PrayerAudioVolume = MochiDock.Core.PrayerTime.ClampVolumePercent(PrayerAudioVolume);
        NotificationVolume = Math.Clamp(NotificationVolume, 0, 100);
        VolumeScrollStep = MochiDock.Core.AudioMixer.NormalizeVolumeScrollStep(VolumeScrollStep);
        PrayerSoundMode ??= "Tone";
        ImsakReminderMinutes = MochiDock.Core.RamadanClock.NormalizeReminder(ImsakReminderMinutes);
        SecondClockCity = MochiDock.Core.SecondClock.Normalize(SecondClockCity);
        WorldClockCities = MochiDock.Core.WorldClock.Clean(WorldClockCities);
        RemoveFinishedTasksAfterDays = MochiDock.Core.FinishedTasks.NormalizeDays(RemoveFinishedTasksAfterDays);
        PrimaryHolidayCountry = MochiDock.Core.HolidayEngine.NormalizePrimaryCountry(PrimaryHolidayCountry);
        MyDays = MochiDock.Core.MyDays.Clean(MyDays, DateTimeOffset.UtcNow);
        MyDaysFolder ??= "";
        LinkedGroups = MochiDock.Core.LinkGroups.Clean(LinkedGroups);

        InterfaceScalePercent = MochiDock.Core.SettingsValidation.ClampInterfaceScale(InterfaceScalePercent);
        OledDimAfterMinutes = MochiDock.Core.OledCarePolicy.NormalizeDimAfterMinutes(OledDimAfterMinutes);
        if (!double.IsFinite(TopMargin)) TopMargin = 4;
        else TopMargin = Math.Clamp(TopMargin, MochiDock.Core.SettingsValidation.TopMarginMin, MochiDock.Core.SettingsValidation.TopMarginMax);
        if (!double.IsFinite(GamingTopOffset)) GamingTopOffset = DefaultGamingTopOffset;
        if (!double.IsFinite(CapsuleScrollSpeed) || CapsuleScrollSpeed <= 0) CapsuleScrollSpeed = 35;
        CpuAlertThreshold = MochiDock.Core.SettingsValidation.ClampCpuGpuThreshold(CpuAlertThreshold);
        GpuAlertThreshold = MochiDock.Core.SettingsValidation.ClampCpuGpuThreshold(GpuAlertThreshold);
        TemperatureAlertThreshold = MochiDock.Core.SettingsValidation.ClampTemperatureThreshold(TemperatureAlertThreshold);
        AgendaReminderLeadMinutes = MochiDock.Core.SettingsValidation.NormalizeReminderLead(AgendaReminderLeadMinutes);
        if (ScriptWpm <= 0) ScriptWpm = MochiDock.Core.ScriptReaderEngine.DefaultWpm;
        if (!MochiDock.Core.SettingsValidation.IsValidPort(GowaPort)) GowaPort = 3099;
        if (!MochiDock.Core.SettingsValidation.IsValidPort(WebhookPort)) WebhookPort = 47823;
    }
}
