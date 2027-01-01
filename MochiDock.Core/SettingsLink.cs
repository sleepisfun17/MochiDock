using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MochiDock.Core;

/// <summary>A group of settings that PCs can share, or of <see cref="LinkRecords"/> (no keys). <see cref="Default"/>: ticked when the user links for the first time.</summary>
public sealed record LinkGroup(string Id, string Name, bool Default, IReadOnlyList<string> Keys);

/// <summary>Which settings PCs share, and which stay on each PC. Every property of AppSettings is in exactly one place (tested).</summary>
public static class LinkGroups
{
    public static IReadOnlyList<LinkGroup> All { get; } =
    [
        new("look", "Look", true,
        [
            "CapsuleTheme", "Mascot", "MascotBadgeStyle", "ShowCatMouth", "MascotMouths", "MascotAccessory", "ShowMascot", "ExpressiveMochi",
            "CalmMascotTransitions", "AudioReactiveMascot", "BirthdayMonthDay", "DockStyle", "DockVisibilityMode", "CapsuleClockLayout", "CapsuleScrollSpeed", "AgentIndicatorStyle", "ShowAgentStatusInCapsule",
            "DateFormat", "ShowWeatherInCapsule", "ShowPrayerInCapsule", "ShowLyricsPronunciation", "ShowLyricsFurigana", "EnableSyncedLyrics",
            "PrivacyScreenPureBlack", "PrivacyScreenSize", "PrivacyScreenNotificationDetail", "PrivacyScreenShowWhatsApp", "PrivacyScreenShowEmail",
            "PrivacyScreenShowDiscord", "PrivacyScreenShowApps", "PrivacyScreenShowMedia", "PrivacyScreenShowWeather", "PrivacyScreenShowNextPrayer", "PrivacyScreenShowNextMeeting",
        ]),
        new("tabs", "Tabs", true,
        [
            "HeaderTabOrder", "ShowStatsTab", "ShowWeatherTab", "ShowPomodoroTab", "ShowTodayTab", "ShowFxRatesTab", "ShowAiUsageTab", "ShowScriptTab", "ShowDownloadsTab",
            "ShowCountdownsTab", "ShowWeekTab", "ShowRoomTab", "ShowGamesTab", "ShowQuickControlsTab", "ShowFileShelfTab", "ShowClipboardTab",
        ]),
        new("taskbar", "Taskbar", true, [.. SettingsTransfer.TaskbarKeys, "TaskbarShowAiUsage", "TaskbarAiMonoIcons"]),
        new("notifications", "Notifications", true,
        [
            "MuteEmail", "MuteDiscord", "MuteApps", "MuteWhatsApp", "WatchAllApps", "WatchedApps", "FilterAds", "IgnoreArchivedChats", "MuteAllWhatsAppGroups",
            "AutoExpandNotificationsOnArrival", "AutoSettleNotifications", "EnableSounds", "QuietHoursEnabled", "QuietHoursStart", "QuietHoursEnd",
            "AutoQuietDuringMeetings", "AutoQuietDuringFocus", "AutoQuietDuringFullScreen", "ShowQuietSummary", "EnableGamingDnd", "EnableOvernightGreeting",
            "ShowMeetingCountdown", "EnableAgendaReminders", "AgendaReminderLeadMinutes", "HiddenReminderFallback", "RemindOverdueTasks", "BreakReminderMinutes",
            "WeekReviewNotice", "EnableHabitReminder", "HabitReminderTime", "RainSoonNotice", "AirAndUvNotice", "NetworkStatusAlerts", "EnablePowerAlerts",
            "EnableHardwareAlerts", "LowDiskNotice", "EnableAiUsageAlerts", "EnableGameSessionSummary",
        ]),
        new("calendar", "Calendar and prayer", true,
        [
            "ShowJapanHolidays", "ShowIndonesiaHolidays", "PrimaryHolidayCountry", "CountJointLeaveAsDayOff", "WeekdayTasksFollowMyDays", "WeekStartsOnMonday",
            "CalendarTitleActivities", "SecondClockCity", "EnableWorldClock", "WorldClockCities", "EnableDayLog", "EnablePrayerTimes", "EnablePrayerLog", "PrayerCalculationMethod",
            "EnablePrayerPreNotification", "EnableFastingTracker", "EnableFastingReminder", "ImsakReminderMinutes",
        ]),
        new("lists", "Lists", true,
        [
            "Countdowns", "Habits", "CountdownNextHoliday", "CountdownBirthday", "FxPairs", "FxAlerts", "FocusMinutes", "LongFocusMinutes", "FocusBreakMinutes",
            "AutoStartFocusBreak", "RemoveFinishedTasksAfterDays", "ScriptWpm",
        ]),
        new(LinkRecords.Ticks, "Habit ticks", true, []),
        // Off until chosen: the text of the tasks can be read in the shared folder.
        new(LinkRecords.Tasks, "Tasks", false, []),
        // Off until chosen: personal, and these were only on the PC before.
        new(LinkRecords.Fasting, "Fasting records", false, []),
        new(LinkRecords.Prayers, "Prayer records", false, []),
        // Off until chosen: what was written down can be read in the shared folder.
        new(LinkRecords.DayLog, "Day log entries", false, []),
        new("shortcuts", "Shortcuts", true,
        [
            "EnableResolutionHotkey", "ResolutionHotkey", "EnableWindowSizeShortcuts", "WindowSizePresets", "EnableWindowFlip", "WindowFlipHotkey",
            "EnablePrivacyScreenHotkey", "PrivacyScreenHotkey", "EnableAudioSwitchHotkey", "AudioSwitchHotkey", "EnableQuickAddTaskHotkey", "QuickAddTaskHotkey",
            "EnableMicMuteHotkey", "MicMuteHotkey", "ShowMicMutedIcon", "EnableScreenTextHotkey", "ScreenTextHotkey", "EnableColorPickerHotkey", "ColorPickerHotkey",
            "EnableClipboardPickerHotkey", "ClipboardPickerHotkey", "EnableControlCenterHotkey", "ControlCenterHotkey",
        ]),
        // Off until chosen: these hold names and phone numbers. "Only listed" goes with its lists, or a PC without them would hear nobody.
        new("chats", "WhatsApp chats", false,
        [
            "MutedWhatsAppChatJids", "WhatsAppOnlyListedGroups", "WhatsAppAllowedGroups", "WhatsAppOnlyListedPeople", "WhatsAppChatNames", "WhatsAppAccountAliases",
        ]),
    ];

