| Scenes | [Named presets](#scenes) that change sound, brightness, notifications, the theme and more in one click. |
| `scene study`, or a scene's name | Switches to that [scene](#scenes). `scene` alone lists the ones you ticked |
# MochiDock user guide

A plain-language tour of the tabs and settings. The status column in [docs/README.md](README.md#feature-status) says what has and has not been checked on real PCs.

**Contents:** [First run](#first-run) · [Tabs](#tabs) · [Today and tasks](#today-and-tasks) · [Focus and quick timers](#focus-and-quick-timers) · [Clipboard, screen text and colors](#clipboard-screen-text-and-colors) · [File shelf and Phone Drop](#file-shelf-and-phone-drop) · [Your own days](#your-own-days-off-and-work-days) · [Exchange rates](#exchange-rates) · [Controls](#controls) · [Scenes](#scenes) · [Command box](#command-box) · [Settings](#settings-sections) · [WhatsApp](#setting-up-whatsapp) · [Google Calendar](#connecting-google-calendar) · [Email](#setting-up-email-gmail-and-other-imap-accounts) · [CPU temperature](#real-cpu-temperature-optional-pawnio-driver) · [Privacy screen](#privacy-screen) · [Gaming mode](#gaming-mode) · [Mochi's faces](#mochis-faces) · [Updating](#updating-and-uninstalling) · [Backup and moving to another PC](#backup-and-moving-to-another-pc) · [Troubleshooting](#troubleshooting)

## First run

A new install shows three tabs: **Media**, **Stats** and **Weather**. Everything else, including prayer times and the holiday calendars, is off until you switch it on:

- **Settings > Tabs & Modules** turns tabs on and off.
- **WhatsApp** is off by default and starts nothing until you enable it (see below).
- Open Settings from the tray icon ("Settings…"), or press the gear in the dock for the quick settings and then **Open all settings**. Starting MochiDock again while it runs opens the dock. Changes are saved automatically.

## Tabs

| Tab | What it does | Needs |
| --- | --- | --- |
| Media | Controls for whatever is playing, a seekable timeline and synced lyrics. | Any Windows media player. Lyrics come from LRCLIB. |
| Stats | CPU, GPU, memory, drives, network and the top 10 processes, a Battery page and the games readout. On a hybrid Intel CPU the P-cores (purple) and E-cores (light blue) have rows of their own. The **2 MIN / 24 H** switch shows the last 24 hours instead, with the measured temperature in orange and gaps where the PC slept. On a desktop the Power chip shows the PC's total power. | Works with any GPU. NVIDIA adds temperature, memory, clock and power; on AMD and Intel those show `-` unless a sensor provides them. CPU temperature is an estimate (marked `~`) without [PawnIO](#real-cpu-temperature-optional-pawnio-driver). |
| Weather | Current conditions with the UV index and air quality in a color for their level (green is good, then yellow, orange, red and purple), hourly and three-day forecast with the wind (speed in m/s, "/" gusts for a day, and an arrow where it blows to), a line about when the wind gets strong, and a **Windy** button for the wind map in your browser; a "Rain in about 20 min" capsule notice when rain, snow or a thunderstorm is due within the hour (Settings > Weather & Prayer > Rain soon), and an optional one for strong sun or poor air. | A city (Settings > Weather & Prayer). |
| Prayer | Prayer times, countdown, current moon phase, qibla bearing and reminders. With the fasting tracker on, Ramadan and planned qadha days count down to imsak and iftar, and so does the fasting line in Today. An optional **Prayer log** (Settings > Weather & Prayer) adds a Log tab: click a prayer once for prayed, twice for missed, and it counts the missed ones to make up. | A city and a calculation method. |
| WhatsApp | Recent messages, quick replies and reactions. Appears when WhatsApp is enabled. | A linked phone. |
| Email | New-mail notifications with sender, subject and a short preview; verification codes can be copied. **Mark Read** appears for Outlook mail and for accounts with "Mark as read on the server"; Mailspring mail and read-only accounts are only dismissed. | A Gmail, Yahoo, iCloud or other IMAP account (app password), or Outlook Classic or Mailspring installed. |
| Discord | Discord toast notifications. | Experimental for unpackaged installs. |
| Apps | Notifications from other apps you choose (LINE, Telegram, Slack, Teams...), with the app's icon and an **Open** button. Appears when one arrives. | Settings > Discord & Other Apps: pick an app that recently notified you, or type its name. Windows must allow notification access. |
| Today | Month calendar, the day's agenda and your tasks with reminders. [More below](#today-and-tasks). | One or more calendar links for events ([how to get them](#connecting-google-calendar)). Tasks need nothing. |
| Focus | A focus timer (work, then a short break) and quick timers. [More below](#focus-and-quick-timers). | Nothing. |
| File shelf | A temporary shelf for files, and Phone Drop over your Wi-Fi in both directions. [More below](#file-shelf-and-phone-drop). | Phone and PC on the same network. |
| Clipboard | Clipboard history with search, pins and optional pictures. [More below](#clipboard-screen-text-and-colors). | Nothing. |
| AI usage | Remaining usage for Claude, Codex, Antigravity, Cursor, Gemini and GitHub Copilot. Usage history opens a chart of the 5-hour and weekly limits. | You signed in to those tools. |
| Script | A teleprompter-style script reader (Alt+Shift+S). | Nothing. |
| Downloads | A media downloader. | `yt-dlp` and `ffmpeg` (the installer can include them; ffmpeg is found in `Tools\`, `%LocalAppData%\MochiDock\Tools` or PATH). |
| FX rates | Three currency pairs of your choice with charts, a converter and an alert. [More below](#exchange-rates). | Internet. |
| Countdowns | Days left until the all-day events in your linked calendars, holidays and your birthday, with your daily habits below. Click a habit to tick today. **History**, or a right-click on a habit, shows its month and streaks; there you can also tick a day you forgot, up to a week back. | Nothing. |
| Week | Focus time, finished tasks, meetings, playtime and messages of this week or last week, compared with the week before. | Nothing. |
| Room | Your mascot's room: pet it, keep a care streak, see today's faces and unlock accessories. | Nothing. |
| Games | Starts your games and shows how long you played, with the average FPS. | Games you add, or Riot games found on this PC. |
| Controls | Switches for Wi-Fi, Bluetooth and more, volume and display brightness. [More below](#controls). | A monitor with DDC/CI on for its brightness. |

## Today and tasks

**Add a task** by typing it. The line under the box shows how it is read.

| You type | You get |
| --- | --- |
| `Buy milk` | A task without a date |
| `Dentist 28 Dec 10:00`, `Call Ana tomorrow` | A task on that day |
| `Gym every Monday 19:00`, `Pay rent every month on the 25th` | A repeating task |
| `every 2 weeks`, `every other Friday`, `every 12 March`, `until 30 June` | Other repeats, and an end |
| `Pack: passport, charger` | A checklist |

- **Repeating tasks:** ticking one off adds the next. Later ones show as faint dots in the calendar. The ⋯ menu changes the repeat, skips one, or sets the end.
- **Checklists:** the count in the row ("2/3") opens the steps. **Add steps** in the ⋯ menu lets you write one per line. Ticking the last step does not finish the task.
- **Notes and focus:** the ⋯ menu has **Add note**, and **Focus on this**, which starts the focus timer for that task and adds the time to it.
- **Finding things:** the week button lists the next 7 days. The magnifier searches tasks, notes, and events from about a month back to two months ahead.
- **Finished tasks** stay crossed out on their day; one without a date stays on the day you finished it. The ⋯ menu clears them, and Settings > Calendar can do it by itself. A deleted task can be brought back with **Undo** for a few seconds.
- **Reminders** of a task have **Done** and **+10 min** in the capsule.
- **Add as task** on an email, a message or a copied text opens a box with the text to edit. The sender and the message go into the task's note, and a date in the message is a second row you can choose. Tasks and their notes are kept unencrypted on this PC.
- Settings > Calendar also has a second clock for another city.
- **Day log** (Settings > Calendar, off by default) adds a **Log** page to the Today card for what you did. Pick a day in the calendar, type a line and press Enter; it gets the time it is now. Double-click a line, or use its **...** button, to edit, copy or delete it, and **Undo** brings a deleted one back. Tasks you finished that day are listed under it by themselves, for as long as they are in your task list (Settings > Calendar can remove old finished ones). Dots mark the days with something in them. The copy button puts the day on the clipboard as Markdown. The log is kept unencrypted on this PC and is not part of an export.
- **World clock** (Settings > Calendar, off by default) adds another page to the Today card with up to 6 cities under your own time. Green is 9 to 18 on weekdays, lighter is awake (7 to 23), and faint is asleep; a thin line marks where the date changes. Drag across the bars, or use the arrow keys, to look at another time of the day, and press **Now** to go back. The bottom line says when everyone is awake. Public holidays in other countries are not taken into account.

## Focus and quick timers

- Set the lengths in Settings > Tabs & Modules > Focus timer. Started from a task in Today, the timer shows the task and adds the time to it.
- For a quick timer, type a name and a time below it ("tea 4 min", "laundry 1h 30m"; a number alone means minutes). Up to six run at once, also through sleep and a restart. The end makes a sound and a notice.
- Each timer has **+1 min**, also after it ended, and ↻ to start it again. The three timers you use most get a button; right-click one to remove it.

## Clipboard, screen text and colors

- **Find:** every word you type must match, in any order; Esc clears the box. All, Pinned, Links and Images narrow the list.
- **Pins:** **Name** gives a pinned text a name such as "address". Type that name in the command box to copy it. Names are kept as long as the pins are.
- **Paste shortcut** (Settings > Shortcuts, off at first, Ctrl+Alt+V): the history opens where you are working. Press 1 to 9, or choose with the arrow keys and Enter.
- **Pictures:** with Settings > Tabs & Modules > Keep copied images on, the last 10 copied pictures and screenshots are listed until MochiDock closes. Copy puts one back, **Save as…** makes a PNG file, and **Copy text** reads the text in it.
- **Text from screen** (Ctrl+Alt+C when turned on in Shortcuts) copies the text of anything you can see: drag a box over it. Esc or a right-click cancels. Reading happens on this PC and knows only the languages with text recognition in Windows.
- **Pick color** (Ctrl+Alt+P when turned on) copies the color of one pixel as a code such as #3A7BD5. The arrow keys move the magnifier one pixel; a click or Enter copies.

## File shelf and Phone Drop

Put files on the shelf in three ways: drag them onto the capsule and wait a moment until the dock opens, press **Add files**, or copy them in File Explorer and press Ctrl+V on the shelf. Drag a file out again to use it in another app, or double-click it (or press **Open**) to show it in its folder. Folders cannot be added.

1. Press **Start Phone Drop** and point the phone's camera at the QR code, or open the link on the phone.
2. **From the phone:** choose files and approve them on the PC. Text typed or pasted in the page's text box goes to the PC's clipboard.
3. **To the phone:** press **Send to phone** on a file here, or on a text in the Clipboard card, and download it from the same page. New ones appear there by themselves.

Only what you mark is offered. The page uses the dock's theme and mascot. If it says that the link has ended, scan the new code. ✕, Clear and Stop take it back, and locking the PC stops Phone Drop. The connection is plain HTTP, so use it on a network you trust.

## Your own days off and work days

Settings > Calendar > **My days** holds the days your company decides. You can also right-click a day in the Today calendar.

- **Day off:** a break or a single day, such as 年末年始 or お盆休み. Shown in red. Tick **Every year** for one with fixed dates.
- **Leave recommended (有給推奨日):** shown in orange, and counts as a work day. If you take the leave, right-click the day and choose **Taking leave**: it turns red and counts as a day off. MochiDock does not count your remaining leave.
- **Work day:** a Saturday or a holiday you work. It has the color of a weekday and a gray dot.

Type the dates month first: `12/29 - 1/3`, or several at once: `2027/1/16, 2027/2/20`. Your days come before the weekend and the holiday lists, also for fasting suggestions. The next break is in Countdowns. **Weekday tasks follow my days** makes tasks that repeat every weekday skip your days off and come on a Saturday you work.

To have the same days on another PC:

- **Copy code**, send it to the other PC, and press **Paste code** there. It shows what it will add first.
- Or **link your PCs:** press **Choose folder…** on each PC and pick the same shared folder. Any tool that keeps a folder the same on your PCs works: OneDrive, Syncthing, Dropbox, or a network folder. Two different OneDrive accounts need a folder shared between them. A change arrives when the tool has synced the folder, and MochiDock looks every 20 seconds. MochiDock runs as administrator and may not see a drive letter that Google Drive or Windows made for a network folder; for a network folder, use its `\\server\folder` address.

## Exchange rates

- Choose the three pairs in Settings > Tabs & Modules > FX rates (USD/JPY, USD/IDR and JPY/IDR at first). ⇄ swaps a pair.
- The chart shows 7 days, 1 month or 1 year.
- Type an amount such as "5000 yen" or "Rp 1.5 juta to dollars" to convert it between the currencies of your pairs. A number alone is in the first currency of the selected pair; 16.500 and 16,500 both mean sixteen thousand five hundred.
- **Set alert** gives one notice when the selected pair reaches the rate you type. Rates are checked every 5 minutes while the card is open and every 30 otherwise.
- The prices are only a guide, not what a bank will give you.

## Controls

- **Switches:** Wi-Fi, Bluetooth, mobile hotspot, microphone mute and dark mode.
- **Keep awake** stops the PC and its display from turning off for a time you choose, and **Music off** pauses whatever is playing later. Right-click either one for other lengths. Both end when MochiDock closes.
- **Volume** of the speakers.
- **Displays:** brightness, and contrast for external monitors. A monitor that does not appear needs DDC/CI turned on in its own menu.
- **Presets** set every display at once. Right-click one to save the current levels, rename it or delete it; + adds one.
- **App volume** lists the apps that play sound, each with its own slider and mute. The green bar under a slider moves while that app makes sound, so you can see which one is playing; it is paler when the app is muted. Point at a slider and turn the mouse wheel to change it; anywhere else on the list the wheel scrolls.

### Control Center

The same controls in a small window above the taskbar. Turn it on in **Settings > Tabs & Modules > Control Center tray icon**.

- **Click** the tray icon to open it. **Scroll** on the icon to change the volume (a small slider shows above the icon, and you can drag it too), **middle-click** to mute, and **right-click** for a menu.
- **From the keyboard:** turn on its shortcut (`Ctrl+Alt+X`) in **Settings > Shortcuts**. `Tab` moves between the controls, the arrow keys move a slider, and `Esc` closes it.
- **Keep an app's volume:** some apps, such as WhatsApp, go back to 100% each time they start. Set the app's volume and click its lock. MochiDock then keeps it at that level, on every speaker or headset. Click the lock again to stop.

## Scenes

A scene changes several things at once: the audio output, volume, brightness preset, quiet mode, theme, mascot, a focus timer, and links or programs to open. Whatever you leave empty stays as it is.

1. Open Settings > Scenes. Coding, Gaming, Study and StandBy are there to start from, all turned off. **Edit** one, or **Add scene**.
2. Press **Test** to try it.
3. Tick it. It then appears as a chip in the Controls tab and in Quick settings, in the [command box](#command-box), and its shortcut works from any app.

- If something is not connected, the rest still happens and the notice says what was left out.
- Quiet mode snoozes all notifications for 8 hours, or until you resume them or use a scene that turns it off.
- Switching to another scene does not undo the first one; it only changes what it sets itself.
- **Links and programs** take one line each: a web link, or the full path of an .exe (arguments may follow), a .lnk or a .url. For an installed web app, use its shortcut file. They open with your normal rights, not as administrator.
- Scenes stay on this PC. They are not copied to linked PCs, because devices and programs differ.

## Command box

Turn it on in Settings > Shortcuts. Ctrl+Alt+T then opens a small box over any app; Esc, or clicking elsewhere, closes it. The rows under the text show what it can mean: Enter takes the first, and the arrow keys choose another.

| You type | Enter |
| --- | --- |
| `tea 4 min`, `laundry 1h 30m`, `25` | Starts a timer (Focus tab) |
| `Dentist tomorrow 10:00`, `Review in 30 min`, `Buy milk` | Adds a task (Today tab) |
| `5000 yen`, `$20 to rupiah` | Copies the converted amount (FX rates tab, at approximate market rates) |
| `125000 * 11%`, `80000 - 20%`, `(12.5 + 7.5) * 3` | Copies the result. 12.500 and 12,500 both mean twelve thousand five hundred; the row shows how the numbers were read |
| `5 miles in km`, `70 f to c`, `5 ft 11 in` | Copies the converted length, weight, volume, speed, area or temperature |
| `days until 8 Feb`, `45 days from now`, `time in Tokyo` | Copies the number of days, the date or the time |
| `mute mic`, `unmute` | Switches the microphone for every app |
| `snooze`, `snooze 30 min`, `resume` | Snoozes MochiDock's notifications (one hour without a time), or ends the snooze |
| `awake 2h`, `awake off` | Keeps the PC and its display on until then (two hours without a time), or stops that. It also stops when MochiDock closes |
| `music off in 30 min`, `sleep timer 45`, `music off` | Pauses whatever is playing after that time (30 minutes without one). While it is set, `music off` cancels it |
| The name of a pinned text | Copies it (Clipboard tab) |
| The name of a game or a tab | Starts the game from the Games tab, or opens the tab. Only games you added and tabs that are on are found |
| `charger`, `ocr`, `prayer` | Opens that page of Settings |

## Settings sections

Type in the search box at the top of the sidebar to find a setting. Options that are rarely changed are in folded parts of a page, and some rows appear only while the switch they belong to is on; search finds those too.

| Section | What you set there |
| --- | --- |
| **Look** | |
| Home | The settings people change most, and links to every section. |
| Theme & Dock | Start with Windows, theme (Default, Hojicha, Kuro Night, Matcha or Penguin), dock style, visibility, interface size, position, and the date format (Automatic follows Windows; or year first `2026/11/19 木`, day first `Thu 19 Nov 2026`, month first `Thu, Nov 19, 2026`, ISO `2026-11-19 Thu`). |
| Capsule | What the collapsed capsule shows: weather, the next prayer, the meeting countdown, pinned CPU and GPU stats, ping while gaming; clock and weather spacing and marquee speed. |
| Tabs & Modules | Which tabs the dock shows and their order, FX currency pairs, pinned clipboard items, copied images and the focus timer's lengths. |
| Mascot | Mascot (Auto is the theme's own: Mochi on Default, Hojicha Mochi on Hojicha, Matcha Mochi on Matcha, Kuro, the black electric cat, on Kuro Night and Pengu on Penguin; or choose gray Mochi, Matcha Mochi, Hojicha Mochi, Kuro, Shiro the white cat, Pengu, Usagi the bunny, Shiba or Kuma the bear with any theme; the same choice is the Mascot dropdown in the dock's quick settings, under Theme). Also the status badge style, mouths, the Desktop companion, expressions and your birthday. |
| Taskbar | Readouts on the Windows taskbar, with a live preview. Choose the displays, the items (CPU, GPU, memory, disk, upload, download, next prayer, weather, AI usage, device batteries), the side and order of each block, and offsets. More options has the font, size, spacing, stable width, compact labels, arrow style, speed units, refresh rate and colors. Click a block on the taskbar to open its card, right-click it for a menu, and hover for details. |
| **Alerts** | |
| Notifications | Sounds and their volume, mutes, snooze, quiet hours, automatic quiet, the summary when quiet ends, and how pop-ups appear. |
| WhatsApp | Enable WhatsApp, where the engine runs (this PC or a remote server), pairing, short names for linked accounts (for example JP and ID), muted and listed chats, ports and read sync. |
| Email | Mail accounts (Gmail, Yahoo, iCloud, Fastmail or any IMAP server), ad filtering, and Outlook: whether it is watched (on by default) and which extra folders (none by default). |
| Discord & Other Apps | Whether Windows lets MochiDock read notifications (one permission for every app), and which other apps (LINE, Telegram, Slack, Teams...) go to the Apps card. |
| **Daily** | |
| Weather & Prayer | City for weather and prayer, rain, sun and air alerts, calculation method, prayer sound and the pre-prayer reminder. |
| Calendar | Calendar links (Work, Personal & more), colors, week start, a second clock, the day log, the world clock and its cities, holidays, cleaning up finished tasks, and reminders for events and tasks with a time. |
| Music & Lyrics | Lyrics, pronunciation, timing offset and which audio outputs the shortcut cycles. |
| AI Usage | Which providers are tracked, and alerts: a limit is low or full again, and an agent (Claude Code, Codex, Antigravity, Cursor) finished, needs you or stopped with an error. **Agent indicator style** chooses how the capsule shows running agents: nothing, a dot, or the agent's logo (while a song plays it takes the place of the music bars). The capsule's edge turns orange with "needs you" while an agent waits for you; point at the logo to list the sessions, click one to bring its window forward, or dismiss it. **Show what the agent is doing** puts Thinking, Reading, Searching, Editing or Running in the weather's place while an agent works. Running agents can also show above the desktop companion. |
| **PC** | |
| Gaming | Click-through, gaming offset, do not disturb while gaming and the chats let through, session summary, break reminder, ping host, match stats, the Games tab, Riot accounts, per-game profiles, and programs that are not games. |
| Display | Which monitor the dock is on, the resolutions its shortcut switches between, screen care for OLED displays, and custom resolutions on AMD cards. |
| Hardware & Power | Alerts and temperatures (separate CPU and GPU Orange/Red limits unified with alerts and taskbar warnings), the low disk space notice (once a day for each drive below the limit you choose), charger and low-battery pop-ups, the optional PawnIO driver (real CPU temperature; shows whether it is installed and how to get it), wireless device batteries, power estimate. |
| **Privacy** | |
| Privacy | Hiding in full-screen apps, leaving MochiDock out of screenshots and recordings, and the [privacy screen](#privacy-screen): what it shows, its size, PIN and shortcut. |
| **System** | |
| Shortcuts | Every keyboard shortcut, each with an on/off tick and a box that records the keys you press: privacy screen (Ctrl+Alt+L), [command box](#command-box) (off by default; Ctrl+Alt+T; does nothing while a game is running), paste from history (off by default; Ctrl+Alt+V, needs the Clipboard tab), copy text from the screen (off by default; Ctrl+Alt+C, then drag a box), pick a color (off by default; Ctrl+Alt+P, then click), mute microphone (off by default; Ctrl+Alt+M, for every app, with a small red icon in the capsule while it is muted unless you turn that off here), cycle audio output (Ctrl+Alt+A), toggle resolution (Ctrl+Alt+R), and window sizes, off until you turn them on, that resize the window you are using and center it (defaults Ctrl+Alt+1 to 4 for 1920x1080, 2560x1440, 1080x1920 and 720x1280, Ctrl+Alt+F to flip width and height; editable). A key another app already uses is reported under its row. |
| Health | Each integration's state with a button to the setting that fixes it, and a diagnostics report to copy. |
| What's New | The changes of every version, with a search. |
| Updates & Data | Updates, [export and import](#backup-and-moving-to-another-pc), daily copies, the settings file, the data folder, logs, and the local dashboard pipe. |

## Setting up WhatsApp

1. Settings > WhatsApp > turn on **Enable WhatsApp**. This starts the local engine (GOWA) on this PC.
2. Under **Link your phone**, click **Open QR dashboard**.
3. On your phone: WhatsApp > Linked devices > Link a device, and scan the QR code.
4. The status line changes to "Linked". Use **Choose chats** to silence groups or limit notifications to a list.

Sharing one engine between PCs: pick **Remote server** and enter the address (for example over Tailscale). The server needs its user name and password (GOWA basic auth), and its messages back to this PC carry a secret token. Unless the address starts with `https://` or the link runs over an encrypted network such as Tailscale, the traffic itself is not encrypted, so use it only on a network you trust.

**Read sync: clear notifications you read on your phone.** With a remote server, each PC must be on the server's list. Do this once for each PC, and again when you move to a new PC, make a new secret, or change the event port:

1. On the PC that shows the notifications, open Settings > WhatsApp > **Server and advanced** and click **Copy server command**.
2. On the PC that runs the server, open PowerShell as administrator, paste the command and press Enter. It adds this PC, or replaces its old line, and nothing needs a restart. The command contains this PC's secret, so do not share it.
3. Read a new WhatsApp message on your phone. The line under the steps changes to "Last read receipt" with the time.

- If nothing arrives, check that both PCs are on the same network or Tailscale and that this PC's firewall lets the event port in (47823 unless you changed it). "Rejected" calls mean the server has an old secret: copy the command and run it again.
- A PC you no longer use can stay on the list; it does not slow the others down. To remove it, delete its line from `C:\ProgramData\MochiDockGowaServer\relay-targets.txt` on the server.
- With **Local PC**, read sync needs no setup.

## Connecting Google Calendar

The Today tab shows your events from one or more calendar *links* (for example **Work** and **Personal**, up to 10 feeds). MochiDock only reads them; it never changes your calendars and does not ask for your Google password.

**Get each link (Google Calendar in a browser, on a computer)**
1. Open [calendar.google.com](https://calendar.google.com) and click the gear icon > **Settings**.
2. In the left list under **Settings for my calendars**, click the calendar you want (for example your personal or work calendar).
3. Open **Integrate calendar** and copy **Secret address in iCal format**. It starts with `https://calendar.google.com/calendar/ical/` and ends with `.ics`.

**Set it in MochiDock**
1. Open Settings > **Calendar** (or click "Connect Google Calendar in Settings" on the Today tab).
2. Under **Add a calendar**, enter a name (e.g. `Work`), pick a color, paste the secret link, and click **Add**. Repeat for additional calendars (e.g. `Personal`).
3. Events from 35 days back to 70 days ahead appear merged in the Today tab with color dots on the calendar grid and agenda rows. Use **Connected calendars** to change colors, click **Refresh all** to fetch right away, or click `×` to remove an individual calendar.

**Good to know**
- The links work like passwords: anyone who has one can read that calendar. MochiDock stores all links encrypted together in `gcal.dat` for your Windows user, never in `settings.json`, exports or logs, never shows them again, and only sends each link to its own host. If one leaks, open the same Google page and use **Reset secret address** (the old link stops working, so remove the old calendar and add the new link).
- When 2 or more calendars are connected, the Today tab shows color dots and calendar names next to each event, and capsule event reminders include the calendar name (e.g. `Work · Standup in 10 min`).
- Mascot status badges react to active timed events: meetings (conferencing link or meeting title), eating/lunch, gym/workout, and work schedules. Right-click any timed schedule in the Today tab to set its badge by title or choose a default badge for that entire calendar. During an active Working schedule, Mochi skips bored sighs and short dozes and shows a 5-minute Coffee break every 45 minutes of continuous work (resetting if you step away for 3+ minutes; real 10-minute away sleep still works normally).
- Google updates this feed with a delay, so a new or changed event can take a while (sometimes hours) to appear. MochiDock rechecks every 5 minutes while the Today tab is open and every 15 minutes in the background.
- The last downloaded events are kept on your PC per calendar, so they still show when you are offline.
- Not working? "Calendar link not accepted" or a failed calendar notice means a link was reset or copied wrong. "That link isn't a calendar feed" means it is not an `.ics` link. Some company or school Google accounts do not allow the secret address; ask the admin.
- Other calendars work too if they give an `https://` or `webcal://` `.ics` link (for example a published Outlook.com or iCloud calendar).
- Reminders for events (and tasks with a time) are set in Settings > Calendar > Reminders. Japan and Indonesia holidays are built in and can be switched on in Settings > Calendar. While one is on, MochiDock checks for new dates about once a week. Indonesia's joint leave days (cuti bersama) show in orange; turn on **Count joint leave as days off** if your employer gives them.
- When a capsule reminder names an event with a supported conferencing link, click **Join** to open the meeting. Click the reminder text to open **Today**.

## Setting up email (Gmail and other IMAP accounts)

1. Create an **app password** at your provider. For Gmail turn on 2-step verification first, then open the app passwords page (Settings > Email > "How to create one" opens it). Outlook.com personal accounts do not offer app passwords for IMAP, so they are not supported yet.
2. Settings > Email > pick the provider, type your address and the app password, then **Test and add account**. MochiDock signs in once to check it, then keeps the password encrypted for your Windows user.
3. New mail that arrives while MochiDock runs appears in the dock. Mail that was already in the inbox is not announced.

How safe is it? MochiDock only reads sender, subject and a short preview, and stores no mail on disk. An app password still gives access to the whole mailbox (IMAP cannot be limited to read-only), so create one just for MochiDock and revoke it in your account when you stop using it. "Mark as read on the server" is off by default and is the only thing MochiDock can change in your mailbox. Removing the account in settings deletes the saved password from this PC and then reminds you that the app password itself still works: **Revoke it now** opens your provider's app password page (for Gmail, myaccount.google.com/apppasswords), because no provider lets an app revoke its own app password. Uninstalling MochiDock always deletes the saved mail passwords, the WhatsApp server login and the calendar link, even when you keep your settings, and reminds you to revoke the app password too.

## Real CPU temperature (optional PawnIO driver)

Without extra software MochiDock shows an estimated CPU temperature (marked `~`). For a real reading install **PawnIO**, a small third-party kernel driver (freeware, its own license, https://pawnio.eu). Two ways:

- Tick **Install the PawnIO driver** on the options page of the MochiDock setup. It runs `winget install --id namazso.PawnIO --exact --source winget` for you; winget verifies the download. If winget is missing the setup tells you where to download PawnIO.
- Or later: Settings > Hardware & Power > **Sensors and logging** shows whether it is installed, and has **Get PawnIO** and **Copy winget command**.

Restart MochiDock afterwards. PawnIO is never required: the power total on the Battery page works without it (it uses Windows' own Energy Meter counters), and MochiDock never installs it by itself.

## Privacy screen

Ctrl+Alt+L turns every display black without locking Windows. The main one shows a dim clock with a sleeping Mochi, sized to the display. On a wide display you also see:

- **Left:** the album art, progress and current lyric line of the music that is playing.
- **Middle:** the weather, with the next five hours.
- **Right:** the rest of today's meetings and today's prayer times. Only a meeting that starts within ten minutes shows its name; the others say "Busy".
- **Bottom:** notifications, as counts only unless you choose more.

Portrait and squarer displays keep one column with the short version. Settings > Privacy > Privacy screen look decides what is shown, and Pure black shows nothing at all. The parts move now and then to protect OLED displays.

The other displays are plain black. An LCD still glows a little then, so Settings > Privacy > Other displays can do more:

| Choice | What the other displays do |
|---|---|
| Black | Show black and stay on. |
| Black and dimmed | Also go to their lowest brightness, and back to yours when you unlock. |
| Turn off | Switch off, and on again when you unlock. |

Press **Test for 5 seconds** before you use Turn off. With some monitors Windows acts as if the cable was pulled and moves your windows to the main display, and some need their power button to come back; use Black and dimmed there. Both need DDC/CI, a setting in the monitor's own menu, the same as the brightness slider in the Controls tab. A display that cannot switch off is dimmed, and one that cannot do either, such as a laptop's own screen, stays black.

With a PIN, five wrong tries start a wait of 30 seconds, which doubles with every further wrong one. You type a new PIN twice when you set it. If you forget it, press Win+L and sign in to Windows: that closes the privacy screen too, and you can set a new PIN in Settings > Privacy. (If your Windows account has no password, anyone can do this.) The privacy screen keeps people from reading your screen; to protect the PC itself, lock Windows with Win+L.

## Gaming mode

While a game runs, the dock applies its gaming top offset in floating mode (staying at the top edge in notch mode), becomes click-through and shows FPS, GPU and CPU. A summary appears when you close the game; switching to another window only pauses the session, and a game left in the background for 30 minutes ends it without a pop-up. FPS capture needs the app to run as Administrator, which it always does.

## Mochi's faces

Mochi changes face with what is going on. At the small size in the capsule a face is told by its eyes and by one small badge on the corner (a red "!" for a message, a moon for up late, a cloud, sun or umbrella for the weather, and so on), not by little props above his head. With **Expressive Mochi** off (Settings > Mascot) only the basic faces are used.

| Face | When |
| --- | --- |
| Idle, thinking | Nothing special; alternates with the idle thoughts. |
| Music (headset) | Something is playing. The headset matches the mascot (graphite with a silver rim for Mochi on Default, and so on). |
| Alert, Excited | A notification or a new message: wide eyes and a red "!" badge on the corner. |
| Sleeping | The PC is locked, the screen is off, or nobody has used the keyboard or mouse for 10 minutes; also a short doze while resting (below). |
| Waking | Back after four hours away, or MochiDock started in the morning. |
| Coffee, Bored | Resting while you work elsewhere (below). |
| Happy, Cheering | A task was ticked off; a focus session finished. |
| Surprised | A download finished or a file arrived from the phone. |
| Praying | Prayer time (prayer times on). |
| Gaming, Worried, Break time | Playing a game; the frame rate or ping is bad; the break reminder. |
| Victory, Defeat | A League of Legends or PUBG match result. |
| Overdue task | A task is 10 to 90 minutes overdue and nobody acknowledged it (overdue reminders on). |
| Hot, Freezing | The GPU reached its alert temperature, or it is 33 °C or more / 3 °C or less outside. |
| Dizzy | CPU or RAM maxed out for a while, or Mochi was clicked too many times. |
| Low battery | A laptop battery at 15% or less, unplugged. |
| Battery and power | The Stats Battery page is open: star eyes and lightning circling him. |
| FX up, FX down | The FX rates card is open: coin eyes, sadder when the rate fell. |
| Sunny, Rainy, Snowy, Cloudy | The Weather card is open: the current sky (a clear night is cloudy). |
| Focusing, Break time | A focus session is running; its short break. |
| In a meeting | A timed event from your calendar is happening now: a headset with a microphone. (While gaming the headset has small red lights on the cups.) |
| Birthday | Your birthday (Settings > Mascot > Your birthday): a party hat and confetti all day. |
| All tasks done | Every task due today is ticked off (a cheer for the last one, then a green tick). |
| Up late | Between 23:00 and 05:00: heavy eyes and a moon badge on the corner. |

Warnings (hot GPU, overdue task, low battery, overload), notifications, games and sleep always win over the card faces. The day faces (meeting, birthday, eating, gym/workout, working, all tasks done, up late) show while Mochi is only resting, so music, the card faces and the weather come first. Hover over Mochi for a quick happy glance; click him to pet him.

**Resting while you work.** Typing counts as being there. When you are busy at the PC but have not touched the dock for a minute and a half, Mochi rests instead of falling asleep: every 2 minutes he moves on through his idle thoughts, a coffee, a bored sigh and a short doze. During an active `Working` calendar schedule, he skips the bored sighs and short dozes and takes a 5-minute Coffee break every 45 minutes of continuous work instead. He only really sleeps once nobody has used the keyboard or mouse for 10 minutes, and he looks up as soon as you come to the dock.

When his face changes, Mochi spins round three times in about 0.6 seconds inside a little anime whirlwind (glowing brush strokes, gold for gray Mochi, caramel for Hojicha Mochi, electric yellow for Kuro and green for Matcha Mochi) and comes round wearing the new face; he turns as a rounded body, not a flat card. He does not turn for the small blink between thoughts while idle, or for swaps between the gaming faces during a game, and not at all when Windows animations are off.

## Updating and uninstalling

- **What's New:** Settings > What's New lists the changes of every version, newest first, and works without internet. Your installed version is open; click another to open it, or type in the search box to find a change. While an update waits, its notes are on top.
- **Update:** MochiDock checks GitHub for a newer release at startup and every 4 hours (the version button in the top-right of the dock's quick settings, next to Reconnect: click it to check now; or Settings > Updates & Data, where the automatic check can be turned off). When the automatic check finds a new version, a capsule notice says so once (it waits while you game, during quiet hours or snooze, and while the PC is locked); tap it to open the quick settings. Until you dismiss that version, a small accent ↑ dot (tooltip "Update available") stays on the compact capsule, hidden while you game or a notification or notice holds the capsule, and the expanded dock shows a banner with **Update** (installs after the confirmation, or opens the release page on a portable copy), **Release notes** (opens Settings > What's New) and **Dismiss**; while the download runs the banner shows its progress and only **Cancel**. Dismiss hides the dot, banner and notice for that version only; a newer release shows them again. The quick settings button then turns accent and reads "Update to x", the tray menu shows "Update to x…", and Settings shows **Update now**. While the update downloads, the button shows the progress and is disabled; use **Cancel** in the update banner or Settings > Updates & Data to stop it. One click (and a confirmation) downloads the release's setup from GitHub, checks it against the SHA-256 checksum GitHub publishes for it, installs it silently and starts MochiDock again on the new version, keeping your settings; MochiDock is gone for about 20 seconds. If the download does not match, nothing is installed. Nothing is ever downloaded or installed without your click. A copy that was not installed with the setup (a portable or self-built copy) cannot update itself: use **View release** and run the new setup by hand.
- **Uninstall:** it asks whether to delete your settings and data (`%AppData%\MochiDock`, `%LocalAppData%\MochiDock`, including the linked WhatsApp session). Saved passwords (mail app passwords, the WhatsApp server login and the calendar link) are always deleted, whatever you answer; if a mail app password was saved, it reminds you to revoke it at your provider.

## Backup and moving to another PC

Settings > Updates & Data > **Export** saves your settings and tasks to a file; **Import** brings them back at once, without a restart.

- **Always in the file:** your settings, tasks, and the taskbar's items, order and look.
- **Only restored on the PC that made the file:** monitors, positions, ports, folders and audio devices. Another PC keeps its own.
- **Joined, not replaced:** your own days off and work days. The ones you already have stay.
- **Never in the file:** passwords, keys, calendar links and the privacy screen PIN. Enter them again on another PC.
- A file made before 0.27.1 has no taskbar settings; export again to get a complete one.

## The same settings on every PC

Settings > Updates & Data > **Link PCs** keeps chosen settings the same on your PCs. It is off until you set it up.

1. On the first PC, press **Choose folder…** and pick a folder that a sync tool keeps the same on your PCs (OneDrive, Syncthing, Dropbox, a network folder). If you linked **My days** before, it is the same folder and is already chosen.
2. Tick what this PC shares and press **Link settings**.
3. Do the same on the other PC. It asks whose settings to use: **Use the linked ones** or **Use this PC's**. A copy of your settings is kept first, under **Restore a daily copy** as "before the last restore or link".

| Group | What is in it |
|---|---|
| Look | Theme, dock style, mascot, birthday, clock and date format, lyrics, what the privacy screen shows |
| Tabs | Which tabs show, and their order |
| Taskbar | Items, order, colors and font |
| Notifications | Mutes, quiet hours, watched apps, sounds, alerts and reminders |
| Calendar and prayer | Holidays, week start, second clock, world clock, whether the day log shows, prayer method, fasting |
| Lists | Habits, countdown choices, FX pairs and alerts, focus lengths |
| Habit ticks | The days you ticked. Needs Lists. Habits with the same name on two PCs become one, with the ticks of both. |
| Tasks | Titles, dates, repeats, notes, checklists, ticks and deletions. Off unless you tick it: anyone who can open the shared folder can read them. |
| Fasting records | Fasts you ticked or missed, planned days and how many you owe. Off unless you tick it, for the same reason. |
| Prayer records | Your marks in the prayer log. Off unless you tick it, for the same reason. |
| Day log entries | What you wrote in the Log page of the Today card. Off unless you tick it, for the same reason. All PCs need 0.42.0 or newer. |
| Shortcuts | Keyboard shortcuts and window sizes |
| WhatsApp chats | Muted and chosen chats and their names. Off unless you tick it: the file then holds chat names and phone numbers. |

- **Good to know:** the newest change of each setting wins. A change arrives when the sync tool has copied the file; MochiDock looks every 20 seconds and waits while you type. Importing or restoring settings counts as a change, so it reaches the linked PCs too.
- **Tasks:** linking joins both lists and deletes nothing, so a task you typed on both PCs is there twice; delete one. Later the newest change wins for each part of a task: its title and date, its note, its checklist and its tick. Restoring a daily copy of the tasks also changes them on the linked PCs. Each PC shows its own reminders, and a task that is ticked or moved on one stops reminding on the other after the next look. All PCs need 0.33.0 or newer.
- **Fasting and prayer records:** linking joins the days of both PCs. If both have a different mark for the same day, the linked one stays, but a fast you did always counts more than a plan. An automatic qadha plan on the PC you link gives way to the linked one, and days planned by hand stay. The records as they were are kept as `fasting.json.before-link` and `prayer-log.json.before-link` in `%LocalAppData%\MochiDock`.
- **Your own server instead of a cloud folder:** share a folder on a PC that is always on, and choose its `\\server\folder` address on each PC. First open that address once in File Explorer, sign in and tick **Remember my credentials**. Do not use a drive letter: MochiDock runs as administrator and may not see it. While the server is off, each PC keeps working with its own copy and catches up later.
- **Phone clipboard** (off by default) is for a phone app that uses the same folder. Text sent from the phone is copied on every linked PC where this is on, and **Send to phone** in the Clipboard tab sends one text back. Only what you send on purpose goes into the folder, and it is removed after ten minutes.
- **Stopping:** untick a group and its settings stay as they are on each PC. **Unlink** ends everything, My days included.
- **The city is not shared.** Weather and prayer times follow where a PC is, so each PC keeps its own. The prayer sound is not shared either, so it can be silent at work.
- **Also kept on each PC:** monitors, positions, interface size, audio devices, volume, folders, ports, temperature limits and games, because they depend on the PC; and passwords, the privacy screen PIN, calendar links, email accounts and the WhatsApp server, because they are private. Mochi's care streak and accessories, petting, focus time, finished-task counts and message counts are about what happened on that PC.
- **Where the data goes:** only into the folder you chose, one file for each PC (`MochiDock-settings-….json`). In OneDrive it is stored online like your other files, and the administrators of a work account may be able to open it.

## Troubleshooting

- **Windows SmartScreen warns on first run:** the installer is not code-signed. Choose More info, then Run anyway.
- **Settings were lost or overwritten:** MochiDock keeps a daily copy of the last three days. Settings > Updates & Data > **Restore a daily copy** brings back the settings or the tasks; what you had is kept as "before the last restore or link". If MochiDock does not start, do it by hand: the copies are in `%AppData%\MochiDock` (`settings.backup-yyyyMMdd.json`). Quit MochiDock from the tray, copy the backup over `settings.json`, then start it again. Tasks have the same daily copies: `tasks.backup-yyyyMMdd.json` goes over `tasks.json`.
- **Downloads says "ffmpeg required":** install ffmpeg into one of the folders above, or put it on PATH.
- **WhatsApp stays "Not linked yet":** open the QR dashboard again and rescan; use **Reconnect**.
- **Discord shows nothing:** the toast listener is unproven for unpackaged installs.
- **Phone drop and a shared GOWA server use plain HTTP on the local network:** both need a secret (phone drop also asks you to approve every upload, and offers only the files you mark), but the traffic is not encrypted, so someone on the same network could read it. Use them only on networks you trust; a shared GOWA server can be reached over Tailscale or an `https://` address instead.
