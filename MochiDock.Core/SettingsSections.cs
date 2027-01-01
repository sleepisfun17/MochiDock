using System;
using System.Collections.Generic;
using System.Linq;

namespace MochiDock.Core;

/// <summary>One entry of the Advanced Settings sidebar.</summary>
public sealed record SettingsSection(string Id, string Title, string Description, string Group, string Keywords = "");

/// <summary>Sidebar sections of the Advanced Settings window: ids, titles, order and deep-link targets.</summary>
public static class SettingsSections
{
    public const string Home = "home";
    public const string Privacy = "privacy";
    public const string Shortcuts = "shortcuts";
    public const string Capsule = "capsule";
    public const string OtherApps = "apps";
    public const string Appearance = "appearance";
    public const string Mascot = "mascot";
    public const string Tabs = "tabs";
    public const string Scenes = "scenes";
    public const string Taskbar = "taskbar";
    public const string Notifications = "notifications";
    public const string WhatsApp = "whatsapp";
    public const string Email = "email";
    public const string Location = "location";
    public const string Calendar = "calendar";
    public const string Music = "music";
    public const string Gaming = "gaming";
    public const string Display = "display";
    public const string Hardware = "hardware";
    public const string AiUsage = "ai";
    public const string Health = "health";
    public const string WhatsNew = "whats-new";
    public const string Data = "data";

    /// <summary>Sidebar group headings, in order. Sections of one group are listed together in <see cref="All"/>.</summary>
    public const string GroupDock = "Look",
        GroupMessaging = "Alerts",
        GroupDaily = "Daily",
        GroupPerformance = "PC",
        GroupPrivacy = "Privacy",
        GroupSystem = "System";