    /// <summary>Settings that are not shared, besides <see cref="SettingsTransfer.LocalOnlyKeys"/>.</summary>
    public static IReadOnlyList<string> StayHere { get; } =
    [
        // Follows where the PC is; the sound too: silent at work, the adhan at home.
        "WeatherCity", "PrayerSoundMode",
        // Accounts, their folders and servers.
        "EnableWhatsApp", "GowaMode", "RemoteGowaUrl", "ImapAccounts", "EnableOutlookMail", "OutlookOnlyListedFolders", "OutlookTrackedFolders", "CalendarFeedActivities",
        // Hardware, screens and what is installed.
        "InterfaceScalePercent", "TaskbarMonitorModes", "OledCareEnabled", "OledDimAfterMinutes", "OledCareTaskbar", "EnableDeviceBatteries", "EnablePowerLogging",
        "BrightnessPresets", "LowDiskLimitGb", "EnableGpuHardwareSensors", "CpuAlertThreshold", "GpuAlertThreshold", "SustainedHeatThreshold", "SustainedHeatMinutes",
        "TemperatureAlertThreshold", "CpuTempWarmThreshold", "CpuTempHotThreshold", "GpuTempWarmThreshold", "GpuTempHotThreshold", "RecordStatsHistory",
        "PrayerAudioVolume", "NotificationVolume", "VolumeScrollStep", "LyricsOffsetMs", "EnableDesktopCompanion", "CompanionSize", "CompanionLockPosition", "CompanionSpeechBubbles", "AgentsBubbleOnCompanion", "PingHost", "PingBackupHosts",
        // Games.
        "GameShortcuts", "IsHardwareGamingMode", "GameOverlayReadoutPeeks", "EnableGamingClickThrough", "ShowPingInGameCapsule", "EnableLolMatchStats", "EnablePubgStats",
        "PubgPlayerName", "PubgPlatform", "GameProfiles", "NotGameProcesses", "EnableRiotSwitcher", "RiotLeagueIconPath", "RiotValorantIconPath", "GamingAllowList",
        // What this PC shows of itself, keeps on disk or checks.
        "HideInFullscreen", "ExcludeFromScreenCapture", "HiddenAiProviders", "PersistPinnedClipboard", "KeepClipboardImages", "EnableClipboardLink", "DownloadAudioFormat", "CheckForUpdates",
        "ShowControlCenterTrayIcon",
        // Where the user left off, and records of what was done.
        "IsStatsPinnedToCapsule", "ActiveSystemModule", "IsExpandedPinned", "LastActiveCardType", "FxHistorySpan", "StatsChartSpan", "LowDiskToldOn", "OnboardingDismissed",
        "TaskbarItemsMigrated", "WhatsAppOptInMigrated", "TempThresholdsMigrated", "TasksTabMerged", "EnableAdhanAudio", "PrayerAudioVersion", "ExtensionData",
        // Linked in a way of its own (MyDaysLink).
        "MyDays",
    ];

