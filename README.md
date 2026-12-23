<p align="center">
  <img src="docs/images/mochi-icon.png" alt="Mochi, the MochiDock mascot" width="150">
</p>

<h1 align="center">MochiDock</h1>

<p align="center">
  <b>A dynamic-island companion for Windows.</b><br>
  A native .NET 10 WPF overlay at the top of your screen for media &amp; lyrics, live PC &amp; gaming telemetry, quiet notifications, taskbar readouts, and an expressive mascot.
</p>

<p align="center">
  <a href="https://github.com/sleepisfun17/MochiDock/actions/workflows/ci.yml"><img src="https://github.com/sleepisfun17/MochiDock/actions/workflows/ci.yml/badge.svg" alt="Build and tests"></a>
  <a href="https://github.com/sleepisfun17/MochiDock/releases"><img src="https://img.shields.io/github/v/release/sleepisfun17/MochiDock?include_prereleases&amp;label=release" alt="GitHub releases"></a>
</p>

<p align="center">
  <a href="#feature-demos">Feature demos</a> ·
  <a href="#themes-mascots-and-quick-settings">Themes &amp; mascots</a> ·
  <a href="#all-features">All features</a> ·
  <a href="#requirements">Requirements</a> ·
  <a href="#install">Install</a> ·
  <a href="#build-from-source">Build</a>
</p>

> **Beta.** Many features have been built and unit-tested cleanly, though not every integration has been verified across a wide range of machines. See the [changelog and known limitations](CHANGELOG.md).

<p align="center">
  <img src="docs/media/mochidock-dock.webp" alt="The idle MochiDock capsule expanding smoothly into the Media card when hovered" width="660">
</p>

## What it is

MochiDock sits quietly at the top of your monitor as a compact pill — notched or floating — and expands smoothly when hovered. Open it to control playback and synced lyrics, inspect live CPU/GPU/power telemetry, read messages without switching windows, check the weather or prayer schedule, and more.

- **Compact first:** Resting clock and weather pills, paced one-line capsule lyrics, and non-intrusive notification banners that expand only when you hover.
- **Built for desktop & gaming:** Real-time ETW FPS, GPU/CPU temps with color limits, click-through overlay, taskbar system strips, and per-game resolution/window shortcuts.
- **Quiet multi-source inbox:** WhatsApp, Email (IMAP, Outlook Classic, Mailspring), Discord, and Windows apps (all apps or selected), with per-source Mute, Snooze, Quiet hours, and Gaming DND.
- **5 themes & 9 mascots:** Switch between `Default`, `Hojicha`, `Kuro Night`, `Matcha`, and `Penguin`, and pair them with grey Mochi, Matcha Mochi, Hojicha Mochi, Kuro, Shiro, Pengu, Usagi, Shiba, or Kuma — in the dock or as an optional floating Desktop Companion.

---

## Feature demos

### Media & synced lyrics

Controls for Spotify, YouTube Music, and browser playback via Windows GSMTC, a seekable timeline, and synced LRCLIB lyrics — with automatic Japanese, Korean, and Chinese readings/furigana and paced compact capsule scrolling.

<p align="center">
  <img src="docs/media/mochidock-japanese-lyrics.webp" alt="Compact MochiDock capsule displaying synced Japanese lyrics with romaji reading" width="660">
</p>

Open the per-app volume mixer from the Media card to adjust or mute apps individually.

<p align="center">
  <img src="docs/media/mochidock-volume-mixer.webp" alt="MochiDock Media card showing per-app volume sliders and mute buttons" width="660">
</p>

<p align="center">
  <img src="docs/media/mochidock-audio-switch.webp" alt="Switching audio output devices from the MochiDock Media card" width="660"><br>
  <sub><b>Audio output switcher</b></sub>
</p>

### Live stats, network & power