    /// <summary>Sidebar order, top to bottom.</summary>
    public static IReadOnlyList<SettingsSection> All { get; } = new SettingsSection[]
    {
        new(Home, "Home", "Everyday settings and shortcuts to every area.", GroupDock,
            "home quick start everyday theme dock style visibility startup start with windows notification sounds do not disturb gaming pin stats search"),
        new(Appearance, "Theme & Dock", "Startup, theme, dock style and visibility, interface size, position and date format.", GroupDock,
            "startup start with windows boot sign in elevated scheduled task theme dark matcha hojicha kuro night penguin pengu dock style floating notch scale size zoom interface top margin distance edge position left centre center right visibility always visible autohide auto-hide maximised maximized mascot only minimal dot date format regional"),
        new(Capsule, "Capsule", "What the collapsed capsule shows besides the clock, and its layout.", GroupDock,
            "capsule pill collapsed weather prayer next prayer meeting countdown nearest countdowns trip standup join pin stats pinned cpu gpu fps ping gaming capsule clock spacing edges even layout marquee scroll speed"),
        new(Tabs, "Tabs & Modules", "Which tabs the dock shows, their order, FX currency pairs, pinned clipboard items and the focus timer.", GroupDock,
            "tabs modules games media stats performance hardware weather focus timer pomodoro long length break minutes session start itself prayer file shelf clipboard pinned restarts keep copied images pictures screenshots copy text ocr today ai usage script downloads fx rates currency pair swap defaults items more countdowns habits week review room order reorder arrange sort drag control center tray icon volume mixer audio"),
        new(Scenes, "Scenes", "Named presets that change sound, brightness, notifications, the theme and more in one click.", GroupDock,
            "desk scene scenes preset presets profile profiles mode routine coding gaming study standby stand by name icon emoji shortcut hotkey play sound through audio output speakers headset volume level brightness display quiet mode dnd do not disturb snooze change theme mascot start focus timer minutes pomodoro launch open links link programs program apps app website url exe arguments test duplicate reorder"),
        new(Mascot, "Mascot", "Character gallery, status badge style, Desktop companion and expressions.", GroupDock,
            "mochi countdown count down kuro shiro pengu penguin usagi bunny shiba kuma bear minimal eyes only character badge charm speech bubble sticker off preview expressive expression birthday party hat mouth companion desktop companion floating draggable lock position reset size gallery bubbles calm transitions bounce whirlwind spin audio-reactive audio reactive beat music"),
        new(Taskbar, "Taskbar", "CPU, GPU, memory, disk, network, prayer, weather and device batteries beside the tray.", GroupDock,
            "taskbar tray readouts readout blocks next prayer time current after start before countdown remaining alternate elapsed alert highlight style pill pulse cpu gpu load temp temperature memory disk network upload download prayer weather wind device batteries display monitor per-monitor placement left right side order offset vertical font size bold spacing stable width compact labels refresh interval colour color label value background plate arrows bits bytes unit swap countdown icon layout stacked windhawk preview position text behind speed next current start battery highlight oled care burn-in protection pixel shift dim idle"),
        new(Notifications, "Notifications", "Sounds and mutes, snooze, quiet hours, automatic quiet and how pop-ups appear.", GroupMessaging,
            "network status alerts internet connection offline lost unstable timeout notification notifications auto-settle settle bubble sound sounds volume loud quieter mute mutes whatsapp email discord other apps snooze resume quiet hours start end automatic quiet meetings focus session week review habit habits evening ticked reminder full-screen fullscreen presentation slideshow summary missed while you were away pop-ups popups minimal capsule notice expand overnight greeting locked sessions gaming do not disturb dnd let through allow"),
        new(WhatsApp, "WhatsApp", "Engine, phone link, chats to mute or allow, and the server settings.", GroupMessaging,
            "whatsapp gowa engine local remote server download remove qr phone link reconnect account names alias archived mute groups choose chats muted only notify listed people port webhook event read sync secret password user tailscale connection address read-sync"),
        new(Email, "Email", "IMAP accounts (Gmail, Yahoo, iCloud), ad filtering and Outlook.", GroupMessaging,
            "email mail imap gmail yahoo icloud provider app password add account test mark as read server port outlook watch classic turn off disable folders watched filter ads advertisements advert promotions address"),
        new(OtherApps, "Discord & Other Apps", "Windows notification access, and which other apps go to the Apps card.", GroupMessaging,
            "discord other apps apps card windows notifications notification access permission denied allowed privacy all windows apps watch show notifications from line telegram slack teams recent add by name"),
        new(Location, "Weather & Prayer", "City, weather, rain alerts and prayer times.", GroupDaily,
            "location city weather check rain soon strong sun uv index poor air quality aqi forecast prayer prayer times calculation method sound silent tone adzan adhan volume audio mp3 wav file pre-prayer reminder log missed make up week fasting tracker reminder imsak iftar suhoor sahur before quiet ramadan start qadha utang puasa countdown"),
        new(Calendar, "Calendar", "Linked calendars, week start, second clock, world clock, day log, holidays, tasks and reminders.", GroupDaily,
            "calendar day log journal diary write down what did you do done today second clock world time zone timezone cities city country rename order countdown count down google calendar ical webcal secret address link connected add refresh colour color monday sunday week japan indonesia primary country holidays joint leave cuti bersama update dates my days own days add day off work day saturday company break vacation obon nenmatsu 年末年始 お盆 夏休み 有給推奨日 paid leave recommended every year weekday tasks follow copy paste code another pc link pcs shared folder sync onedrive syncthing reminders reminder event task due overdue lead minutes remind hidden dock sound notification starts tasks remove finished done clear clean up birthday party hat mochi"),
        new(Music, "Music & Lyrics", "Synced lyrics, pronunciation, furigana, timing and the audio output devices.", GroupDaily,
            "music lyrics synced spotify lrclib pronunciation romaji furigana japanese korean chinese offset timing earlier later audio output switch device devices cycle speakers headset readings volume scroll step wheel percent"),
        new(AiUsage, "AI Usage", "Which AI providers are tracked and usage alerts.", GroupDaily,
            "ai usage claude codex gemini cursor antigravity copilot provider providers tracked alerts limit reset renew quota pace taskbar strip agent agents indicator style dot bubble status thinking editing running doing live sessions working needs input desktop companion"),
        new(Gaming, "Gaming", "Gaming mode, sessions, ping, match stats, excluded apps and per-game profiles.", GroupPerformance,
            "gaming games game mode click-through offset do not disturb disturb dnd let through allow while gaming summary session fps break reminder playtime ping host backup hosts fallback dns lol league legends pubg match stats api key profile profiles per-game player name excluded process processes riot valorant account switcher another games tab shortcuts shortcut launcher launch"),
        new(Display, "Display", "Dock monitor, resolution, OLED care and AMD custom scaled resolutions.", GroupPerformance,
            "display resolution custom amd radeon adapter quick-add presets entries registered driver scaling native switch monitor oled burn burn-in screen care pixel shift dim idle gaming"),
        new(Hardware, "Hardware & Power", "Alerts, charger pop-ups, temperatures, sensors, history, wireless batteries and power use.", GroupPerformance,
            "hardware cpu gpu alerts temperature threshold usage sustained heat charger low battery pop-ups history 24-hour low disk space drive drives storage almost full free pawnio sensors driver wireless device batteries mouse keyboard headset power log logging estimate watts components parts detect warm hot orange red colour color low-battery taskbar bytes bits network unit speed performance mode low resource lite power saver"),
        new(Privacy, "Privacy", "Full-screen hiding, screen capture and the privacy screen with its shortcut.", GroupPrivacy,
            "privacy screen other displays second monitor secondary monitors turn off switch off dim backlight test fullscreen full-screen apps hide screenshot screen capture exclude recording sharing blackout black out curtain screensaver soft lock pin unlock clock sleeping try display style overlay notifications lock screen preview counts sources now playing weather size shortcut hotkey keys"),
        new(Shortcuts, "Shortcuts", "Keyboard shortcuts: command box, paste from history, text and colors from the screen, microphone, audio output, resolution and window sizes.", GroupSystem,
            "shortcut shortcuts hotkey hotkeys keys keyboard global press record reset privacy screen command box quick add task todo timer convert amount currency calculator calculate calculation math paste from clipboard history copied copy text from the screen ocr recognize read image drag box pick color colors picker eyedropper hex pixel mic microphone mute muted unmute icon audio output cycle speakers headset control center flyout volume mixer resolution toggle native gaming window size sizes resize centre center flip portrait landscape autohotkey ctrl alt win"),
        new(Health, "Health", "Each integration's state with a fix button, and a diagnostics report to copy.", GroupSystem,
            "health status integrations diagnostics diagnostic report copy whatsapp gowa email mail outlook notification access discord calendar weather cpu temperature pawnio automatic quiet troubleshoot problem broken not working check again"),
        new(WhatsNew, "What's New", "What changed in this version and every version before it.", GroupSystem,
            "whats new release notes changelog change log changes changed history versions version added fixed previous older"),
        new(Data, "Updates & Data", "Updates, linking your PCs, backup, reload, files and logs.", GroupSystem,
            "updates update version release check automatically download link linked pcs sync share shared settings between computers work home onedrive syncthing folder mochi week care streak fasting records prayer log day log entries ticked look tabs taskbar notifications calendar and prayer lists shortcuts whatsapp chats stays this pc's city hardware games accounts secrets tasks habit ticks phone clipboard text send export import backup restore daily copy reload settings file data folder logs diagnostic logs clear network usage totals reset traffic month year local dashboard pipe wigidash stream deck rainmeter script api"),
    };