    /// <summary>Lists that are joined entry by entry, with the property that tells their entries apart ("" for a dictionary).</summary>
    static readonly Dictionary<string, string> Joined = new(StringComparer.Ordinal) { ["Countdowns"] = "Id", ["Habits"] = "Id", ["WhatsAppChatNames"] = "" };

    static readonly Dictionary<string, string> GroupOfKey = All.SelectMany(g => g.Keys.Select(k => (k, g.Id))).ToDictionary(x => x.k, x => x.Id, StringComparer.Ordinal);

    /// <summary>The setting an entry belongs to: "Habits/ab12" is part of Habits.</summary>
    public static string Setting(string key) => key.IndexOf('/') is var i and > 0 ? key[..i] : key;
    public static bool IsEntry(string key) => key.Contains('/');

    /// <summary>The group of a setting or entry; null when it is not shared, or a newer version's.</summary>
    public static string? Of(string key) =>
        LinkRecords.Kinds.TryGetValue(Setting(key), out var kind) ? IsEntry(key) ? kind : null :
        Joined.ContainsKey(Setting(key)) == IsEntry(key) && GroupOfKey.TryGetValue(Setting(key), out var group) ? group : null;

    public static List<string> Known(IEnumerable<string?>? ids) => All.Select(g => g.Id).Where(id => ids?.Contains(id) == true).ToList();
    /// <summary>The groups as the user chose them. Ticks belong to the habits, which are in Lists.</summary>
    public static List<string> Clean(IEnumerable<string?>? ids) => Known(ids) is var known && known.Contains("lists") ? known : known.Where(id => id != LinkRecords.Ticks).ToList();

    /// <summary>The settings as texts to compare, the joined lists taken apart.</summary>
    public static Dictionary<string, string> Flatten(IReadOnlyDictionary<string, JsonNode?> settings)
    {
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, node) in settings)
        {
            if (!Joined.TryGetValue(key, out var id)) { if (node != null) flat[key] = node.ToJsonString(); }
            else if (node is JsonObject map) { foreach (var (name, value) in map) if (value != null) flat[$"{key}/{name}"] = value.ToJsonString(); }
            else if (node is JsonArray list) { foreach (var item in list) if (IdOf(item, id) is { } name) flat[$"{key}/{name}"] = item!.ToJsonString(); }
        }
        return flat;
    }

    static string? IdOf(JsonNode? item, string property) =>
        item is JsonObject o && o[property] is JsonValue v && v.TryGetValue<string>(out var id) && id.Length > 0 ? id : null;

    /// <summary>Puts changed settings and entries (null: the entry is gone) back together. Entries keep their place; new ones come last.</summary>
    public static Dictionary<string, JsonNode?> Rebuild(IReadOnlyDictionary<string, JsonNode?> settings, IReadOnlyDictionary<string, string?> changes)
    {
        var result = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var group in changes.GroupBy(c => Setting(c.Key)))
        {
            if (!Joined.TryGetValue(group.Key, out var id)) { result[group.Key] = JsonNode.Parse(group.First().Value!); continue; }
            var entries = group.ToDictionary(c => c.Key[(group.Key.Length + 1)..], c => c.Value, StringComparer.Ordinal);
            settings.TryGetValue(group.Key, out var current);
            if (id.Length == 0)
            {
                var map = current?.DeepClone() as JsonObject ?? new JsonObject();
                foreach (var (name, value) in entries) { map.Remove(name); if (value != null) map[name] = JsonNode.Parse(value); }
                result[group.Key] = map;
                continue;
            }
            var list = new JsonArray();
            foreach (var item in current as JsonArray ?? [])
            {
                if (IdOf(item, id) is { } name && entries.Remove(name, out var value)) { if (value != null) list.Add(JsonNode.Parse(value)); }
                else list.Add(item?.DeepClone());
            }
            foreach (var value in entries.Values) if (value != null) list.Add(JsonNode.Parse(value));
            result[group.Key] = list;
        }
        return result;
    }
}