Real-time **Stats** views for CPU (per-core bars, clocks, temps), GPU, Memory, Drives, Network (upload/download speed, usage trajectory, ping), Top Processes, 24-hour history, **Power & Batteries** (stacked desktop CPU/GPU/other wattage or laptop draw), and wireless mouse/keyboard/headset battery levels.

<p align="center">
  <img src="docs/media/mochidock-live-stats.webp" alt="The Stats card cycling through CPU, GPU, Memory, Drives, Network, Power, and Games while live charts and top processes update" width="660"><br>
  <sub><b>Live Stats (all 7 views)</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-network.webp" alt="Network dashboard showing live upload and download rates, usage history, and latency ping" width="660"><br>
  <sub><b>Network</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-power.webp" alt="Power &amp; Batteries view showing stacked PC power consumption and connected wireless mouse battery" width="660"><br>
  <sub><b>Power &amp; Wireless Batteries</b></sub>
</p>

### Gaming overlay & window shortcuts

While a game runs (or when pinned from **Stats > Games**), the capsule switches to a low-profile **FPS | GPU | CPU** HUD:

- **Live telemetry & thermal limits:** Captures ETW FPS without injecting into games, shows GPU/CPU usage and measured temperatures (CPU temp via optional PawnIO), and lets you configure separate **Orange** and **Red** limits per component — unified with hardware alerts and taskbar warnings.
- **Session tools:** Optional click-through, configurable Floating top offset, end-of-session summary (avg, 1% / 0.1% lows, stutters, optional League of Legends / PUBG match stats), Today/Week playtime, break reminders, and compact weather.
- **Display & window hotkeys:** Toggle between native and gaming resolutions (`Ctrl+Alt+R`), or resize/center windows into preset sizes (`Ctrl+Alt+1–4`) and flip landscape/portrait (`Ctrl+Alt+F`).

<p align="center">
  <img src="docs/media/mochidock-gaming.webp" alt="Compact MochiDock gaming overlay showing live FPS, GPU usage and temperature, CPU usage, and weather over gameplay" width="660">
</p>

### Taskbar readouts

Compact two-line blocks placed directly on the Windows taskbar (left edge, left of the tray, or after task buttons) across one or all displays:

- **Customizable blocks & layout:** Toggle CPU/GPU load and temp, Memory, Disk, Upload/Download, Prayer time, Weather, and wireless batteries; assign items to **Left** or **Right** zones; choose fonts, arrow styles, compact labels, and Windhawk tall-taskbar scaling.
- **Interactive controls:** Hover any block for a themed 1-second MochiDock hover card, click to open its dock tab, or right-click to move/hide blocks cleanly.

<p align="center">
  <img src="docs/media/mochidock-taskbar.webp" alt="Live Windows taskbar readout strips showing CPU, GPU, memory, disk, prayer countdown, mouse battery, network speeds, and weather" width="660">
</p>

### Weather & daily companions

Optional daily modules you can switch on anytime from **Settings > Tabs & Modules**: **Weather** (with day/night capsule badges and rain-soon notices), **Prayer times** (Aladhan schedule, schematic timeline with active prayer & Dhuha period glow, qibla bearing, offline moon phase, Tone/Silent reminders), **FX rates** (25 currencies with 7D/1M/1Y charts and no API key), **Today** (month calendar, `.ics` feeds, inline-editable & snoozable tasks & reminders), **Focus** (a Pomodoro-style timer), **AI usage**, **File shelf** (local Wi-Fi Phone Drop), **Clipboard**, **Script** teleprompter (`Alt+Shift+S`), and **Downloads** (`yt-dlp` + `ffmpeg`).

