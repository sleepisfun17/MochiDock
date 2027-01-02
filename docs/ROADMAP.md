# MochiDock roadmap and handoff

Status as of 2026-12-29. Read this with [AGENTS.md](../AGENTS.md), which has the rules, the architecture and the commands, and [docs/README.md](README.md) for the layout and feature status. Update this file when an item is finished, started or dropped.

## Where things stand

- **Latest tag:** `v0.37.0`. What each version brought is in [CHANGELOG.md](../CHANGELOG.md).
- **Not yet confirmed in the app:** most of 0.16.0 to 0.37.0. The list is under [New features to try](#new-features-to-try-0150-to-0370).
- **Checks:** every check passes on `main`: the build with warnings as errors, `MochiDock.Tests`, `MochiDock.AppTests`, all 22 render harnesses (all rerun for 0.37.0), `git diff --check` and `scripts/check-docs.ps1`.

## Waiting for a person (runtime checks)

Agents never launch `MochiDock.exe` (see AGENTS.md section 3), so these need the user on a real PC. Record the results in the human runtime checklist in [docs/README.md](README.md).

### New features to try (0.15.0 to 0.47.0)

Tick a line when it works, and note the version. Delete a group when all of it is ticked.

**Visual weather micro-tiles (0.47.0)**

- [ ] Open the Weather tab in both Default and Matcha themes: verify the 5 visual micro-tiles (mini Wind compass with N tick & arrow, Feels like segmented bar, Humidity fill bar, Pressure scale bar, and Sun daylight arc) render crisply without clipping.

**Rich weather metrics (0.46.0)**

- [ ] Open the Weather tab in both Default and Matcha themes: Feels like, Humidity, Pressure (with `↑`/`↓`/`→` trend arrow and tooltip), and Sun (`HH:mm / HH:mm`) appear cleanly between the header and the hourly strip without clipping the 3-day cards.
- [ ] Activate the Privacy Screen with Weather enabled: the dimmed details line (Feels like, Humidity, Wind, UV/Air, Pressure, Sunrise–Sunset) sits calmly beneath the main weather summary and scales cleanly without overlapping the hourly strip or notifications.

**App level bars (0.41.0)**

- [ ] Play music in one app and open Control Center: only that app's green bar moves, also while you drag its slider, and it is gone a moment after you pause.

**Phone clipboard (0.41.0)**

- [ ] With a shared folder chosen and Phone clipboard on, a text sent from the phone app is copied on this PC within a few seconds.
- [ ] **Send to phone** in the Clipboard tab says "Sent to phone", and the phone app gets the text.
- [ ] Link two PCs through a network folder (`\\server\folder`): both say they are linked, also after a restart, and nothing freezes while the server is off.

**Control Center fixes (0.40.6)**

- [ ] Open Control Center from the tray, open its audio output menu, then click another app: the menu and Control Center both close.
- [ ] Open it with the shortcut: `Tab`, the arrow keys and `Space` work, `Esc` closes an open menu first and then the window, and typing goes to the app used before.
- [ ] Interface size 125% or 150%: the "⋯" tabs menu and the Control Center menus have the same size as the rest.
- [ ] Save two presets with a different contrast: clicking them in Control Center changes the contrast too. Close it right after a click: the level still changes.
- [ ] Drag an app's volume for longer than 2 seconds: the drag is not interrupted. (Press anywhere and drag was confirmed by the user in 0.40.7.)
- [ ] Long app volume list: the wheel over a slider changes that app, elsewhere it scrolls, and a running scroll does not change a slider that passes under the pointer. Same for the monitor sliders in Control Center.

**Control Center non-blocking taskbar dismissal (0.40.2)**

- [ ] Open the Control Center flyout from the tray, then click another app or tray icon on the Windows taskbar: the flyout closes and the clicked taskbar app/icon activates on that same first click without needing to close the flyout first.
- [ ] Click the Control Center tray icon again while the flyout is open: it toggles closed cleanly without reopening.

**Control Center tray scroll, icons, display sliders & volume scroll step (0.40.1)**

- [ ] Hover over the Control Center tray icon and scroll the mouse wheel: master volume changes by 5% per notch (or the chosen step), the slider above the icon shows it, and the tray tooltip updates with the live percentage. Middle-click toggles mute.
- [ ] Settings > Music & Lyrics > Volume scroll step: switch between 1%, 2%, 5%, and 10% and verify scrolling on the compact capsule, Media card, Controls tab, app mixer, and Control Center tray icon all follow it.
- [ ] Open the Control Center flyout: all 6 quick toggle tiles show crisp vector icons that tint green when active, and the Displays card below them shows live brightness sliders for each adjustable monitor (dragging or scrolling updates brightness; clicking a preset updates the sliders too).

**Control Center tray flyout, Controls audio switcher & per-app volume lock (0.40.0)**

- [ ] Settings > Tabs & Modules > Control Center tray icon: turn it on; a separate sliders icon appears in the system tray. Single left-click toggles the themed flyout right above the tray, clicking outside or pressing `Esc` closes it, and right-click shows the quick menu.
- [ ] Controls tab in the dock: click the audio output chip to rotate through cycle devices, click the arrow or right-click to pick any device directly, and switch between Displays and App volume.
- [ ] Pin WhatsApp (or another Store/Electron app) at e.g. 20%, close and relaunch it, trigger a notification sound, and switch audio outputs (speakers ↔ headphones): the app stays at 20% on every output. Unpinning lets Windows manage its volume again.
- [ ] Settings > Shortcuts > Control Center shortcut (`Ctrl+Alt+X`): opens and closes the flyout from another app.

**Game capsule, sounds and 0.38.0 fixes (0.38.2)**

- [ ] Settings > Notifications > Notification volume: moving it plays one pop at the new level, 0% is silent, and the level is kept after a restart and on another speaker or headset.
- [ ] In a game, 10 minutes before a prayer: "Asr in 10 min" shows for about 8 seconds without a sound, then the FPS readout is back. Leave the game before the prayer: the countdown with OK shows, and OK works.
- [ ] In a game, a message from someone on the let-through list shows its text in the capsule.
- [ ] Play a song with synced lyrics and leave the dock closed: the line changes in time with the music.
- [ ] Open and close Stats, then start a game: the GPU load in the capsule keeps changing about once a second.
- [ ] Performance mode on Low resource: Stats keeps a measured CPU temperature (with PawnIO), and a CPU alert still shows under load.

**Security fixes (0.38.1)**

- [ ] Start MochiDock: Stats still shows CPU, GPU, temperatures and clocks as before (DLLs now only load from the app folder and Windows).
- [ ] Settings > WhatsApp in Local mode: Open QR dashboard opens without asking for a password, a phone can be linked, and a new message shows. Restart MochiDock and open the dashboard again.
- [ ] The next one-click update installs and MochiDock starts again; at the start after that, no `MochiDock-Update-*` folder is left in `C:\ProgramData`.
- [ ] Export the settings, change the server of a mail account in the file and import it: the note names the account, and Email says no password is saved.

**Tray volume slider and Windows volume popup (0.45.0, 0.45.1)**

- [ ] Scroll on the tray icon, then move onto the slider: it stays, and dragging, a press on the track, the wheel and the speaker button change the volume. It goes away after the pointer leaves it. The app you were using keeps the keyboard.
- [ ] Scroll and middle-click on the Control Center tray icon: the slider shows above it, follows every step, says "Muted", and goes away after 1.5 seconds. The icon's tooltip does not cover it, the dock stays still, and a click on the icon opens Control Center at once. Try the icon in the overflow popup and the Matcha theme.
- [ ] Scroll over the master volume in Control Center: the Windows volume popup shows and follows the same number. Scroll down to 0: the speakers are not muted. While muted, scrolling keeps them muted and shows no popup. Control Center stays open.

**Mute icon (0.44.1)**

- [ ] Mute the master volume in Control Center and in the Quick controls card: the speaker turns red and crossed out, also when muted with the keyboard, and back again.

**Gusts on the taskbar (0.44.0)**

- [ ] Settings > Taskbar > Weather > Gusts: the taskbar shows "8/13 m/s" and its neighbors move over. Without Wind it changes nothing.
- [ ] The arrow points the same way as in the Weather tab, and the card on hover has Wind and, on a windy day, Strong wind.

**Wind in the Weather tab (0.43.0)**

- [ ] The card fits the taller dock, and the hours, days and the line about strong wind look right with today's forecast.
- [ ] The Windy button opens windy.com at your place in the browser.

**Day log (0.42.0)**

- [ ] Settings > Calendar > Day log, with Today open: the dock grows for the Calendar | Log buttons and shrinks back.
- [ ] Write a line and press Enter, edit it with a double-click and with "...", delete it and press Undo. The dock stays open while you edit.
- [ ] Finish a task: it shows under the log, and today gets a dot. Write something for yesterday.
- [ ] Copy the day and paste it into Obsidian.
- [ ] Tick Day log entries in Link PCs: a line from the phone shows here, and one from here on the phone.

**World clock (0.37.0)**

- [ ] Settings > Calendar > World clock, with Today open: the dock grows for the switch and shrinks back, and the calendar keeps its size.
- [ ] Add Jakarta, London and New York, name one Mom, reorder and remove one. The World clock page follows, and its times change on the minute.
- [ ] Drag across the bars, also past the edge of the dock: the dock stays open and every time follows. The arrow keys do the same, and Now goes back.
- [ ] Leave it on World clock and close the dock: it opens on Calendar. Click a reminder while on World clock: the calendar shows.

**Agents beside a song and the focus timer (0.39.0)**

- [ ] Play a song with synced lyrics and start an agent: the logo fades in where the green bars were, the lyric stays in the middle and the capsule keeps its width. When the agent is done the bars fade back in. Pause and resume the song meanwhile: the logo and the weather swap without a jump.
- [ ] The same with three agents (the capsule grows on both sides), with a Japanese song (two lines), and with Mochi hidden (the album art shows).
- [ ] Start a focus timer with an agent working, with and without the weather: the logo sits beside Mochi, the timer is in the middle and the tomato does not move. Point at the logo in both cases: the list opens under it.

**What the agent is doing (0.36.0)**

- [ ] Start one Claude Code request with the weather in the capsule: the weather makes room for Thinking, Reading, Editing or Running, the capsule keeps its size as the word changes, and the weather returns at the end.
- [ ] The same with Codex and Antigravity. Start two agents: "2 working", and the list shows each one's status without flickering while you point at a row.
- [ ] Turn off Show what the agent is doing (Settings > AI Usage): the weather returns at once and the logo still pulses.

**Agents in the capsule (0.35.1)**

- [ ] Start a Claude Code request: the capsule widens smoothly, the logo pulses between Mochi and the clock, and the clock stays centered and does not flicker. When it ends the capsule shrinks back, and "finished" shows once if it took 10 seconds or more.
- [ ] Let an agent ask something: the edge turns orange, "needs you" takes the weather's place and stays past 15 seconds, and no notice shows as well. Answer it: the weather comes back.
- [ ] Point at the logo: the list opens under it instead of the card, the time counts, and moving into the list keeps it open. Move on to the clock: the card opens as usual. Click a session in Windows Terminal, VS Code, Cursor and T3 Code: its window comes to the front, also from minimized. Dismiss a waiting one: it stays away until it asks again.
- [ ] With lyrics, a focus timer, and a message in the capsule: only the logo shows, without words, with an orange dot when one needs you. Change the volume meanwhile: the logo leaves and comes back. Try Notch style, 125% interface size and Mochi hidden.
- [ ] Settings > AI Usage: Off, Dot only and Logo switch at once. With the desktop companion on, turn on its bubble, drag the companion, and click the bubble: the AI usage card opens.

**Desk scenes (0.35.0)**

- [ ] Settings > Scenes: tick Study and press Test. The volume, quiet mode and a 25 minute focus timer follow, and the capsule shows one notice, not also the volume bar.
- [ ] Give a scene an audio output, a brightness preset and a shortcut. Use the shortcut from another app, and the chip in Controls and in Quick settings; the chip is filled afterwards.
- [ ] Unplug that audio output and switch again: everything else still happens and the notice names the audio output.
- [ ] Ctrl+Alt+T, then "scene stu", "study" and "gaming" (the scene first, then the Settings page).
- [ ] Add a web app's .lnk, a link and an .exe with arguments. They open, and Task Manager's Elevated column says No for them.
- [ ] Give two scenes the same shortcut, or one of MochiDock's own: the page says which is not active.

**Alt+Tab while gaming (0.34.3)**

- [ ] Play for over a minute, Alt+Tab out for ten seconds and go back: no summary, and the FPS readout returns. Close the game: one summary with the whole session, and one new row in the history.
- [ ] Receive a message while playing, then Alt+Tab: a small card with only the count shows after about five seconds, and it closes when you go back to the game.
- [ ] Open a game while a session summary is on screen: the summary closes by itself.

**AMD driver restart (0.34.2)**

- [ ] On a PC with an AMD card, press Win+Ctrl+Shift+B: MochiDock stays open and the GPU temperature returns within about half a minute.

**Taller Fasting tab (0.34.1)**

- [ ] Prayer > Fasting: the dock grows and shows about five planned fasts. Tick one near the bottom: the dock stays open. Schedule goes back to the smaller size, and opening the dock again on Fasting has the right height at once.

**Watch Outlook (0.34.0)**

- [ ] Untick Settings > Email > Outlook > Watch Outlook with Outlook open: new Outlook mail no longer shows, Mailspring mail still does, and `MochiDock.OutlookHelper` leaves Task Manager. Tick it again: Outlook mail shows again.

**Linked tasks, habit ticks, fasting and prayer records (0.33.0)**

- [ ] Tick Tasks and Habit ticks in Settings > Updates & Data > Link PCs on two PCs: both show all tasks, and nothing is missing.
- [ ] Add, change, tick and delete a task on one PC, with the Today tab open on the other. Undo a deletion. Tick a repeating task on both before they sync: one next task.
- [ ] Tick a habit on one PC: it shows on the other, and the Room tab's care streak there does not change. A habit with the same name on both is one habit.
- [ ] Link Fasting records and Prayer records: both PCs show the same number of fasts owed and the same week in the prayer log. Tick and untick a day on each.
- [ ] Set the prayer sound to Silent on one PC: the other keeps its sound.

**My days (0.31.0)**

- [ ] Add 年末年始 (12/29 - 1/3, every year) and a few 有給推奨日 in Settings > Calendar > My days: the Today calendar shows them red and orange, with the name in the line above the list and on hover.
- [ ] Right-click a 有給推奨日 and choose Taking leave: it turns red. The same again takes it back. Mark a holiday as a work day.
- [ ] Copy the code to another PC and paste it there.
- [ ] Choose the same OneDrive (or Syncthing) folder on two PCs: a day added or removed on one shows on the other once the folder has synced.

**Fasting time left (0.31.0)**

- [ ] On a planned qadha day the fasting line in Today and the top of the Prayer card count down to iftar; after Maghrib the line says the fast can be ticked. The capsule keeps the next prayer.

**Backup (0.19.0, 0.27.1)**

- [ ] Export, change the taskbar items, font and position, the dock's monitor and the interface size, then import: everything returns without a restart.
- [ ] Restore a daily copy of the tasks, then "before the last restore or link" to get today's back. The same with the settings. `%AppData%\MochiDock` holds `tasks.backup-` with today's date.

**Capsule notices (0.29.0)**

- [ ] Let Claude Code work for a few minutes, with a long command and a background job: "finished" comes once, at the end, with the project name and the time. No "needs you" in between.
- [ ] Let it ask a question, and let it ask for a permission: "needs you" comes, and goes when you answer.
- [ ] A meeting reminder, a quick timer and a download each show their icon and two lines, and nothing is cut off.

**Privacy screen (0.27.0 to 0.28.0)**

- [ ] Small, Medium and Large each fit the main display; other displays are black. Pure black and Full preview with many notifications work.
- [ ] With music, the lyric line and the bar follow the song. After a few minutes the parts fade and move one after another.
- [ ] With a PIN, five wrong ones start a 30 second countdown, Esc still closes the box, and the right PIN works afterwards.
- [ ] Settings > Privacy > Other displays: test Black and dimmed, then Turn off. The displays come back, the brightness is yours again, and no window has moved. Then lock and unlock with each.
- [ ] While locked, switch another monitor off and on by its power button: it is black when it comes back, and the main display still shows the clock.

**Dock and capsule (0.15.0 to 0.26.1)**

- [ ] Open the dock from a taskbar readout, leave the mouse off it and click another window: it closes. Also with Alt+Tab. Another readout changes the card, and a pinned dock stays open.
- [ ] Starting MochiDock again opens the dock with the keyboard in it.
- [ ] Select cards on Email, Discord, WhatsApp and Apps with animations on and off (look for `Selection motion` in `mochidock.log`); walk tab changes, list reorders and the hover cards; check the place line on the prayer card.
- [ ] With only the clock in the capsule (weather and prayer off) the whole time is visible.
- [ ] Music in Zen shows "Zen Browser".

**Settings (0.23.0, 0.26.0)**

- [ ] Open every page and unfold its parts. Search for "ocr", "suhoor" and "quiet hours" and open what it finds.
- [ ] What's New: open and close versions and search "clipboard"; Esc clears the search and a second Esc closes Settings.
- [ ] When an update waits: the pop-up stays on the screen and in front of the open dock for more than 10 seconds, with a long list scrolling under the dock (fixed in 0.33.1), opened from the dock and from Settings, and Full notes opens What's New, selected in the sidebar.

**Command box and shortcuts (0.22.0 to 0.26.0)**

- [ ] Ctrl+Alt+T in a browser, on each display: "tea 1 min", "5000 yen", "125000 * 11%", "5 miles in km", "days until 8 Feb", "time in Tokyo", "charger", a task, a game's name and a tab's name. After Esc the browser has the keyboard again.
- [ ] "mute mic" and "unmute", "snooze 5 min" and "resume".
- [ ] "awake 1 min" with a one-minute display timeout in Windows: `powercfg /requests` lists MochiDock while it is on.
- [ ] "music off in 1 min" with a browser and Spotify playing: both pause. Type it again and cancel it.
- [ ] Ctrl+Alt+V in Notepad, a browser and a terminal, then 2. Also a pinned item and an image.
- [ ] Ctrl+Alt+M during a test recording: the red icon comes and goes. Muting in Windows' own settings is followed.
- [ ] Ctrl+Alt+C on each display, above all one with another scale: drag over a line and paste it. Esc cancels.
- [ ] Ctrl+Alt+P on each display (also HDR): click a known color and paste it. Try the arrow keys and Esc.

**Today and tasks (0.17.0 to 0.26.0)**

- [ ] Type "Test tomorrow 10:00", read the line under the box, add it and find it with the week button.
- [ ] "Test every day": ticking it adds tomorrow's, unticking removes it. Try Repeat, Repeat ends and Skip in the `⋯` menu. "Test every 2 days until" a date next week shows faint dots and gray lines.
- [ ] "Pack: passport, charger": tick the steps, change them with Edit steps, and tick off a repeating task that has steps.
- [ ] Tick a task without a date: it stays crossed out. Delete one and Undo; Clear finished tasks and Undo.
- [ ] Add a note with a link and open the link from the row. Close the dock while typing a note: it is kept. Find it with the magnifier.
- [ ] A task due in 2 minutes: use +10 min, then Done, on its reminders.
- [ ] Add as task on an email, a WhatsApp message with a date, and a copied text: the dock closes, the box has the keyboard, and Enter adds the task with its note.
- [ ] Settings > Calendar > Second clock shows the city in Today and changes on the minute. Holiday dates > Update now works.
- [ ] 24 December 2026 is orange with Indonesia on, and red with **Count joint leave as days off**. A "last weekday of the month" event shows once.

**Focus, clipboard and phone (0.20.0 to 0.26.0)**

- [ ] Focus on this for a few minutes, then ✕: the minutes are on the task. A 1 minute focus with Start the break by itself ends and starts the break.
- [ ] "tea 1 min" twice: sound and notice at the end, and a Tea button appears. Try +1 min and ↻.
- [ ] Keep copied images on: a screenshot appears; Copy, Save as… and Copy text (also Japanese) work; a password manager's copy stays out.
- [ ] Pin a text and name it "address"; type that in the command box. With Save pinned items on it is still there after a restart.
- [ ] File shelf (0.30.0): drag a file from File Explorer onto the capsule, and onto the open dock on another tab; pass over the capsule without stopping (nothing opens); drag a text file onto the Script tab; drag a file out to File Explorer and to a browser; try Add files and Ctrl+V. Repeat on a second display with different scaling.
- [ ] Phone Drop: scan the code in a light and a dark theme. On the new page (0.30.0) check the photo previews, the progress of a large video, Cancel and Stop sending, a refresh, and changing the theme or mascot while it is open. Send a file and a link to the PC, and a file, a large video and a text to the phone (Android and iPhone). Take a file back and refresh the page.

**Daily cards (0.17.0 to 0.26.0)**

- [ ] Weather shows UV and Air in their colors, also in the taskbar's weather pop-up.
- [ ] FX rates: "5000 yen" converts; an alert just past the rate now gives one notice.
- [ ] Countdowns > History: tick yesterday, restart and see it kept. The habit reminder gives one notice that day.
- [ ] Prayer log on: tick prayers, mark one missed and make it up, restart and see them kept.
- [ ] Controls: right-click both sleep timer tiles.
- [ ] AI usage > Usage history opens, the spans switch, and hovering names a reading.

**Messages, downloads and hardware (0.15.6 to 0.21.0)**

- [ ] Several WhatsApp messages sent quickly to one chat all arrive. Health shows few or no issues after a normal day.
- [ ] Turn Windows' notification access off and on: Settings > Discord & Other Apps follows within about 5 seconds and new Discord messages arrive. If not, note it: Windows may need a restart.
- [ ] A download works with MochiDock's own yt-dlp (no other copy on PATH).
- [ ] Low disk space at 100 GB gives a notice within a couple of minutes if a drive has less. Set it back after.

**Ramadan, from the evening of 7 February 2027 (0.17.0, 0.18.0)**

- [ ] With the fasting tracker on, the Prayer card counts down to imsak and then iftar, the badge shows it in the last 30 minutes, and the imsak reminder sounds during quiet hours.
- [ ] From 8 February, with weather in the capsule: the countdown replaces the weather 30 minutes before iftar and the weather comes back after it. The taskbar says Iftar.

### Older features

**From 0.7.0 (2026-12-14):**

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
   - Click through all 23 sections in Default and Matcha.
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
8. **Release lifecycle (MD-16):** a clean install, an update from an older version (any installed older version), and uninstalling with data kept and with data deleted. Use a spare PC or a virtual machine for the clean install.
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
    - With a song playing, send `{"cmd":"art_once"}`: the next states have an `artId` but no album art until the song (picture) changes, and the WigiDash Media widget still shows the right cover through several songs.
    - With an AI agent working, the state lists it under `agents` with its project and step, also with the AI indicator, alerts and AI tab off; when it asks something its `state` is `NeedsInput`, and after it ends `Finished` for 10 minutes. `agent:open:<id>` brings its window forward while another program is in front, and `agent:dismiss:<id>` takes it off.
    - Send `{"cmd":"play_pause"}`, `next_track`, `prev_track`, `toggle_mute`, `{"cmd":"set_volume","value":25}` and `{"cmd":"custom_action","actionId":"show:Weather"}` with `-Command`; each acks `ok` and acts like the dock's own controls (the volume bar shows).
    - Close and rerun the script several times, and connect a real WigiDash widget: it reconnects every time, and the dock never stutters while a client is connected or stalled.
14. **AI usage rows** (0.6.7): every card in the AI usage tab lists its limits shortest window first (5 hours, then 7 days, then month). With the Antigravity IDE closed, its card shows the last live reading with a gray **Last seen HH:mm** chip, also after a MochiDock restart, and the renewal countdowns keep running.
15. **Long romanized lyric lines** (0.6.6): with a lyric line whose romanized reading is wider than the capsule, the reading scrolls with the line's timing instead of ending in "…".
16. **Media art tile:** in Default and Matcha, play a YouTube video and a YouTube Short in Chrome or Edge, then a square cover in Spotify. The frame is centered (16:9 at 112 wide with a little trimmed from each side, Short narrower, cover square), the corners are rounded, and the title, artist, timeline and control row are not clipped. Beside the 16:9 tile the audio output chip still shows enough of the device name to tell outputs apart, and its tooltip gives the full name.
17. **Outlook helper start** (needs classic Outlook):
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
- **Deployment and recovery** (beyond item 8): the portable copy, the scheduled logon task, and credential removal (mail passwords, the WhatsApp server login, calendar links) both from Settings and by the uninstaller.

## Next work, in order

Replacement demo clips are recorded with one command, [images/README.md](images/README.md#record-the-readme-demos); it needs the user at the PC.

1. **Translations** (large): Japanese and Indonesian.

## Done, awaiting runtime verification

- **Taskbar readout OLED care** (the existing Settings > Display > Screen care switch and dim delay now also cover the taskbar readout, with a separate on-by-default "Burn-in protection" toggle in Settings > Taskbar; `OledCarePolicy.ShouldDimTaskbar`, `ClampTaskbarShift`, `TaskbarPillAlpha`, `TaskbarOledFrame`; `TaskbarAppearance.Oled`; `TaskbarReadoutRenderer`; `TaskbarReadoutWidget.ComputeOledFrame`). Builds and unit and render tests pass. Runtime checks: (1) mixed DPI, for example 100 % and 150 % taskbars with the readout on both: the shift is whole-pixel sharp; (2) dark and light Windows taskbars: dimmed text stays readable and warn red and active green stay distinguishable; (3) placement `LeftOfTray` and `AfterTaskButtons` (centered and left-aligned task buttons), the Left zone with and without the Win11 widgets button, monitor mode `RightOnly`: the gap to the tray and buttons never changes over a full shift loop; (4) background plate on and off, and a Windhawk clear or acrylic taskbar; (5) idle past the dim delay dims within about a second, input brightens within about a second, hovering the strip brightens at once, and hover cards and clicks still work while dimmed; (6) the strip does not shift while the pointer is on it or its hover card is open; (7) the prayer pill is calm and borderless while dimmed and pulses again when bright; (8) no shift or dim step while locked or the display is off, and the strip is bright after unlock; (9) Explorer restart, a small-icons taskbar and a tall Windhawk taskbar: no clipped glyphs; (10) turning OLED care off removes the 6 px margin within one tick; (11) CPU use is unchanged with OLED care on. On a tight taskbar the extra 6 px can drop one block.
- **Controls tab** (Settings > Tabs & Modules > Controls, `ShowQuickControlsTab`, off by default; `Views/Cards/QuickControlsCardView`, `Services/QuickControlsService`, `ExternalMonitorService`, `SystemTogglesService`, `MochiDock.Core/QuickControls.cs`) has toggle tiles for Wi-Fi, Bluetooth, mobile hotspot, microphone mute and dark mode, an output volume slider with mute (the shared `AudioEndpointService`), and a Displays list: brightness for the built-in panel (WMI) and brightness and contrast for each external monitor that answers DDC/CI (`dxva2`; monitors that do not answer are not listed; the input-source switch was removed because it was not used). The card is 335 tall and the Displays list scrolls past four displays. Services are created when the card loads and disposed when it unloads; mic, theme and hotspot are re-read every 3 s while it is open; slider writes are coalesced to the newest value. Builds and unit tests pass. Runtime checks: (1) each switch changes the real setting and follows a change made in Windows; (2) the hotspot starts and stops (it needs an internet connection to share and Wi-Fi on); (3) every monitor with DDC/CI on appears and its sliders change the real monitor, with three monitors; (4) a monitor without DDC/CI, or a desktop, shows the hint; (5) mic mute follows the Windows sound settings; (6) both themes and the card height; (7) the brightness presets under the Displays heading (Day 80, Night 30, Movie 50 by default; up to 6, `BrightnessPresets` in settings) set every display; a preset stores each monitor's own brightness and contrast by monitor name (a monitor it does not name gets the first one's levels), the preset that matches the sliders is highlighted, a save shows a check for a moment, and a click always writes to the monitors; right-click a preset for "Save current levels here", "Rename" and "Delete" (the last preset cannot be deleted), "+" adds one; the sliders re-read the monitors every 9 s while the card is open; monitor names come from the EDID through `QueryDisplayConfig` (two of one model are numbered); (8) with this working, turn off the brightness control in PowerToys so the two do not fight.
- **Show mascot switch** (Settings > Mascot > Visibility, `AppSettings.ShowMascot`, default on) hides the mascot in the resting capsule, the expanded header and the gaming and prayer capsules, stops all mascot timers and continuous animations while hidden, collapses the resting capsule into a balanced pill (and shows mini album art on the left during Media so lyrics stay centered). Compiles and all tests pass; not run in the app. The Desktop Companion and the Room tab keep their own switches.
- **Join from the meeting reminder** adds a capsule button for the displayed occurrence's current allowed conferencing URL. Unit tests cover occurrence matching, STA tests exercise the Join click with a fake launcher, and the layout harness uses the production capsule width. See check 9 above.
- **Email and Discord view models** own card history, selection and actions. The queue, rotation and announcement routing stay in `MainViewModel`. STA tests use a fake dock, mail service and Discord launcher. See check 10 above.

## Known limits (not bugs)

- **Replying to Discord from the dock is not possible.** Windows offers no way to use another app's notification buttons, and Discord's private API is off-limits. The dock opens Discord but cannot open the exact chat, because the notification listener exposes no launch arguments.
- **Notification access is one Windows permission for every app.** While Windows denies it, Discord and other apps stay silent. MochiDock checks it every 5 seconds and connects once it is allowed; Microsoft does not document whether a running app always sees that, so a restart stays the fallback.
- **CPU temperature without PawnIO is an estimate** and is never used for alerts.
- **Outlook support is Classic Outlook only**, read through the non-elevated helper.
- **Countdowns come only from linked .ics calendars** (for example Google). There is no Outlook or Windows calendar source, and manual countdowns were removed (old entries stay in settings JSON but are not read). A repeating all-day event, such as a daily WFH, shows one row per day.
- **WPF draws emoji in monochrome**, so colored markers (the birthday cake, holiday flags) are drawn as vector shapes, not emoji.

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

The local audit (findings MD-01 to MD-18) has been retired. Its fixes are in the source and in [CHANGELOG.md](../CHANGELOG.md), and everything that still needs a person is in the checks above (items 8 and 11, and the broader checks).