/// <summary>What one PC shares. A null value is an entry that was deleted.</summary>
public sealed record LinkFile(string Pc, IReadOnlyList<string> Groups, IReadOnlyDictionary<string, (string? Value, long Changed)> Values)
{
    public const string Format = "MochiDock-settings/1";
    public const int MaxBytes = 16 * 1024 * 1024;
    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Tasks and habit ticks have a file of their own, which 0.32.0 does not look at. With "*" for the PC: every PC's.</summary>
    public static string FileName(string pc, bool records = false) => $"MochiDock-{(records ? "records" : "settings")}-{pc}.json";

    public string ToText()
    {
        var values = new JsonObject();
        foreach (var (key, value) in Values.OrderBy(v => v.Key, StringComparer.Ordinal))
            values[key] = new JsonObject { ["Changed"] = value.Changed, ["Value"] = value.Value == null ? null : JsonNode.Parse(value.Value) };
        return new JsonObject { [nameof(Format)] = Format, [nameof(Pc)] = Pc, [nameof(Groups)] = new JsonArray([.. Groups.Select(g => (JsonNode)g)]), [nameof(Values)] = values }.ToJsonString(Readable);
    }

    /// <summary>Null for a file that is not whole yet, or that a newer MochiDock wrote in another format. Settings this version does not know are left out.</summary>
    public static LinkFile? Parse(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject root || Text(root[nameof(Format)]) != Format || Text(root[nameof(Pc)]) is not { } pc ||
                root[nameof(Groups)] is not JsonArray groups || root[nameof(Values)] is not JsonObject values) return null;
            var ids = groups.Select(Text).OfType<string>().ToList();
            var read = new Dictionary<string, (string?, long)>(StringComparer.Ordinal);
            foreach (var (key, node) in values)
            {
                if (LinkGroups.Of(key) is not { } group || !ids.Contains(group) || node is not JsonObject entry ||
                    entry["Changed"] is not JsonValue c || !c.TryGetValue<long>(out long changed) || changed < 0) continue;
                string? value = entry["Value"]?.ToJsonString();
                if (value != null || LinkGroups.IsEntry(key)) read[key] = (value, changed);
            }
            return new LinkFile(pc, ids, read);
        }
        // ArgumentException: the same key twice.
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException) { return null; }
    }

    static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

/// <summary>
/// What this PC knows about the shared settings, kept in a file of its own. A change is found by comparing the settings with
/// <see cref="Entry.Here"/>, so nothing that changes a setting has to know about linking. The newest change of each setting wins.
/// </summary>
public sealed class LinkState
{
    public sealed class Entry
    {
        /// <summary>The shared value; null for a deleted entry.</summary>
        public string? Value { get; set; }
        /// <summary>What the settings here made of it: an older version may keep only the part it knows, which is not a change.</summary>
        public string? Here { get; set; }
        /// <summary>Unix milliseconds. 0: never changed, so any other PC's value is taken.</summary>
        public long Changed { get; set; }
    }