<p align="center">
  <img src="docs/media/mochidock-weather.webp" alt="Weather card showing current temperature, wind speed, hourly forecast, and three-day outlook" width="660"><br>
  <sub><b>Weather</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-prayer.webp" alt="Prayer card showing countdown, Imsak/Shuruq, active Dhuha window, Qibla bearing, schematic prayer curve, and moon phase" width="660"><br>
  <sub><b>Prayer times &amp; moon phase</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-fasting.webp" alt="Ramadan and qadha fasting tracker inside the Prayer card" width="660"><br>
  <sub><b>Ramadan &amp; qadha fasting tracker</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-fx-rates.webp" alt="FX Rates card showing USD/JPY, USD/IDR, and JPY/IDR quotes with a one-month trajectory chart" width="660"><br>
  <sub><b>FX Rates</b></sub>
</p>

### Daily & more

Track your agenda, upcoming countdowns and daily habits, weekly focus/playtime review, your mascot's room, game launcher, and AI coding plan limits:

<p align="center">
  <img src="docs/media/mochidock-today.webp" alt="Today calendar and tasks card" width="660"><br>
  <sub><b>Today</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-countdowns.webp" alt="Countdowns and daily habit chips" width="660"><br>
  <sub><b>Countdowns &amp; habits</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-week.webp" alt="Week in review with focus minutes per day" width="660"><br>
  <sub><b>Week in review</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-room.webp" alt="Mascot room with care streak, moods, and accessories" width="660"><br>
  <sub><b>Mascot room</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-games.webp" alt="Games launcher and playtime card" width="660"><br>
  <sub><b>Games</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-ai-usage.webp" alt="AI coding plan usage limits card" width="660"><br>
  <sub><b>AI usage</b></sub>
</p>

### Notifications & focus

- **Multi-source inbox:** WhatsApp (multi-account with short aliases, quick replies & emoji reactions), Email (Gmail/IMAP app-password, Outlook Classic, Mailspring, one-click verification code copy), Discord, and all or selected Windows app notifications on the **Apps** card.
- **Stay in control:** Color emoji support in the compact capsule, clear selection ring when multiple messages are queued, **Mute** per source (silences popups/sounds while keeping incoming messages stored in their tabs so you can review them later), 1h/8h **Snooze**, **Quiet hours**, and **Quiet while gaming** with allow-listed contacts.

<p align="center">
  <img src="docs/media/mochidock-notifications.webp" alt="Compact pill notification expanding on hover" width="660"><br>
  <sub><b>Notifications</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-focus.webp" alt="Focus timer card" width="660"><br>
  <sub><b>Focus timer</b></sub>
</p>

---

## Themes, mascots and quick settings

Switch between `Default` (dark), `Hojicha` (warm roasted-tea brown), `Kuro Night` (storm-night indigo), `Matcha` (warm oat and green), and `Penguin` (deep arctic charcoal with amber accents) in the dock's **Quick Settings** or searchable 6-group **Settings** window. Pair any theme with **Auto**, grey **Mochi**, **Matcha Mochi**, **Hojicha Mochi**, **Kuro** (electric black cat), **Shiro** (white cat), **Pengu** (penguin), **Usagi** (bunny), **Shiba** (Shiba Inu), or **Kuma** (bear), toggle the mouth separately for Kuro, Shiro, Pengu, Usagi, Shiba, and Kuma, and pick your status badge style (**3D charm**, **Speech bubble**, **3D sticker**, or **Off**). Turn on the **Desktop companion** to keep a draggable mascot on the desktop with speech bubbles for reminders and alerts.

<p align="center">
  <img src="docs/media/mochidock-themes.webp" alt="Switching between Default, Hojicha, Matcha, Kuro Night, and Penguin themes in MochiDock Quick Settings" width="660"><br>
  <sub><b>Theme switching in Quick Settings (5 themes)</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-mascots.webp" alt="Switching between all nine mascots in Quick Settings with spin transition" width="660"><br>
  <sub><b>Mascot switching &amp; spin (9 mascots)</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-auto-hide.webp" alt="Auto-hide dock revealing from the top edge" width="660"><br>
  <sub><b>Auto-hide</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-header-menu.webp" alt="Right-click header menu for quick tab and dock actions" width="660"><br>
  <sub><b>Header right-click menu</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-popup.webp" alt="Mochi-themed pop-up anchored below the dock" width="660"><br>
  <sub><b>Themed pop-ups</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-settings.webp" alt="Searchable 6-group MochiDock Settings window" width="660"><br>
  <sub><b>Settings window</b></sub>
