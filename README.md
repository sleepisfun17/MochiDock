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
  <a href="#themes-and-mascots">Themes &amp; mascots</a> ·
  <a href="#all-features">All features</a> ·
  <a href="#requirements">Requirements</a> ·
  <a href="#install">Install</a> ·
  <a href="#data-and-privacy">Privacy</a> ·
  <a href="#build-from-source">Build</a>
</p>

> **Before 1.0.** The features have automated tests, but not all of them have been tried in daily use or on many different PCs. See [what has been verified](docs/README.md#feature-status).

<p align="center">
  <img src="docs/media/mochidock-dock.webp" alt="The idle MochiDock capsule expanding smoothly into the Media card when hovered" width="660">
</p>

## What it is

MochiDock is a small pill at the top of your screen, notched or floating. Hover over it and it opens into cards for music, PC stats, messages, weather and your day.

- **Small until you need it:** a clock and the weather at rest, one line of lyrics while music plays, and notices that open only when you hover.
- **Made for desktops and games:** FPS, temperatures with your own color limits, readouts on the taskbar, and a click-through capsule while you play.
- **One quiet inbox:** WhatsApp, email, Discord and other Windows apps, with mute, snooze, quiet hours and do not disturb while gaming.
- **Yours to shape:** a new install shows three tabs. Everything else is a switch, and there are 5 themes and 9 mascots.

---

## Feature demos

### Media and lyrics

Controls for Spotify, YouTube Music and browsers, a seekable timeline, and synced lyrics with Japanese, Korean and Chinese readings. The card also has a volume mixer for each app and an audio output switch.

<p align="center">
  <img src="docs/media/mochidock-japanese-lyrics.webp" alt="Compact MochiDock capsule displaying synced Japanese lyrics with romaji reading" width="660">
</p>

<p align="center">
  <img src="docs/media/mochidock-volume-mixer.webp" alt="MochiDock Media card showing per-app volume sliders and mute buttons" width="660">
</p>

### Live stats and power

CPU, GPU, memory, drives, network, top processes, power use, and the batteries of wireless mice, keyboards and headsets. Charts show the last two minutes or the last 24 hours.

<p align="center">
  <img src="docs/media/mochidock-live-stats.webp" alt="The Stats card cycling through CPU, GPU, Memory, Drives, Network, Power, and Games while live charts and top processes update" width="660">
</p>

### Gaming

While a game runs, the capsule shows FPS, GPU and CPU without injecting anything into the game. Afterwards you get a summary with average FPS, 1% lows and stutters. Shortcuts switch the resolution and resize windows.

<p align="center">
  <img src="docs/media/mochidock-gaming.webp" alt="Compact MochiDock gaming overlay showing live FPS, GPU usage and temperature, CPU usage, and weather over gameplay" width="660">
</p>

### Taskbar readouts

The same numbers directly on the Windows taskbar, on one display or all of them. Hover over a block for details, click it to open its card, or right-click it to move or hide it.

<p align="center">
  <img src="docs/media/mochidock-taskbar.webp" alt="Live Windows taskbar readout strips showing CPU, GPU, memory, disk, prayer countdown, mouse battery, network speeds, and weather" width="660">
</p>

### Messages

Reply to WhatsApp, copy a sign-in code from an email with one click, or turn any message into a task with **Add as task**.

<p align="center">
  <img src="docs/images/email-card.png" alt="Email card with two sample messages, a sign-in code with a Copy Code button, and Mark Read and Add as task buttons" width="660">
</p>

### Your day

A calendar with tasks you type as you would say them, countdowns, habits, prayer times, weather and exchange rates.

<p align="center">
  <img src="docs/images/today-tasks.png" alt="Today card showing the next 7 days with a repeating task, a checklist and a dentist appointment, while a new task is typed" width="660">
</p>

<p align="center">
  <img src="docs/media/mochidock-weather.webp" alt="Weather card showing current temperature, wind speed, hourly forecast, and three-day outlook" width="660">
</p>

<p align="center">
  <img src="docs/media/mochidock-prayer.webp" alt="Prayer card showing countdown, Imsak/Shuruq, active Dhuha window, Qibla bearing, schematic prayer curve, and moon phase" width="660">
</p>

### Command box and clipboard

`Ctrl+Alt+T` opens a box over any app. Type a timer, a task, an amount, a calculation, a unit or a game's name, and press Enter. `Ctrl+Alt+V` pastes from your clipboard history.

<p align="center">
  <img src="docs/media/mochidock-command-box.webp" alt="Typing in the command box: 5000 yen is converted, 18% of 240 is calculated, and tea 4 min becomes a timer" width="660">
</p>

<p align="center">
  <img src="docs/images/paste-box.png" alt="The paste box listing recent copied texts and two named pinned ones" width="660">
</p>

### Phone Drop

Send files and text between your phone and your PC over your own Wi-Fi. Scan the code; nothing is installed on the phone. The page has your dock's theme and mascot.

<p align="center">
  <img src="docs/images/phone-drop.png" alt="File shelf card with a QR code for Phone Drop and two sample files, one marked for the phone" width="660">
</p>

<p align="center">
  <img src="docs/images/phone-page.png" alt="The Phone Drop page on a phone: waiting for approval and the files and texts from the PC in Kuro Night, and an empty list in Matcha" width="660">
</p>

### Privacy screen

`Ctrl+Alt+L` turns every display black without locking Windows. The main one shows a dim clock, your music, the weather and your day.

<p align="center">
  <img src="docs/images/privacy-screen.png" alt="The privacy screen with sample data: album art and a lyric line, a dim clock with the weather, today's meetings and prayer times, and three notifications" width="660">
</p>

<details>
<summary><strong>More demos: network, power, fasting, exchange rates, today, countdowns, week, room, games, AI usage, focus, controls, audio output, header menu, auto-hide, settings</strong></summary>

<p align="center">
  <img src="docs/media/mochidock-network.webp" alt="Network dashboard showing live upload and download rates, usage history, and latency ping" width="660"><br>
  <sub><b>Network</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-power.webp" alt="Power &amp; Batteries view showing stacked PC power consumption and connected wireless mouse battery" width="660"><br>
  <sub><b>Power and wireless batteries</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-fasting.webp" alt="Ramadan and qadha fasting tracker inside the Prayer card" width="660"><br>
  <sub><b>Ramadan and qadha fasting tracker</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-fx-rates.webp" alt="FX Rates card showing USD/JPY, USD/IDR, and JPY/IDR quotes with a one-month chart" width="660"><br>
  <sub><b>Exchange rates</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-today.webp" alt="Typing Dentist 10:00 in the Today card, which adds a task to the chosen day" width="660"><br>
  <sub><b>Today</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-countdowns.webp" alt="Countdowns and daily habit chips" width="660"><br>
  <sub><b>Countdowns and habits</b></sub>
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

<p align="center">
  <img src="docs/media/mochidock-focus.webp" alt="Starting the focus timer and a one-minute tea timer on the Focus card" width="660"><br>
  <sub><b>Focus timer</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-notifications.webp" alt="A Windows notification shown in the capsule, then opened and dismissed in the Apps card" width="660"><br>
  <sub><b>App notifications</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-controls.webp" alt="Controls card with Windows switches and monitor sliders, while two brightness presets are clicked" width="660"><br>
  <sub><b>Controls and brightness presets</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-audio-switch.webp" alt="The audio output chip on the MochiDock Media card" width="660"><br>
  <sub><b>Audio output</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-header-menu.webp" alt="Right-click header menu for quick tab and dock actions" width="660"><br>
  <sub><b>Header right-click menu</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-auto-hide.webp" alt="Auto-hide dock revealing from the top edge" width="660"><br>
  <sub><b>Auto-hide</b></sub>
</p>

<p align="center">
  <img src="docs/media/mochidock-settings.webp" alt="Searching the MochiDock Settings window and opening a result" width="660"><br>
  <sub><b>Settings window</b></sub>
</p>

</details>

---

## Themes and mascots

Five themes: `Default` (dark), `Hojicha` (roasted-tea brown), `Kuro Night` (storm indigo), `Matcha` (oat and green) and `Penguin` (arctic charcoal with amber). Pair any of them with gray **Mochi**, **Matcha Mochi**, **Hojicha Mochi**, **Kuro** (electric black cat), **Shiro** (white cat), **Pengu** (penguin), **Usagi** (bunny), **Shiba** (Shiba Inu) or **Kuma** (bear). The optional **Desktop companion** is a mascot you can drag anywhere on the desktop.

<p align="center">
  <img src="docs/media/mochidock-themes.webp" alt="Switching between Default, Hojicha, Matcha, Kuro Night, and Penguin themes in MochiDock Quick Settings" width="660">
</p>

<p align="center">
  <img src="docs/media/mochidock-mascots.webp" alt="Switching between all nine mascots in Quick Settings with spin transition" width="660">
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

A new install starts with the **Media**, **Stats** and **Weather** tabs, desktop notifications and gaming mode. Turn on anything else in **Settings > Tabs & Modules**, opened from the tray icon or the gear button. The search box in Settings finds any setting.

| Feature | What it does | New install | Where in Settings |
| --- | --- | --- | --- |
| **Media & lyrics** | Playback controls, seekable timeline, volume for each app, audio output switch (`Ctrl+Alt+A`), synced lyrics with readings. | On | Music & Lyrics |
| **Stats** | CPU, GPU, memory, drives, network, processes, 24-hour history, power and batteries. | On | Tabs & Modules; Hardware & Power |
| **Weather** | Current conditions, UV index and air quality, hourly and 3-day forecast, when the wind gets strong, a notice before rain. | On | Weather & Prayer |
| **Gaming mode** | FPS, GPU and CPU in the capsule, click-through, session summary, playtime, `Ctrl+Alt+R` to switch the resolution. | On | Gaming; Display; Hardware & Power for the temperature limits |
| **Notifications** | Small notices that open on hover, from email, Discord, WhatsApp and the Windows apps you choose. Mute, snooze, quiet hours. | Email and Discord on, others off | Notifications; Discord & Other Apps |
| **WhatsApp** | Several accounts, replies, reactions, read sync. Starts nothing until you turn it on. | Off | WhatsApp |
| **Email** | Gmail, Yahoo, iCloud and other IMAP accounts, Outlook Classic, Mailspring. Copies sign-in codes. | Ready, add an account | Email |
| **Today** | Month calendar, up to 10 calendar links ([setup](docs/USER_GUIDE.md#connecting-google-calendar)), tasks with dates, repeats, notes and checklists, reminders, search, a second clock, a day log, a world clock page, Japan and Indonesia holidays. | Off | Tabs & Modules; Calendar |
| **Countdowns & habits** | Days left until events, holidays and birthdays; daily habits with streaks and a month history. | Off | Tabs & Modules |
| **Prayer times & fasting** | Times for your city, qibla, moon phase, reminders, Ramadan and qadha tracker, optional prayer log. | Off | Weather & Prayer |
| **Focus** | Focus timer with your own lengths, for a task if you like, and quick timers ("tea 4 min"). | Off | Tabs & Modules |
| **Clipboard** | History with search, named pins and optional images, copying text out of pictures, a paste shortcut. | Off | Tabs & Modules; Shortcuts |
| **File shelf & Phone Drop** | A temporary shelf for files, and files and text to and from your phone over Wi-Fi. | Off | Tabs & Modules |
| **Controls** | Wi-Fi, Bluetooth, hotspot, microphone and dark mode switches, volume, display brightness with presets, keep awake, a music sleep timer. | Off | Tabs & Modules |
| **Scenes** | One click, shortcut or command for sound, brightness, quiet mode, theme, focus timer and apps to open ([how](docs/USER_GUIDE.md#scenes)). | Off | Scenes |
| **FX rates** | Three pairs from 25 currencies, charts, a converter ("5000 yen"), a notice at a rate you choose. | Off | Tabs & Modules |
| **AI usage** | What is left of your Claude, Codex, Antigravity, Cursor, Gemini and GitHub Copilot limits, with history. | Off | AI Usage |
| **Games** | Launcher, playtime and average FPS history. | Off | Tabs & Modules; Gaming |
| **Week & Room** | A weekly summary, and a room for your mascot with care streaks and accessories. | Off | Tabs & Modules |
| **Script & Downloads** | A teleprompter (`Alt+Shift+S`) and a media downloader (`yt-dlp`). | Off | Tabs & Modules |
| **Command box** | `Ctrl+Alt+T` from any app: timers, tasks, amounts, sums, units, dates, scenes, games, settings ([everything it reads](docs/USER_GUIDE.md#command-box)). | Off | Shortcuts |
| **More shortcuts** | Mute the microphone (`Ctrl+Alt+M`), copy text from the screen (`Ctrl+Alt+C`), pick a color (`Ctrl+Alt+P`), window sizes (`Ctrl+Alt+1–4`, `F` to flip). | Off | Shortcuts |
| **Taskbar readouts** | Blocks you choose, order and style beside the tray or on the left edge. | Off | Taskbar |
| **Privacy screen** | `Ctrl+Alt+L`, in three sizes, with an optional PIN. | Shortcut on | Privacy |
| **Dock** | Always visible, minimal dot, auto-hide, or mascot only; left, center or right. | Always visible | Theme & Dock |
| **Updates & backup** | Checks GitHub every 4 hours and installs when you say so. Export and import of your settings and tasks, and daily copies. | Check on | Updates & Data; What's New |

Every tab and setting in detail: [User guide](docs/USER_GUIDE.md).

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
2. The installer is not code-signed, so Windows SmartScreen may warn: choose **More info → Run anyway**.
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

MochiDock has no account of its own and sends no usage statistics.

**On your PC**

- Settings and tasks are plain files in `%AppData%\MochiDock`; caches, logs and the WhatsApp session are in `%LocalAppData%\MochiDock`. A message you turn into a task is saved with that task, unencrypted.
- Mail app passwords, calendar links, the WhatsApp server login and saved pinned texts are encrypted for your Windows user (DPAPI). Passwords, keys, calendar links and the privacy screen PIN are never in an exported file.
- Clipboard history is collected only while its tab is on. Text in pictures and on the screen is read on this PC.
- Phone Drop, and a WhatsApp server you share between PCs over plain `http://`, are not encrypted on your network.

**Online services, each used only while its feature is on**

| Service | Gets | For |
| --- | --- | --- |
| Open-Meteo, OpenStreetMap, wttr.in as a fallback | Your city or its coordinates | Weather, finding a city |
| windy.com, opened in your browser by the Windy button | Your city's position, to about a kilometer | Wind map |
| Aladhan | Your city's coordinates | Prayer times |
| LRCLIB | Song title, artist, album and length | Lyrics |
| Yahoo Finance, ExchangeRate-API, currency-api | The currencies you chose | Exchange rates |
| Anthropic, OpenAI, Google, Cursor, GitHub | The sign-in their own tools keep on this PC | AI usage |
| Your mail servers, calendar links, WhatsApp | Your sign-in or link | Email, Today, WhatsApp |
| PUBG | Your own API key and player name | Match stats |
| GitHub | A plain download request | Updates, holiday dates, `yt-dlp`, the WhatsApp engine |
| Microsoft's connection test, and the ping address you can change | A plain request | "Internet connection lost" and ping |

## Issues and ideas

Bug reports, hardware feedback, and feature suggestions are welcome on [GitHub Issues](https://github.com/sleepisfun17/MochiDock/issues).

## Credits

The idea for MochiDock came from [coucou](https://github.com/Louis-CFM/coucou), a notch companion for macOS: MochiDock is a lightweight take on the concept for Windows. Some card layouts were influenced by [Oyenza Studio](https://github.com/lucacadalora/oyenza-studio). All application code — including lyric lookup, Japanese/Korean/Chinese pronunciation pipelines, and AI usage readers — is its own. Card icons use [Microsoft Fluent Emoji](https://github.com/microsoft/fluentui-emoji) (MIT), and most AI provider marks come from [Lobe Icons](https://github.com/lobehub/lobe-icons) (MIT). Full libraries, data sources, fonts, and hardware protocol notices are listed in [third-party notices](THIRD-PARTY-NOTICES.txt).

MochiDock is an independent project and is not affiliated with or endorsed by any third-party service or product trademarked above.

## Documentation and license

- [User guide](docs/USER_GUIDE.md): every tab, notification rule, and WhatsApp/Email/Calendar setup.
- [Developer documentation](docs/README.md): project layout, render harnesses, feature verification status, and human checklist.
- [Changelog](CHANGELOG.md) and known limitations.
- [MIT license](LICENSE).
- [Third-party notices](THIRD-PARTY-NOTICES.txt).