    public List<string> Groups { get; set; } = new();
    public Dictionary<string, Entry> Values { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Goes up when something in here changes, so it is only saved then.</summary>
    [JsonIgnore] public int Version { get; private set; }

    /// <summary>A change from a clock that is wrong by more than this is not believed.</summary>
    static readonly long FarAhead = (long)TimeSpan.FromDays(366).TotalMilliseconds;

    /// <summary>Repairs a state that was read from disk.</summary>
    public LinkState Clean()
    {
        Groups = LinkGroups.Known(Groups);
        Values = (Values ?? new()).Where(v => v.Value != null && LinkGroups.Of(v.Key) is { } g && Groups.Contains(g)).ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        return this;
    }

    /// <summary>
    /// The mark of a group nobody else shares yet. The PC that linked first has the higher one, so when the sync tool is slow and two PCs
    /// both believe they are first, both end up with the settings of the first. Always far below a real change.
    /// </summary>
    static long Seed(DateTimeOffset now) => Math.Max(1, 10_000_000_000 - now.ToUnixTimeSeconds());

    /// <summary>
    /// Starts sharing <paramref name="group"/>. With <paramref name="useOthers"/> the settings of the other PCs are taken where they have
    /// any; entries of joined lists that only this PC has are added to theirs. Otherwise this PC's settings go to the others.
    /// Joining never deletes a task or another record: one that another PC deleted before comes back.
    /// </summary>
    public void Join(string group, IReadOnlyDictionary<string, string> settings, IEnumerable<LinkFile> others, bool useOthers, DateTimeOffset now)
    {
        Leave(group);
        Groups.Add(group);
        Version++;
        bool records = LinkRecords.IsRecord(group);
        var theirs = others.Where(f => f.Groups.Contains(group)).ToList();
        long change = now.ToUnixTimeMilliseconds();
        foreach (var (key, value) in settings.Where(s => LinkGroups.Of(s.Key) == group))
            Values[key] = new Entry
            {
                Value = value, Here = value,
                Changed = theirs.Count == 0 ? Seed(now) : !useOthers || (LinkGroups.IsEntry(key) && !theirs.Any(f => f.Values.TryGetValue(key, out var t) && (!records || t.Value != null)))
                    || records && WorshipLink.KeepsMine(key, value, theirs.Select(f => f.Values.GetValueOrDefault(key).Value).OfType<string>()) ? change : 0,
            };
    }

    public void Leave(string group)
    {
        if (Groups.Remove(group)) Version++;
        Drop(Values.Keys.Where(k => LinkGroups.Of(k) == group));
    }

    /// <summary>Forgets these, without a mark that they were deleted.</summary>
    public void Drop(IEnumerable<string> keys) { foreach (var key in keys.ToList()) if (Values.Remove(key)) Version++; }

    /// <summary>
    /// The file with the values here was lost, or an older copy of it was used: that is no change by the user. Returns what has to change
    /// to bring everything back; call <see cref="Applied"/> after that.
    /// </summary>
    public Dictionary<string, string?> Lost(IReadOnlyDictionary<string, string> settings, Func<string, bool> group)
    {
        var changes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, entry) in Values)
        {
            if (!group(LinkGroups.Of(key)!)) continue;
            entry.Here = settings.GetValueOrDefault(key);
            if (entry.Value != entry.Here) { changes[key] = entry.Value; Version++; }
        }
        return changes;
    }

    /// <summary>Notes what was changed on this PC since the last look.</summary>
    public void Observe(IReadOnlyDictionary<string, string> settings, DateTimeOffset now)
    {
        long time = now.ToUnixTimeMilliseconds();
        foreach (var (key, value) in settings)
        {
            if (LinkGroups.Of(key) is not { } group || !Groups.Contains(group)) continue;
            // A setting that an update brought was not changed by anyone; an entry that is new was added.
            if (!Values.TryGetValue(key, out var known)) { Values[key] = new Entry { Value = value, Here = value, Changed = LinkGroups.IsEntry(key) ? time : 0 }; Version++; }
            else if (known.Here != value) { known.Value = known.Here = value; known.Changed = Math.Max(time, known.Changed + 1); Version++; }
        }
        foreach (var (key, known) in Values)
            if (known.Here != null && LinkGroups.IsEntry(key) && !settings.ContainsKey(key)) { known.Value = known.Here = null; known.Changed = Math.Max(time, known.Changed + 1); Version++; }
    }

    /// <summary>Takes the newer values of the other PCs. Returns what has to change in the settings here; call <see cref="Applied"/> after that.</summary>
    /// <param name="usable">False for a value that cannot be read as its setting; it is left alone.</param>
    public Dictionary<string, string?> Merge(IEnumerable<LinkFile> others, Func<string, string, bool> usable, DateTimeOffset now)
    {
        long limit = now.ToUnixTimeMilliseconds() + FarAhead;
        var changes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var file in others)
            foreach (var (key, theirs) in file.Values)
            {
                if (theirs.Changed > limit || LinkGroups.Of(key) is not { } group || !Groups.Contains(group)) continue;
                Values.TryGetValue(key, out var mine);
                // The same moment: every PC picks the same one of the two.
                if (mine != null && (theirs.Changed < mine.Changed || theirs.Changed == mine.Changed &&
                    (theirs.Changed == 0 || string.CompareOrdinal(theirs.Value, mine.Value) <= 0))) continue;
                if (theirs.Value != null && !usable(key, theirs.Value)) continue;
                if (mine == null) Values[key] = mine = new Entry();
                (mine.Value, mine.Changed) = theirs;
                Version++;
                if (mine.Value != mine.Here) changes[key] = mine.Value; else changes.Remove(key);
            }
        return changes;
    }

    /// <summary>Remembers how the changes from <see cref="Merge"/> look in the settings now.</summary>
    public void Applied(IEnumerable<string> changed, IReadOnlyDictionary<string, string> settings)
    {
        foreach (var key in changed) if (Values.TryGetValue(key, out var entry)) entry.Here = settings.GetValueOrDefault(key);
    }

    public LinkFile ToFile(string pc) => new(pc, Groups, Values.ToDictionary(v => v.Key, v => (v.Value.Value, v.Value.Changed), StringComparer.Ordinal));
}