</p>

![All nine mascots (Mochi, Matcha Mochi, Hojicha Mochi, Kuro, Shiro, Pengu, Usagi, Shiba and Kuma) on the five theme grounds (Default, Hojicha, Kuro Night, Penguin and Matcha), each with its Idle, Music and Angry faces](docs/images/mascots-on-themes.png)

[What triggers each mascot expression](docs/USER_GUIDE.md#mochis-faces)

<details>
<summary><strong>View all 38 mascot expressions (Default, Matcha, Kuro &amp; Shiro)</strong></summary>

![Mochi's 38 moods on the Default dark theme](docs/images/mochi-moods-default.png)

![Mochi's 38 moods on the Matcha theme](docs/images/mochi-moods-matcha.png)

![Kuro's 38 moods on the Kuro Night theme](docs/images/mochi-moods-kuro.png)

![Shiro's 38 moods on the Default dark theme](docs/images/mochi-moods-shiro.png)

</details>

<details>
<summary><strong>More card &amp; theme screenshots (Default, Matcha &amp; Kuro Night)</strong></summary>

| Default | Matcha | Kuro Night |
| --- | --- | --- |
| ![Stats card, Default theme](docs/images/live/stats-default.png) | ![Stats card, Matcha theme](docs/images/live/stats-matcha.png) | ![Stats card, Kuro Night theme with Kuro](docs/images/live/stats-kuro-night-kuro.png) |
| ![Media card with track artwork and lyrics, Default theme](docs/images/live/media-default.png) | ![Media card with track artwork and lyrics, Matcha theme](docs/images/live/media-matcha.png) | ![Media card with track artwork and lyrics, Kuro Night theme with Kuro](docs/images/live/media-kuro-night-kuro.png) |
| ![FX Rates card, Default theme](docs/images/live/fx-default.png) | ![FX Rates card, Matcha theme](docs/images/live/fx-matcha.png) | ![FX Rates card, Kuro Night theme with Kuro](docs/images/live/fx-kuro-night-kuro.png) |
| ![Prayer times card, Default theme](docs/images/live/prayer-default.png) | ![Prayer times card, Matcha theme](docs/images/live/prayer-matcha.png) | ![Prayer times card, Kuro Night theme with Kuro](docs/images/live/prayer-kuro-night-kuro.png) |
| ![Today card with an empty agenda, Default theme](docs/images/live/today-default.png) | ![Today card with an empty agenda, Matcha theme](docs/images/live/today-matcha.png) | ![Today card with an empty agenda, Kuro Night theme with Kuro](docs/images/live/today-kuro-night-kuro.png) |

<table>
  <tr>
    <td><img src="docs/images/live/pomodoro-matcha.png" alt="Focus card, Matcha theme"></td>
  </tr>
  <tr>
    <td><img src="docs/images/live/ai-usage-default.png" alt="AI usage card, Default theme"></td>
  </tr>
</table>

The compact media capsule in `Default`, `Matcha`, and `Kuro Night`:

![Compact capsule, Default theme](docs/images/live/capsule-media-default.png)
![Compact capsule, Matcha theme](docs/images/live/capsule-media-matcha.png)
![Compact capsule, Kuro Night theme](docs/images/live/capsule-media-kuro-night-kuro.png)

</details>

---

## All features

A new install starts focused: **Media**, **Stats**, and **Weather** tabs, plus desktop notifications and gaming mode. Switch anything else on from the tray icon or the gear button (**Settings > Tabs & Modules**, or use the sidebar search box to jump straight to any setting).

| Feature | What it does | New install | Where to switch it |
| --- | --- | --- | --- |
| **Media & lyrics** | Playback controls (Spotify, YouTube Music, browsers), seekable timeline, per-app volume mixer, selectable audio output cycling (`Ctrl+Alt+A`), and LRCLIB synced lyrics with Japanese, Korean, and Chinese readings. | On | Always shown; lyrics & cycle devices in Music & Lyrics |
| **Stats** | CPU (per-core bars), GPU, memory, drives, network, top processes, 24 h history, and Battery & Power page. | On | Tabs & Modules |
| **Weather** | Current conditions, UV index and air quality, hourly and 3-day outlook, capsule badge, and rain-soon notices. | On | Tabs & Modules; city in Weather & Prayer |
| **Gaming mode** | Compact FPS, GPU & CPU usage/temps with separate Orange/Red limits, optional click-through, Floating top offset, playtime/session summary, and `Ctrl+Alt+R` resolution toggle. | On | Gaming; resolutions in Display; temp limits in Hardware & Power |
| **Notifications** | Compact pill notices that expand on hover; selection ring when several wait; per-source Mute keeps messages quietly stored in tabs; Apps card for all or selected Windows apps. | Email & Discord on, WhatsApp off, other apps none | Notifications, Email, WhatsApp |
| **WhatsApp** | Multi-account messages, aliases, multi-line (`Shift+Enter`) & multi-reply flow, reactions, and read-sync via local or shared GOWA engine (starts nothing until enabled). | Off | WhatsApp |
| **Email** | IMAP accounts (Gmail, Yahoo, iCloud with app password), Outlook Classic, Mailspring; verification code copy. | Ready, add an account | Email |
| **Prayer times & fasting** | Location-aware Aladhan schedule, schematic timeline with active prayer & Dhuha period glow, qibla bearing, offline moon phase, Tone/Silent reminders, plus Ramadan & qadha fasting tracker with an iftar and imsak countdown and an optional prayer log. | Off | Tabs & Modules, or Weather & Prayer |
| **Today & calendar** | Month calendar, up to 10 named, color-coded Google Calendar / `.ics` links (Work, Personal & more; [setup guide](docs/USER_GUIDE.md#connecting-google-calendar)), automatic & right-click mascot schedule badges (`Meeting`, `Eating`, `Gym`, `Working` with 45 min Coffee breaks), a next 7 days list, search, tasks with notes and checklists, inline edit, typed dates ("Dentist 28 Dec 10:00"), repeats ("Gym every Monday 19:00", "every 2 weeks", "until 30 June"), undo, snooze/reschedule & reminders, an optional second clock, **Done** and **+10 min** on task reminders, optional Japan/Indonesia holidays. | Off | Tabs & Modules; links & holidays in Calendar |
| **Countdowns & habits** | Upcoming all-day event, holiday, and birthday countdowns paired with daily tickable habit chips, streaks and a month history, and an optional evening reminder. | Off | Tabs & Modules |
| **Week in review** | Weekly summary of focus minutes, tasks, and game playtime compared against the previous week. | Off | Tabs & Modules |
| **Mascot room** | Interactive mascot room with petting, care streaks, today's mood breakdown, and unlockable accessories. | Off | Tabs & Modules |
| **Games tab** | Game launcher, playtime chart, and average FPS history. | Off | Tabs & Modules; Gaming |
| **FX rates** | Three currency pairs from 25 currencies (defaults USD/JPY, USD/IDR, JPY/IDR) with trajectory chart a converter ("5000 yen"), and a notice at a rate you choose, no API key required. | Off | Tabs & Modules |
| **AI usage** | Remaining quota tracking (with fractional % precision) for Claude, Codex, Antigravity, Cursor, Gemini, and GitHub Copilot, with a 30-day usage history chart and an optional low-usage alert. | Off | Tabs & Modules; providers in AI Usage |
| **Taskbar readouts** | Custom Left/Right blocks beside the tray (CPU, GPU, memory, disk, network, prayer, weather, batteries) with themed hover cards & block menus. | Off | Taskbar |
| **Wireless device batteries** | Mouse, keyboard, and headset levels on the Battery page and taskbar readout. | Off | Hardware & Power, Taskbar |
| **Command box** | One shortcut (`Ctrl+Alt+T`) for a timer ("tea 4 min"), a task ("Dentist tomorrow 10:00"), an amount ("5000 yen"), a calculation, units ("5 miles in km"), dates, the microphone, keeping the PC awake ("awake 2h"), pausing the music later ("music off in 30 min"), a named pinned text, a game or a setting, from any app. | Off | Shortcuts |
| **Microphone, screen text and color shortcuts** | Mute the microphone from any app (`Ctrl+Alt+M`), with a small capsule icon while it is muted; drag a box over anything on the screen to copy its text (`Ctrl+Alt+C`), read on this PC; pick the color of any pixel (`Ctrl+Alt+P`). | Off | Shortcuts |
| **Window-size shortcuts** | Global hotkeys to resize/center the foreground window (`Ctrl+Alt+1–4`) or swap width/height (`Ctrl+Alt+F`). | Off | Gaming & Display |
| **Focus, File shelf, Clipboard, Script, Downloads** | Focus timer with your own lengths, for a task if you like, and quick timers ("tea 4 min"); Wi-Fi Phone Drop shelf for files and text, in both directions, opened with a QR code; clipboard history with search, filters and a paste shortcut (`Ctrl+Alt+V`), and optionally copied images with **Copy text**, and text from anywhere on the screen; teleprompter (`Alt+Shift+S`); media downloader (`yt-dlp` + `ffmpeg`). Messages, emails and copied texts have **Add as task**. | Off | Tabs & Modules |
| **Mascots & badges** | 9 characters, per-mascot mouth toggles, 4 status badge styles with live preview, an optional floating Desktop Companion, and mood triggers ([mood guide](docs/USER_GUIDE.md#mochis-faces)). | On (companion off) | Mascot |
| **Dock visibility & Privacy Screen** | Visibility modes (`Always`, `Minimal dot`, `Auto-hide`, `Auto-hide when maximized`, `Mascot only` with companion speech bubbles), `Left / Center / Right` presets + header drag, and a privacy screen (`Ctrl+Alt+L`) that blacks out every monitor and shows a dim clock, music, weather and your day on the main one. | Always, hotkey on | Appearance & Dock, General, Quick settings |
| **Updates** | Checks GitHub Releases (4-hour interval & manual check chip), persistent subtle `↑` dot + expandable banner with release highlights until dismissed, SHA-256 verified silent setup + relaunch, and a **What's New** banner after updating, and a searchable **What's New** page with the changes of every version. | Check on | Quick settings chip; Updates & Data |

Full per-tab and per-setting reference: [User guide](docs/USER_GUIDE.md).

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11, 64-bit.
- Nothing extra is needed for the basics. Optional per feature:
  - **GPU stats:** GPU name, driver, and usage read from Windows WMI and GPU Engine counters (NVIDIA, AMD, Intel). NVIDIA drivers expose extra detail via NVML; on AMD and Intel, temperature/clock/power read from hardware sensors where exposed or display `-` otherwise (verified across an NVIDIA laptop GPU, AMD desktop GPU, and Intel integrated graphics).
  - **PawnIO:** Real CPU temperature (optional third-party kernel driver — can be ticked during setup via winget, or managed in **Settings > Hardware & Power > Sensors and logging**). Without it, CPU temperature is an estimate marked with `~` and stays hidden in the gaming FPS pill. PC power estimation uses Windows' Energy Meter counters when PawnIO is unavailable.
  - **Email:** Gmail, Yahoo, iCloud, or other IMAP account with an app password ([setup notes](docs/USER_GUIDE.md#setting-up-email-gmail-and-other-imap-accounts)), Outlook Classic, or Mailspring.
  - **Calendar:** One or more Google Calendar or `.ics` links (up to 10, named and color-coded; [guide](docs/USER_GUIDE.md#connecting-google-calendar)).
  - **`ffmpeg.exe`:** Required only for MP3 audio extraction/merging in **Downloads**.

## Install

1. Download `MochiDock-Setup-<version>.exe` from [GitHub Releases](https://github.com/sleepisfun17/MochiDock/releases) and run it (self-contained; no separate .NET runtime required).
2. Because the installer is an **unsigned beta**, Windows SmartScreen may warn — choose **More info → Run anyway**.
3. MochiDock requires **Administrator privileges** for ETW FPS capture, so UAC prompts on manual launch; enabling **Start with Windows** uses an elevated interactive logon task to launch without a prompt.

**Updating & uninstalling:** Installed copies update in-app via the version chip in Quick Settings, the tray menu, or **Settings > Updates & Data** (SHA-256 verified before running silently). Uninstalling via **Windows Settings > Apps** asks whether to keep settings/data, always deletes DPAPI-encrypted secrets, and reminds you to revoke any email app password at your provider. See [updating and uninstalling](docs/USER_GUIDE.md#updating-and-uninstalling).

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the exact band is pinned in `global.json`). From the repository root:

```powershell
dotnet build MochiDock/MochiDock.csproj -c Release
dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release
```

Build the installer (Inno Setup 6 required; outputs `installer\Output\MochiDock-Setup-<version>.exe`):

```powershell
.\scripts\build_installer.bat
```

`scripts\build_and_publish.bat` publishes a framework-dependent portable build into `Publish\` (requires the .NET 10 Windows Desktop Runtime). Additional commands and headless render harnesses live in the [developer documentation](docs/README.md).

## Data and privacy

- **Storage:** Settings and tasks live in `%AppData%\MochiDock`. Caches, logs, and local WhatsApp (GOWA) session data live in `%LocalAppData%\MochiDock`. Phone drop and shared GOWA servers use unencrypted local-network HTTP.
- **Updates:** Automatic/manual update checks only query this repository's GitHub Releases API and verify downloads against GitHub's SHA-256 digest before execution.
- **Credentials:** Mail app passwords, shared GOWA server tokens, and Google Calendar links are encrypted for your Windows user with Windows DPAPI in `%LocalAppData%\MochiDock` — never in `settings.json`, exports, or logs (the shared GOWA read-sync webhook token lives in local `settings.json` and is excluded from exports). Removing an email account or uninstalling MochiDock verifies deletion of its saved credential; Clipboard collection is opt-in and only listens while its tab is enabled.

## Issues and ideas

Bug reports, hardware feedback, and feature suggestions are welcome on [GitHub Issues](https://github.com/sleepisfun17/MochiDock/issues).

## Credits

The idea for MochiDock came from [coucou](https://github.com/Louis-CFM/coucou), a notch companion for macOS: MochiDock is a lightweight take on the concept for Windows. Some card layouts were influenced by [Oyenza Studio](https://github.com/lucacadalora/oyenza-studio). All application code — including lyric lookup, Japanese/Korean/Chinese pronunciation pipelines, and AI usage readers — is its own. Card icons use [Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji) (MIT), and most AI provider marks come from [Lobe Icons](https://github.com/lobehub/lobe-icons) (MIT). Full libraries, data sources, fonts, and hardware protocol notices are listed in [third-party notices](THIRD-PARTY-NOTICES.txt).

MochiDock is an independent project and is not affiliated with or endorsed by any third-party service or product trademarked above.

## Documentation and licence

- [User guide](docs/USER_GUIDE.md): every tab, notification rule, and WhatsApp/Email/Calendar setup.
- [Developer documentation](docs/README.md): project layout, render harnesses, feature verification status, and human checklist.
- [Changelog](CHANGELOG.md) and known limitations.
- [MIT licence](LICENSE).
- [Third-party notices](THIRD-PARTY-NOTICES.txt).
