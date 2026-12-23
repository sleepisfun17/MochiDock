# MochiDock roadmap and handoff

Status as of 2026-12-23. Read this with [AGENTS.md](../AGENTS.md), which has the rules, the architecture and the commands, and [docs/README.md](README.md) for the layout and feature status. Update this file when an item is finished, started or dropped.

## Where things stand

- **Latest tag:** `v0.27.1` (export and import carry the taskbar and, on the same PC, monitors and positions; the privacy screen's size setting changes every part; 0.27.0: the privacy screen fills large displays and slows down PIN guessing; 0.26.1: the dock closes on a click elsewhere after a taskbar readout opened it; 0.26.0 added simpler Settings pages, Add as task on messages, names for pinned texts, keep awake and a music sleep timer, colors for UV and air quality; 0.25.0 added a QR code for Phone Drop, units, dates and actions in the command box, a color picker, checklists in tasks, a month history for habits; 0.24.1 lined up Settings rows; 0.24.0 added a command box over any app, Done and +10 min on task reminders, paste from the clipboard history, text to and from the phone, a habit reminder; 0.23.0 added a What's New page in Settings with every version's changes, an update pop-up that lists all changes and grows with them, and a Settings search that knows related words; 0.22.0 added a currency converter, timer buttons with +1 min and restart, text from the screen, a microphone shortcut with a capsule icon, files from the shelf to the phone; 0.21.0 added copied images in the clipboard with Copy text, quick timers, exchange rate alerts, a low disk space notice; 0.20.0 added search and task notes in Today, Focus on this, own focus lengths, UV index and air quality, finished tasks stay listed on the day they were done; 0.19.0 added dates and a preview line in quick add, the next 7 days list, Repeat ends, restoring a daily copy from Settings, an optional prayer log; 0.18.0 added iftar countdown in place of the weather, undo for deleted tasks, task backups and cleanup, more repeats, a second clock; 0.17.0 added repeating tasks, the Ramadan countdown with an optional imsak reminder, the AI usage history chart, and notification access followed while running; 0.16.0 added holiday updates and joint leave, second launch opens the dock, yt-dlp updates; 0.15.x added AI usage accuracy, live agent status, the taskbar AI block and Today hover cards; 0.15.3 cut idle disk I/O; 0.15.4 and 0.15.5 fix the Mailspring, agent status and token total problems found by auditing it; 0.15.6 fixes lost WhatsApp messages, wrong repeating calendar events and smaller problems from a wider audit). See [CHANGELOG.md](../CHANGELOG.md).
- **To check in the app (0.27.1):** export the settings, change the taskbar items, font and position, the dock's monitor and the interface size, then import the file: everything returns without a restart. Try the privacy screen in Small, Medium and Large.
- **To check in the app (0.27.0, privacy screen):** press Ctrl+Alt+L with music playing (lyrics follow the song, the bar moves), without music, on the main display and with other displays black. Wait a few minutes: the parts fade and move one after another. With a PIN: five wrong ones start a 30 second countdown, Esc still closes the box, and the right PIN works afterwards. Try Pure black, each size, and Full preview with many notifications.
- **To check in the app (0.26.1):** click a taskbar readout, leave the mouse off the dock and click the window you were using: the dock closes. Do it again with Alt+Tab, with another readout (the card changes and stays), from the right-click menu, and with the dock pinned (stays open).
- **To check in the app (0.26.0):** press Add as task on an email, a WhatsApp message and a copied text: the dock closes, the box has the keyboard, and Enter adds the task with its note; try a message with a date. Pin a text, press Name, type "address", then type that in the command box; with Save pinned items on, restart and see the name again. Type "awake 1 min" with a one-minute display timeout in Windows, and see `powercfg /requests` list MochiDock while it is on. Play music in a browser and in Spotify, type "music off in 1 min" and see both pause; type it again and cancel. In the Controls tab right-click both tiles. Look at the UV and air quality colors on the Weather card and in the taskbar's weather pop-up. Open each Settings page, unfold its parts, and search for "suhoor" and "quiet hours".
- **To check in the app (0.25.0):** start Phone Drop and scan the code with the phone's camera, in a light and a dark theme. In the command box try "5 miles in km", "days until 8 Feb", "time in Tokyo", "mute mic" and "unmute", "snooze 5 min" and "resume", a game's name and a tab's name. Settings > Shortcuts > Pick a color on: press Ctrl+Alt+P on each display (above all one with another scale, or HDR), click a known color and paste it; try the arrow keys, Esc, and Pick color in the Clipboard card. In Today add "Pack: passport, charger", tick the steps, change them with Edit steps, and tick off a repeating task that has steps. In Countdowns open History, tick yesterday, then restart and see it kept.
- **To check in the app (0.24.0):** Settings > Shortcuts > Command box on: press Ctrl+Alt+T in a browser, try "tea 1 min", "5000 yen", "125000 * 11%", "charger" and a task, on each display; after Esc the browser has the keyboard again. Paste from history on: press Ctrl+Alt+V in Notepad, a browser and a terminal, and press 2; try a pinned item and an image. Add a task due in 2 minutes and use +10 min, then Done, on its reminders. Start Phone Drop, open the link on the phone, send a link to the PC and paste it; in the Clipboard card press Send to phone and copy the text on the phone (Android and iPhone). Settings > Notifications > Habit reminder on with a time a minute ahead and a habit not ticked: one notice, and no second one that day.
- **To check in the app (0.23.0):** type "ocr" in the Settings search and open the page it finds. Settings > What's New: open and close versions, search "clipboard", Esc clears the search and a second Esc closes Settings. After updating, Full notes in the dock's banner opens the page, with What's New in view and selected in the sidebar. The new pop-up first shows when updating from 0.23.0 to a later version: check that it stays on the screen, opened from the dock and from Settings.
- **To check in the app (0.22.0):** in FX rates type "5000 yen". In the Focus card start "tea 1 min" twice: a Tea button appears; try +1 min and ↻. Settings > Shortcuts > Copy text from the screen on: press Ctrl+Alt+C on each display (above all one with another scale), drag over a line of text and paste it; try Esc, and Text from screen in the Clipboard card. Mute microphone on: press Ctrl+Alt+M during a test recording and see the red icon come and go; mute in Windows' own settings and see it follow. With only the clock in the capsule (weather and prayer off) the whole time is visible. File shelf: mark a file Send to phone, start Phone Drop, open the link on the phone, download it, then take it back and refresh the page; try a large video, and an iPhone if there is one.
- **To check in the app (0.21.0):** Settings > Tabs & Modules > Keep copied images on: take a screenshot (Win+Shift+S) and see it in the Clipboard card, paste it elsewhere after Copy, try Save as… and Copy text (also with Japanese text), and check that a password manager's copy stays out. In the Focus card type "tea 1 min": the capsule shows nothing until the notice and sound at the end. In FX rates set an alert just past the rate now and wait for the notice. Settings > Hardware & Power > Low disk space at 100 GB: a notice comes within a couple of minutes if a drive has less than that; set it back after.
- **To check in the app (0.20.0):** in Today, tick a task without a date and see it stay crossed out; press the magnifier, type part of a task or event and click a result; add a note with a link to a task and open the link from the row; close the dock while typing a note and see it kept. Choose Focus on this, let it run a few minutes, press ✕ and see the minutes on the task. Settings > Notifications > Focus timer: set 1 minute with Start the break by itself and let it end. The Weather card shows UV and Air.
- **To check in the app (0.19.0):** in Today, type "Test tomorrow 10:00" and read the line under the box, add it and find it with the week button; set Repeat > Repeat ends on a repeating task. Settings > Updates & Data > Restore a daily copy: restore yesterday's tasks, then "before the last restore" to get today's back; do the same with the settings. Settings > Weather & Prayer > Prayer log on: the Prayer tab gets Log; tick prayers, mark one missed and make it up, then restart and see them kept.
- **To check in the app (0.18.0):** in Today, delete a task and press Undo, then use Clear finished tasks and Undo it; add "Test every 2 days until" a date next week and look for the faint dots and the gray line on those days; Settings > Calendar > Second clock shows the city in Today and changes on the minute; after a restart `%AppData%\MochiDock` holds `tasks.backup-` with today's date. From 8 February 2027, with weather in the capsule and the fasting tracker on: the countdown replaces the weather 30 minutes before iftar, the weather comes back after it, and the taskbar says Iftar.
- **To check in the app (0.17.0):** add "Test every day" in Today, tick it and see tomorrow's appear, untick it and see it go; try Repeat and Skip in the `⋯` menu. AI usage > Usage history opens, the spans switch and hovering names a reading. Turn Windows' notification access off and on again: Settings > Discord & Other Apps follows within about 5 seconds and new Discord messages arrive (if they do not, note it: Windows may need a restart after all). From the evening of 7 February 2027, with the fasting tracker on: the Prayer card shows the imsak and then the iftar countdown, the badge shows it in the last 30 minutes, and the imsak reminder comes with its tone during quiet hours.
- **To check in the app (0.16.0):** starting MochiDock again opens the dock with the keyboard in it; Settings > Calendar > Holiday dates > Update now works; 24 December 2026 is orange with Indonesia on, and red with **Count joint leave as days off**; a download works with MochiDock's own yt-dlp (no other copy on PATH).
- **To check in the app (0.15.6):** music in Zen shows "Zen Browser"; a "last weekday of the month" event shows once; several WhatsApp messages sent quickly to one chat all arrive; Health shows few or no issues after a normal day.
- **To check in the app:** select cards on Email, Discord, WhatsApp and Apps with animations on and off (look for `Selection motion` in `mochidock.log`); walk tab changes, list reorders and the hover cards; check the place line on the prayer card.
- **Checks:** every check passes on `main`: the build with warnings as errors, `MochiDock.Tests`, `MochiDock.AppTests`, all 21 render harnesses (rerun 2026-12-22; `verify-card-design`, `verify-clock-weather-balance` and `verify-taskbar-readout` were repaired after 0.13.0 to 0.15.x changes), `git diff --check` and `scripts/check-docs.ps1`.

## Waiting for a person (runtime checks)

Agents never launch `MochiDock.exe` (see AGENTS.md section 3), so these need the user on a real PC. Record the results in the human runtime checklist in [docs/README.md](README.md).

**0.7.0-beta features (2026-12-14):**

- **Taskbar readouts after RDP:** connect over Remote Desktop, disconnect, sign in at the PC and check every enabled monitor still shows its readout; repeat after sleep.

- Game icons: a Steam `.url` shortcut and both Riot tiles show real icons; a custom icon survives a restart.
- Games tab: add an .exe and a desktop shortcut, launch both (the game must not run as administrator), play for a few minutes and check the hours.
- Riot switcher: sign in with "Stay signed in", save each account, then launch League and VALORANT from both accounts; check the client opens signed in and the game starts.
- Settings: walk the reorganized pages in both a light and a dark theme.
- Full-screen YouTube in Zen Browser keeps the normal dock; a real game still switches to gaming mode.
- Vertical monitor at 125%: taskbar readouts stay clear of the app icons.

1. **Network speed and usage totals** (needs the admin app on a real PC):
   - Run an Ookla speed test while recording the adapter counters (as before). The dock's and taskbar's peak should match the recorder, about the Ookla Mbps divided by 8, in MiB/s.
   - If it still reads high, the `Network` warning in `%LocalAppData%\MochiDock\logs\mochidock.log` names the adapter and byte delta behind it.
   - Stats > Network, USAGE box: Today / Month / Year / All time grow; lock the PC for a few minutes while downloading, unlock, and the totals include the download.
   - Restart MochiDock: the totals stay, and nothing is added for the time it was closed. Settings > Updates & Data > Reset usage totals asks first and then zeroes them.
   - Check the USAGE rows fit in the 196-wide column in both themes (nothing clipped, the card no taller than before).
2. **Settings window:**
   - Click through all 19 sections in Default and Matcha.
   - Record each shortcut in Settings > Shortcuts by pressing keys, and check that each one fires.
   - Search for "discord", "charger" and "do not disturb", and check that the matching row is scrolled to and blinks.
3. **Tray icon menu:**
   - Check the groups: Open, Dock, Notifications, Privacy, Display (Monitor and Resolution), Settings.
   - Check that the Start with Windows check follows the logon task.
   - Check that Settings… keeps an open window on its section.
   - Check that the Privacy screen and Toggle resolution labels hide their key while that shortcut is off.
4. **Quick settings card:**
   - Check the five groups.
   - Check that Pin stats to capsule, Desktop companion and the Privacy screen button work, that Display moves the dock and that Native and Gaming switch the resolution and follow a switch made from the tray or hotkey.
   - Check that the mascot dropdown changes the mascot.
   - Check that every "›" link opens its section.
5. **WhatsApp:** type a reply without sending it, then mute that chat. The card must move to the next chat with an empty reply box. Normal replies, reactions and read sync must still work.
6. **Discord:** opening a message in Discord must remove its dock item within about a second.
   - This needs Windows notification access. Check that Health shows it as allowed first.
   - If items vanish as soon as they arrive, Discord's toasts are not kept in Action Center.
7. **Links and folders open with normal rights:** the Quran link, a meeting Join link, Show in folder on a download, and Mailspring from an email.
8. **Release lifecycle (MD-16):** a clean install, an update from an older version (v0.7.0-beta to the next release covers it), and uninstalling with data kept and with data deleted. Use a spare PC or a virtual machine for the clean install.
9. **Join from a meeting reminder:** turn on **Settings → Calendar → Event and task reminders** before a timed calendar event with a supported conferencing link enters its lead window. In Default and Matcha, check that **Join** opens the exact link in the usual browser with normal rights, dismisses the notice and leaves the dock collapsed. Check that the text of a separate reminder opens Today. With two meetings due together, Join should open the one named in the notice. Try a task, an event with an unsupported link, and a combined reminder whose first item is a task. Each should show only the text action. Let one meeting reminder expire, and confirm the action disappears. While gaming, confirm the reminder appears as a text line without Join.
   - Using a feed you control, refresh it while the notice is visible. If the same occurrence has a new supported link, Join opens it. If the occurrence is removed or loses its supported link, the notice reclaims the button's space.
10. **Email and Discord cards:** in Default and Matcha, receive two messages per source, select an older one, dismiss an item, and dismiss the final card with the dock pinned and unpinned. Check that the capsule rotates across sources and resumes the prior card when the queue empties. Check that Email Open uses the selected message, Summary Open Mail uses the newest, Mark Read appears for supported accounts, and Copy Code copies the shown message's code. For Discord, open a message in Discord or clear its Windows toast and confirm the corresponding dock item disappears. Check that new messages are still held during snooze or gaming Do Not Disturb and that the summary counts them as before.

11. **Keyboard and Narrator (MD-14):** reach and use the dock, every card and the Settings window with the keyboard alone, and with Narrator on. Tray activation must give the dock keyboard focus, the WhatsApp recipient rows must be selectable with the keyboard, and the Today calendar must keep focus when it redraws.

12. **Countdowns tab:** with a Google (.ics) calendar linked, in Default and Matcha:
    - All-day events in the next 60 days are listed with the calendar's color dot, holidays with flags and the birthday with the drawn purple cake. A calendar entry on a holiday's date with the same title is not repeated.
    - The capsule never shows a countdown.
    - Tick and untick a habit chip, delete one from its right-click menu, and add one with "+" (finish with Enter, and once with Esc). Each time, moving the mouse away must collapse the dock.
    - Ticked chips, open chips, the "+" chip and the "New habit" box are all the same height, and ticked chips still react to hover.
13. **Local dashboard pipe** (`\\.\pipe\MochiDock.Dashboard`), with the admin app running, from a normal (non-elevated) PowerShell:
    - With Settings > Updates & Data > Local dashboard pipe off (the default) the script cannot connect; turn it on and it connects without a restart; turn it off and the script sees the pipe close.
    - `pwsh -NoProfile -File tools/dashboard/Test-DashboardPipe.ps1` connects and prints a snapshot at once with the playing track, album art length, CPU, GPU, RAM, volume and capsule text, plus weather, the FX pairs, the next prayer, today's events, AI usage and the Pomodoro state matching their cards.
    - Send `{"cmd":"custom_action","actionId":"pomodoro:toggle"}` (the Pomodoro starts, then pauses), `pomodoro:reset`, and `fx:chart:<one of your FX pairs>:1M`: within a few seconds the state carries `fx.chart` with at most 96 values; `fx:chart:off` removes it, and a pair not on the FX card acks "unknown pair".
    - Send `{"cmd":"play_pause"}`, `next_track`, `prev_track`, `toggle_mute`, `{"cmd":"set_volume","value":25}` and `{"cmd":"custom_action","actionId":"show:Weather"}` with `-Command`; each acks `ok` and acts like the dock's own controls (the volume bar shows).
    - Close and rerun the script several times, and connect a real WigiDash widget: it reconnects every time, and the dock never stutters while a client is connected or stalled.
14. **AI usage rows** (0.6.7): every card in the AI usage tab lists its limits shortest window first (5 hours, then 7 days, then month). With the Antigravity IDE closed, its card shows the last live reading with a grey **Last seen HH:mm** chip, also after a MochiDock restart, and the renewal countdowns keep running.
15. **Long romanized lyric lines** (0.6.6): with a lyric line whose romanized reading is wider than the capsule, the reading scrolls with the line's timing instead of ending in "…".
16. **Media art tile:** in Default and Matcha, play a YouTube video and a YouTube Short in Chrome or Edge, then a square cover in Spotify. The frame is centered (16:9 at 112 wide with a little trimmed from each side, Short narrower, cover square), the corners are rounded, and the title, artist, timeline and control row are not clipped. Beside the 16:9 tile the audio output chip still shows enough of the device name to tell outputs apart, and its tooltip gives the full name.
17. **Outlook helper start** (`[Unreleased]`; needs classic Outlook):
    - Run a build with the fix (installed, or republished to `Publish\`). Task Manager shows `MochiDock.OutlookHelper.exe` running from that copy's own folder (`C:\Program Files\MochiDock` when installed, `Publish\OutlookHelper` when portable), and new mail arrives.
    - Windows Event Viewer > Application gets no new ".NET Runtime" event 1023 for the helper.
    - With the app closed, rename that copy's `MochiDock.OutlookHelper.dll`, then start it: Settings > Health shows Email "Needs attention", nothing is restarted and no event 1023 appears. Restore the file and press Check again: mail works.
18. **AI usage: Antigravity CLI, token lines and rate limits** (0.12.0, token fix 0.12.1):
    - Sign in with `agy login`, close the Antigravity IDE and press Refresh on the AI usage card: Antigravity shows **Live** with the 5-hour and 7-day bars from `agy usage --json` (Claude and GPT pools appear when enabled).
    - Claude Code, Codex and Antigravity show a `Tokens today` or `Tokens (7d)` line from the local session logs; it stays hidden when there are no logs.
    - Press Refresh on Claude Code several times in a row: when Anthropic answers 429, the card keeps the last bars with a `Rate-limited, as of HH:mm` chip (or the Claude app's reading) instead of `Error 429`, and Refresh waits at least 60 seconds for Claude.
19. **Card settings gear** (0.12.0): open every tab in Default and Matcha. Each card with a header row shows a gear in that row (Weather, Prayer's Schedule/Fasting row, Today, Countdowns, Week, FX rates, WhatsApp, Email, Discord, Apps, Downloads, File shelf, Controls' Displays row, AI usage, Clipboard, Room); it covers no other control, opens the matching Settings section, and Stats, Media, Pomodoro, Script and Games show none. Also check the FX rates trend chip lines up with its gear and the five Week tiles end flush with the chart card below.
20. **AI usage: weekly cost of a 5-hour window** (0.13.0): keep MochiDock running with the AI card open (or alerts on) while you use Claude Code, Codex or Antigravity for an hour or two. A line such as `5h ≈ 9% of weekly · 3.1 full windows left` appears under the bars once the 5-hour bar has moved about 30 points in total; Antigravity shows one line per model group. It stays hidden when nothing has moved, and a reset or a closed app does not corrupt it. `%LocalAppData%\MochiDock\ai-limit-history.json` holds the readings (30 days).

### Broader checks (not blocking a release)

Left over from the 2026 codebase audit. None of them blocks a release; do them when there is a chance, and record the results in the human runtime checklist in [docs/README.md](README.md).

- **Display and Windows:** high contrast and reduced motion; mixed-DPI and negative-coordinate monitor layouts; unplugging and reconnecting a monitor; restarting Explorer; dock hover and collapse in every theme; Exclude from screen capture against a real capture tool.
- **Messaging and providers:** GOWA read sync with several linked accounts; Outlook Classic through the installed non-elevated helper; IMAP over TLS and Mark as read against a real test mailbox; Windows notification access on an unpackaged install; AI provider sign-in and how fresh each provider's numbers are; Phone Drop with a real phone through the Windows firewall.
- **Performance and hardware:** baseline numbers for cold start, idle and gaming CPU use, UI-thread latency and memory over a long session; lock, display-off, resume and exit while a game is being captured; how well the hardware fallbacks match real sensors on other PCs.
- **Deployment and recovery** (beyond item 7): the portable copy, the scheduled logon task, and credential removal (mail passwords, the WhatsApp server login, calendar links) both from Settings and by the uninstaller.

## Next work, in order

1. **Translations** (large): Japanese and Indonesian.

## Done, awaiting runtime verification

- **Taskbar readout OLED care** (the existing Settings > Display > Screen care switch and dim delay now also cover the taskbar readout, with a separate on-by-default "Burn-in protection" toggle in Settings > Taskbar; `OledCarePolicy.ShouldDimTaskbar`, `ClampTaskbarShift`, `TaskbarPillAlpha`, `TaskbarOledFrame`; `TaskbarAppearance.Oled`; `TaskbarReadoutRenderer`; `TaskbarReadoutWidget.ComputeOledFrame`). Builds and unit and render tests pass. Runtime checks: (1) mixed DPI, for example 100 % and 150 % taskbars with the readout on both: the shift is whole-pixel sharp; (2) dark and light Windows taskbars: dimmed text stays readable and warn red and active green stay distinguishable; (3) placement `LeftOfTray` and `AfterTaskButtons` (centered and left-aligned task buttons), the Left zone with and without the Win11 widgets button, monitor mode `RightOnly`: the gap to the tray and buttons never changes over a full shift loop; (4) background plate on and off, and a Windhawk clear or acrylic taskbar; (5) idle past the dim delay dims within about a second, input brightens within about a second, hovering the strip brightens at once, and hover cards and clicks still work while dimmed; (6) the strip does not shift while the pointer is on it or its hover card is open; (7) the prayer pill is calm and borderless while dimmed and pulses again when bright; (8) no shift or dim step while locked or the display is off, and the strip is bright after unlock; (9) Explorer restart, a small-icons taskbar and a tall Windhawk taskbar: no clipped glyphs; (10) turning OLED care off removes the 6 px margin within one tick; (11) CPU use is unchanged with OLED care on. On a tight taskbar the extra 6 px can drop one block.
- **Controls tab** (Settings > Tabs > Controls, `ShowQuickControlsTab`, off by default; `Views/Cards/QuickControlsCardView`, `Services/QuickControlsService`, `ExternalMonitorService`, `SystemTogglesService`, `MochiDock.Core/QuickControls.cs`) has toggle tiles for Wi-Fi, Bluetooth, mobile hotspot, microphone mute and dark mode, an output volume slider with mute (the shared `AudioEndpointService`), and a Displays list: brightness for the built-in panel (WMI) and brightness and contrast for each external monitor that answers DDC/CI (`dxva2`; monitors that do not answer are not listed; the input-source switch was removed because it was not used). The card is 335 tall and the Displays list scrolls past four displays. Services are created when the card loads and disposed when it unloads; mic, theme and hotspot are re-read every 3 s while it is open; slider writes are coalesced to the newest value. Builds and unit tests pass. Runtime checks: (1) each switch changes the real setting and follows a change made in Windows; (2) the hotspot starts and stops (it needs an internet connection to share and Wi-Fi on); (3) every monitor with DDC/CI on appears and its sliders change the real monitor, with three monitors; (4) a monitor without DDC/CI, or a desktop, shows the hint; (5) mic mute follows the Windows sound settings; (6) both themes and the card height; (7) the brightness presets under the Displays heading (Day 80, Night 30, Movie 50 by default; up to 6, `BrightnessPresets` in settings) set every display; a preset stores each monitor's own brightness and contrast by monitor name (a monitor it does not name gets the first one's levels), the preset that matches the sliders is highlighted, a save shows a check for a moment, and a click always writes to the monitors; right-click a preset for "Save current levels here", "Rename" and "Delete" (the last preset cannot be deleted), "+" adds one; the sliders re-read the monitors every 9 s while the card is open; monitor names come from the EDID through `QueryDisplayConfig` (two of one model are numbered); (8) with this working, turn off the brightness control in PowerToys so the two do not fight.
- **Show mascot switch** (Settings > Mascot > Visibility, `AppSettings.ShowMascot`, default on) hides the mascot in the resting capsule, the expanded header and the gaming and prayer capsules, stops all mascot timers and continuous animations while hidden, collapses the resting capsule into a balanced pill (and shows mini album art on the left during Media so lyrics stay centered). Compiles and all tests pass; not run in the app. The Desktop Companion and the Room tab keep their own switches.
- **Join from the meeting reminder** adds a capsule button for the displayed occurrence's current allowed conferencing URL. Unit tests cover occurrence matching, STA tests exercise the Join click with a fake launcher, and the layout harness uses the production capsule width. See check 8 above.
- **Email and Discord view models** own card history, selection and actions. The queue, rotation and announcement routing stay in `MainViewModel`. STA tests use a fake dock, mail service and Discord launcher. See check 9 above.

## Known limits (not bugs)

- **Replying to Discord from the dock is not possible.** Windows offers no way to use another app's notification buttons, and Discord's private API is off-limits. The dock opens Discord but cannot open the exact chat, because the notification listener exposes no launch arguments.
- **Notification access is one Windows permission for every app.** While Windows denies it, Discord and other apps stay silent. MochiDock checks it every 5 seconds and connects once it is allowed; Microsoft does not document whether a running app always sees that, so a restart stays the fallback.
- **CPU temperature without PawnIO is an estimate** and is never used for alerts.
- **Outlook support is Classic Outlook only**, read through the non-elevated helper.
- **Countdowns come only from linked .ics calendars** (for example Google). There is no Outlook or Windows calendar source, and manual countdowns were removed (old entries stay in settings JSON but are not read). A repeating all-day event, such as a daily WFH, shows one row per day.
- **WPF draws emoji in monochrome**, so coloured markers (the birthday cake, holiday flags) are drawn as vector shapes, not emoji.

## Prompts for agents

The user works on `main` directly, one agent at a time. Paste the first prompt to continue work, and the second to review what an agent committed. Run agents one after another, never two at once on the same checkout.

### Continue the work

```text
You are working on MochiDock, a Windows WPF "dynamic island" overlay (.NET 10) at the repository root.

Before anything else, read these in order and follow them:
1. CLAUDE.md, then AGENTS.md (the authoritative guide; sections 1-7 are the rules, section 8 is feature notes).
2. docs/ROADMAP.md: where things stand, the runtime checks waiting for a person, and the next work in order.
3. docs/README.md: layout, commands, the render-harness list and the human runtime checklist.
If docs and source disagree, the source wins; fix the doc in the same change.

Task: take the first item under "Next work, in order" in docs/ROADMAP.md that is not blocked by a runtime check. If the top item is the release, do not release: say it is waiting for the user's checks and take the next item. Before you write code, state in a few lines which item you took and your plan.

Hard rules:
- Work directly on main. Before starting, run git pull so you have the latest origin/main, and make sure git status shows no uncommitted changes. Note the commit hash main is on before you start.
- Commit to main when the checks pass. Push only when the user tells you to.
- Never launch MochiDock.exe (it needs Administrator and a global single-instance mutex). Leave runtime checks to the user and never claim a check you did not run.
- Commit messages: no attribution lines (no Co-Authored-By, no "Generated with", no session links).
- Keep the MochiDock storage, registry and mutex identities. Old settings JSON must still load.
- Do not copy or port code from other projects. Anything taken from elsewhere must be credited in THIRD-PARTY-NOTICES.txt.
- UI: theme DynamicResource brushes only (check Default and Matcha); update bound collections on the UI dispatcher; new async work needs ownership, cancellation and stale-result handling.
- Settings are saved only through MainViewModel.UpdateSettings / SaveSettings (a test enforces this). A new Settings row needs its words in the section's keywords in MochiDock.Core/SettingsSections.cs (SettingsSearchCoverageTests enforces this).

Before you say you are done, run these from the repository root and report the real results:
- set CI=true, then: dotnet build MochiDock/MochiDock.csproj -c Release   (warnings are errors)
- dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release
- dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release
- every tools/verify/verify-*.ps1, one at a time, after the build (never while building)
- git diff --check and pwsh -NoProfile -File scripts/check-docs.ps1
For documentation-only changes, run only the last two.

When you finish:
- update docs/ROADMAP.md (move the item to done or note progress, and add the runtime checks your change needs);
- update AGENTS.md and CHANGELOG.md ([Unreleased]) where behavior changed;
- commit to main and report: the starting hash, the new commit hash(es), what changed, the check results, and the exact runtime checks the user should do.
```

### Review an agent's work

Replace `<OLD-HASH>` with the commit `main` was on before that agent started (its report gives it).

```text
You are reviewing work another agent committed to main in MochiDock, a Windows WPF overlay (.NET 10) at the repository root. You review only; do not fix anything unless I ask.

First read CLAUDE.md, AGENTS.md (sections 1-7 are the rules) and docs/ROADMAP.md.

What to review: the commits added to main after <OLD-HASH>
(git pull, then: git log <OLD-HASH>..HEAD and git diff <OLD-HASH>..HEAD).

Check, and report each point with file:line evidence:
1. Scope: does the change do what its commits and docs/ROADMAP.md say, and nothing unrelated?
2. Correctness: read the changed code properly. Look for logic errors, missing null and edge cases, state changed off the UI dispatcher, async work without cancellation or stale-result handling, timers or listeners not stopped on shutdown, and exceptions swallowed without AppLog.Warn.
3. Rules from AGENTS.md:
   - theme brushes only;
   - settings saved only through MainViewModel;
   - new Settings rows searchable;
   - old settings JSON still loads;
   - no storage, registry or mutex identity changes;
   - no code copied from other projects without credit in THIRD-PARTY-NOTICES.txt;
   - no attribution lines in commits;
4. Tests: is new logic covered (Core tests in MochiDock.Tests, view models in MochiDock.AppTests with a fake host)? Would the tests fail if the bug they target came back?
5. Docs: are AGENTS.md, CHANGELOG.md [Unreleased] and docs/ROADMAP.md updated and accurate against the source?
6. Run the checks yourself on main and report the real output. Never launch MochiDock.exe.
   - set CI=true, then: dotnet build MochiDock/MochiDock.csproj -c Release
   - dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release
   - dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release
   - each tools/verify/verify-*.ps1, one at a time, after the build
   - git diff --check and pwsh -NoProfile -File scripts/check-docs.ps1

Report:
- A verdict: good as is, needs a follow-up fix, or should be reverted.
- Findings ordered by severity (blocking, should fix, nit). Each one gets: what is wrong, where, why it matters, and the fix you suggest. A blocking problem is fixed by a new commit, or by git revert if the change should go.
- Which checks you ran and their results, and which runtime checks still need the user.
Do not mark anything verified that you did not actually run.
```

## The 2026 codebase audit

The local audit (findings MD-01 to MD-18) has been retired. Its fixes are in the source and in [CHANGELOG.md](../CHANGELOG.md), and everything that still needs a person is in the checks above (items 7 and 10, and the broader checks).