    /// <summary>The row a deep link scrolls to, when it is not the top of its section.</summary>
    public static string? RowOf(string? target) => target switch
    {
        "focus-timer" => "Focus length",
        "taskbar-prayer" => "Next prayer display",
        "world-clock" => "World clock",
        "day-log" => "Day log",
        _ => null,
    };

    /// <summary>Deep-link names other parts of the app may use, mapped to a section id.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["focus-timer"] = Tabs,
        ["taskbar-prayer"] = Taskbar,
        ["prayer-place"] = Location,
        ["weather-city"] = Location,
        ["calendar-connect"] = Calendar,
        ["world-clock"] = Calendar,
        ["day-log"] = Calendar,
        ["gowa"] = WhatsApp,
        ["outlook"] = Email,
        ["logs"] = Data,
        ["integrations"] = Health,
        ["diagnostics"] = Health,
        ["import-export"] = Data,
        ["taskbar-readouts"] = Taskbar,
        ["updates"] = Data,
        ["badge"] = Mascot,
        ["mochi"] = Mascot,
        ["companion"] = Mascot,
        ["fx"] = Tabs,
        ["scene"] = Scenes,
        ["changelog"] = WhatsNew,
        ["release-notes"] = WhatsNew,
        ["quick"] = Home,
        ["start"] = Home,
        ["display"] = Display,
        ["resolution"] = Display,
        ["amd"] = Display,
        ["custom-resolutions"] = Display,
        ["not-a-game"] = Gaming,
        ["oled"] = Display,
        ["general"] = Appearance,
        ["startup"] = Appearance,
        ["dnd"] = Notifications,
        ["quiet"] = Notifications,
        ["battery"] = Hardware,
        ["batteries"] = Hardware,
        ["prayer"] = Location,
        ["weather"] = Location,
        ["hotkeys"] = Shortcuts,
        ["keys"] = Shortcuts,
        ["discord"] = OtherApps,
        ["other-apps"] = OtherApps,
        ["reminders"] = Calendar,
        ["capsule-content"] = Capsule,
    };

    public static SettingsSection? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(s => string.Equals(s.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Maps a section id or deep-link alias to a known section id; anything else falls back to the first section.</summary>
    public static string Resolve(string? target)
    {
        var direct = Find(target);
        if (direct != null) return direct.Id;
        if (!string.IsNullOrWhiteSpace(target) && Aliases.TryGetValue(target.Trim(), out var id)) return id;
        return All[0].Id;
    }

    /// <summary>
    /// The pages that fit <paramref name="query"/> only by their extra search words ("ocr", "qadha"): pages with a matching row
    /// (<paramref name="found"/>) are left out, and so is Home, whose settings all live on another page.
    /// </summary>
    public static IReadOnlyList<SettingsSection> PagesFor(string? query, IEnumerable<string> found)
    {
        if (query is null || query.Trim().Length < 2) return Array.Empty<SettingsSection>();
        var listed = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return All.Where(s => s.Id != Home && !listed.Contains(s.Id) && Matches(s, query)).ToList();
    }

    /// <summary>Returns true when every whitespace-separated token in <paramref name="query"/> appears in the section's text or keywords.</summary>
    public static bool Matches(SettingsSection section, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string haystack = $"{section.Title} {section.Description} {section.Group} {section.Keywords}";
        return tokens.All(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));
    }
}
