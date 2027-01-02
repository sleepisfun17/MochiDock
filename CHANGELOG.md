# Changelog

All notable changes to MochiDock are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [0.47.0] - 2027-01-02

### Added

- **Visual weather micro-tiles in the Weather tab.** Upgraded the secondary metrics row into 5 visual micro-tiles: a mini **Wind** compass dial (N/E/S/W ticks + directional arrow + cardinal label and speed), **Feels like** with comfort label and segmented scale bar, **Humidity** with fill bar, **Pressure** with Low–High scale bar and trend arrow, and a **Sun** daylight arc with live sun position above Sunrise / Sunset.

## [0.46.0] - 2027-01-02

### Added

- **Rich weather metrics in the Weather tab and Privacy Screen.** The Weather tab now shows Feels like, Humidity, Surface Pressure (with a 3-hour rising/falling/steady trend arrow), and today's Sunrise / Sunset times alongside UV, Air quality, and Wind. The Privacy Screen shows a compact summary of these details under the main weather line when Weather is enabled.

## [0.45.1] - 2027-01-02

### Changed

- The volume slider above the Control Center tray icon can be used: drag it, press anywhere on it, scroll on it, or click the speaker to mute. It stays while the pointer is on it. Before, it only showed the level.

## [0.45.0] - 2027-01-02

### Added

- **Volume slider above the Control Center tray icon.** Scroll or middle-click on the icon and a small slider shows the level, or that the speakers are muted, right where your mouse is. The dock stays still for these changes.

### Changed

- Scrolling the master volume inside Control Center also shows the Windows volume popup. The scroll step stays the one you chose, and muted speakers stay muted.

## [0.44.1] - 2027-01-02

### Fixed

- The mute button of the master volume, in Control Center and in the Quick controls card, shows a crossed-out red speaker while the speakers are muted. Only the text changed before.

## [0.44.0] - 2027-01-02

### Added

- **Gusts on the taskbar,** behind the wind speed as in "8/13 m/s". Off by default: tick **Gusts** beside Wind in Settings > Taskbar.
- The card that opens when you point at the weather on the taskbar has a line for the wind with its gusts, and one for the hours with strong wind.

### Changed

- The arrow beside the wind on the taskbar points where the wind really blows to. It always pointed the same way before.

## [0.43.0] - 2027-01-02

### Added

- **Wind in the Weather tab,** for cycling or anything else outside. A line says when it gets strong today ("Strong wind 12:00 to 17:00, up to 10 m/s, gusts 15"), and every hour and day shows its wind with an arrow that points where it blows to. Green is light, then yellow, orange and red. Hold the pointer on the line to see when riding is easier. The **Windy** button opens the wind map of your place on windy.com.

## [0.42.0] - 2027-01-02

### Added

- **Day log.** A Log page in the Today tab to write down what you did: pick a day, type a line and press Enter. Tasks you finish show up under it by themselves, a dot marks the days with something in them, and one button copies the day as Markdown for your notes or a report. Off by default: turn it on in Settings > Calendar. It can be linked with your other PCs and a phone app (Settings > Updates & Data > Link PCs > Day log entries).

## [0.41.0] - 2027-01-02

### Added

- **See which app is playing.** In the App volume list (Control Center, Controls and Media tabs), a green bar under each app's slider moves with its sound and is gone while the app is silent.
- **Phone clipboard** (Settings > Updates & Data > Link PCs, off by default), for a phone app that uses the same shared folder. Text you send from the phone is copied on this PC, and **Send to phone** in the Clipboard tab works without starting Phone Drop. Only what you send on purpose goes into the folder, and it is removed after ten minutes.

## [0.40.8] - 2027-01-01

### Changed

- **Scroll over an app's volume slider to change it,** also when the list is long enough to scroll. Anywhere else on the list the wheel scrolls it. A scroll that is already under way keeps going when a slider passes under the pointer, until you pause or move the mouse. The monitor sliders in Control Center work the same way.

## [0.40.7] - 2027-01-01

### Fixed

- **Press anywhere on a slider and drag now works with a real mouse.** In 0.40.5 and 0.40.6 a press on the track only jumped there; you still had to grab the knob to drag.

## [0.40.6] - 2027-01-01

### Added

- **Control Center works from the keyboard.** Opened with its shortcut (`Ctrl+Alt+X`), it takes the keyboard: `Tab` moves between the controls, the arrow keys move a slider, and `Esc` closes it and returns to the app you were using. Opened from the tray it still leaves your app in front, and so does the shortcut while a game runs.

### Fixed

- **The "⋯" tabs menu follows Interface Size again.** 0.40.3 had removed its zoom by mistake. The audio output and time menus in Control Center now follow it too.
- **Brightness presets in Control Center also set the contrast,** like the ones on the Controls tab.
- **A brightness change made just before closing is no longer lost,** in Control Center and on the Controls tab.
- **Dragging an app's volume is no longer interrupted.** The list waits until you let go before it refreshes.
- **Control Center closes when you click another app while one of its menus is open.**
- **Safer buttons:** the button handlers that 0.40.5 had missed now also log an unexpected error instead of closing MochiDock.

## [0.40.5] - 2027-01-01

### Fixed

- **Sliders now drag smoothly from anywhere on the track.** Pressing anywhere on a volume, brightness, contrast, or settings slider jumps to that value and immediately drags with the pointer in one motion instead of requiring a second grab on the thumb.
- **No more accidental scroll-wheel hijacking in lists and Settings.** Closed dropdowns (`ComboBox`) forward mouse-wheel scrolling to the page instead of silently cycling settings, and scrollable per-app mixer / display lists scroll normally with the wheel (hold `Shift` to wheel-adjust a slider inside an overflowing list).
- **Dock stays open while a dropdown is open.** Auto-collapse now checks for open `ComboBox` menus inside the dock so moving the pointer into a dropdown list never collapses the dock underneath it.
- **Taskbar hover cards follow Interface Size zoom** (`80%–200%`) just like the dock, Control Center, Settings, Command Box, and dialogs.
- **Safer async UI actions:** wrapped remaining unprotected `async void` click handlers in `UiAsync.Fire` so unexpected errors log cleanly instead of crashing the UI thread.

## [0.40.4] - 2026-12-31

### Fixed

- **Controls tab toggle tiles no longer clip their titles.** Increased the Controls card height (`365` DIPs, or `401` with desk scenes) and tightened tile padding so all seven toggle tiles (`Wi-Fi`, `Bluetooth`, `Hotspot`, `Mic mute`, `Dark mode`, `Keep awake`, `Music off`) have clean breathing room above the audio output and master volume box.

## [0.40.3] - 2026-12-31

### Fixed

- **Resting clock no longer goes blank in the capsule after collapsing the dock while an AI agent is working.** `CompactCapsuleText` keeps the clock value while expanded instead of clearing it to empty and leaving a blank gap between the agent logo and status word until the next minute tick.
- **Control Center audio output picker now uses MochiDock's rounded themed menu** instead of falling back to an unstyled Win32 menu, by sharing the menu styles app-wide in `App.xaml`.
- **Control Center flyout polish and privacy:** pressing `Esc` dismisses the non-activating flyout, `Exclude from screen capture` now hides the flyout from screen shares/recordings, quick tiles show tooltips, live `Dark` / `Light` state, remaining countdowns and right-click duration pickers for `Awake` / `Music off`, and the Displays section shows a subtle scanning state while DDC/CI loads.
- **Crisp dialog text & consistent interface scaling:** moved `MochiDialogWindow`'s drop shadow onto a text-free sibling layer, applied the Interface Size zoom (`80%–200%`) to Control Center, Command Box, and confirmation dialogs, and removed duplicate scaling on the header `"⋯"` More tabs menu.
- **Unified audio switcher & UI hygiene:** shared one `AudioOutputButton` across Media, Controls, and Control Center; replaced the last Segoe MDL2 font glyphs and text arrows in Battery, Hardware, and Settings with vector paths; flush-aligned Weather and Control Center tile rows; aligned master volume keyboard step (`SmallChange`), `FontSize` tokens, `RefreshFeedback` on mixer/prayer refresh, OLED dim reduced-motion handling, and `UiAsync.Fire` error safety.

## [0.40.2] - 2026-12-30

### Fixed

- **Clicking another taskbar program or tray icon while the Control Center flyout is open works on the first click.** The flyout no longer steals elevated foreground focus (`WS_EX_NOACTIVATE`), closes asynchronously on any outside click without swallowing the click, and clamps its maximum height inside the monitor's working area so it never overlaps the taskbar.

## [0.40.1] - 2026-12-30

### Added

- **Scroll & middle-click on the Control Center tray icon**: hovering over the Control Center tray icon and scrolling the mouse wheel adjusts master volume without opening the flyout (the hook attaches only while hovered and detaches as soon as the pointer leaves), middle-click toggles mute, and the tray tooltip shows the live volume percentage.
- **Volume scroll step setting** (Settings > Music & Lyrics > Audio output): choose **1%**, **2%**, **5%** (new default), or **10%** per mouse-wheel notch across the compact capsule, Media card, Controls tab, app volume mixer, and Control Center tray icon.
- **Quick-toggle icons and live display brightness sliders** inside the Control Center flyout: monochrome vector icons on all six quick toggles (`Wi-Fi`, `Bluetooth`, `Mic mute`, `Dark`, `Awake`, `Music off`) and per-monitor brightness sliders (built-in display + external DDC/CI monitors) right under the brightness preset chips.

## [0.40.0] - 2026-12-30

### Added

- **Control Center tray icon & flyout** (Settings > Tabs & Modules > Control Center tray icon, and optional shortcut in Settings > Shortcuts, default `Ctrl+Alt+X`): a separate sliders icon in the system tray whose single left-click opens a themed Control Center flyout right above the tray with audio output rotation/picker, master volume, per-app volume mixer, quick toggles, display brightness presets, and desk scenes.
- **Audio output switcher and per-app volume mixer on the Controls tab**: rotate through cycle devices or pick any active playback output right above the master volume slider, and switch the right panel between **Displays** and **App volume**.
- **Per-app volume lock (pin)** in the shared app volume mixer (Control Center, Controls tab, and Media): pinning an app saves its volume and mute locally per PC and enforces it across all playback outputs, app launches, and Store/MSIX updates (solving apps like WhatsApp resetting to 100% on launch) via an event-driven WASAPI watcher that stays completely idle when no apps are pinned.

## [0.39.0] - 2026-12-30

### Added

- **The local dashboard pipe sends the AI agents**: which project each one works on, what it does, whether it needs you, and for 10 minutes that it finished or failed. A dashboard can bring an agent's window forward (`agent:open:<id>`) or take it off the list (`agent:dismiss:<id>`). Chat titles and file paths are never sent.

### Changed

- **The local dashboard pipe sends album art once per picture** to a dashboard that asks for it (`{"cmd":"art_once"}`), instead of with every update. The art was about 80% of each update. Other dashboards get it every time, as before; a new `artId` field names the picture.
- **While a song plays, the logo of a working agent takes the place of the music bars** in the capsule. The bars come back when the agent is done. With one agent the capsule no longer changes its width.

### Fixed

- **Lyrics, song titles and the focus timer stay centered while an agent works.** The logo made the capsule wider on the right only, so the text sat too far left, more with every agent. Beside the focus timer the logo is now next to Mochi.
- **AI logos in the taskbar no longer stay blank after Remote Desktop was disconnected.** Windows has no display then, so a logo first drawn at that time came out empty and was kept until MochiDock was restarted.

## [0.38.2] - 2026-12-29

### Added

- **Notification volume** (Settings > Notifications). One slider for notification and mascot sounds that holds on every speaker and headset; Windows keeps its own mixer level per device, so a new one started at 100%. Let go of the slider to hear the level. It starts at 100%, so nothing changes until you move it.

### Fixed

- **The prayer reminder no longer covers the FPS readout.** In a game the countdown and its OK button took the capsule for up to 10 minutes, and OK could not be clicked. Now a short line such as "Asr in 10 min" shows for a few seconds and the readout comes back.
- **Short lines in the gaming capsule are visible.** Messages you let through, meeting and break reminders and connection problems played their sound in a game, but their text was never drawn.
- **Synced lyrics move again in the collapsed capsule.** Since 0.38.0 the line stood still until the dock was opened.
- **The GPU load is live again.** Since 0.38.0 it could stick at an old value on NVIDIA cards after Stats had been open, and on other cards it changed only every 5 seconds in games.
- **Low resource mode keeps alerts and temperatures.** Its background readings were too far apart for CPU and GPU alerts to ever fire or for a measured CPU temperature to count. They are now 4 seconds apart instead of 8.
- **One sound for a reminder while the dock is hidden.** The Windows notification added its own sound, which ignored MochiDock's volume and its Sounds switch.
- An old ping is no longer shown as the current one, turning on the AI usage tab starts the agent check at once, and importing settings applies the performance mode at once.

## [0.38.1] - 2026-12-29

### Security

- **Local WhatsApp is closed to web pages.** The WhatsApp engine on this PC had no password, so a website open in your browser could read your chats from it. It now gets a new random password at every start, and no other website may read its answers. The QR dashboard still opens without asking for the password. A website can also no longer fake a WhatsApp notification. Only Local mode was affected.
- **DLL files are only loaded from MochiDock's own folder and Windows.** On a PC without an NVIDIA card, Windows looked for the NVIDIA library in every folder on PATH, so another program could put its own file there and have it run as Administrator.
- **Each update downloads to a new, locked folder** and is checked again right before it starts, so no other program can swap the installer.
- **Importing settings no longer sends a saved password to another server.** When the file changes the server of a mail account or of WhatsApp, the saved password is removed and the import tells you to enter it again.

## [0.38.0] - 2026-12-29

### Added

- **Performance mode** (Settings > Hardware & Power). Choose **Auto** (default), **Normal**, or **Low resource** for this PC. Auto switches to Low resource when Windows Battery Saver is on or on software/low-tier GPUs: it turns off mascot drop shadows, eye tracking and idle equalizer loops, and slows background hardware polling so older laptops and integrated GPUs stay quiet.

### Changed

- **Lower idle CPU, GPU and battery use.** MochiDock now skips Windows PDH GPU wildcard queries when NVIDIA NVML already supplies GPU load and Stats is closed, stops background `1.1.1.1` pings when Stats is closed and no game is being recorded, pauses the 20 Hz media timeline timer while the dock is collapsed, slows hardware polling to 1 s in games and 3 s at idle (2 s / 8 s in Low resource), caches taskbar fonts and brushes, and no longer preloads the Stats card on startup.

### Fixed

- **AI agent watcher polling on PCs without AI tools.** Missing agent folders are now checked every 30 seconds instead of every 2 seconds, and agent polling stops when the indicator, AI alerts and AI tab are all off.
- **Stats Top Processes spike.** Icons and file descriptions are now loaded only for the top displayed processes instead of every running process on the PC, with a bounded cache.

## [0.37.0] - 2026-12-29

### Added

- **World clock.** A second page in the Today card shows the hours of up to 6 cities next to your own day: green from 9 to 18 on weekdays, lighter while people are awake, faint while they sleep. Drag across the bars to look at another time, and press Now to go back. The line at the bottom says when everyone is awake. Off by default: turn it on and pick the cities in Settings > Calendar, where you can also give a city your own name, for example Mom.

## [0.36.1] - 2026-12-29

### Changed

- **The agent status in the capsule is bold**, like the clock beside it, so "Thinking", "2 working" and "needs you" are easier to read.

## [0.36.0] - 2026-12-29

### Added

- **See what your AI agent is doing.** While Claude Code, Codex or Antigravity works, the capsule says Thinking, Reading, Searching, Editing or Running in the weather's place; the weather returns when the agent ends. With several agents it says "2 working", and the session list shows each one's own status. Cursor shows Working. A prayer time, a song, a focus timer and messages keep their place. Turn it off with **Show what the agent is doing** in Settings > AI Usage.

## [0.35.1] - 2026-12-28

### Changed

- **Running AI agents show inside the capsule** instead of in a separate pill beside it. While one works, only its logo pulses, next to Mochi when the weather or a prayer time is on the other side of the clock. When one needs you, the capsule's edge turns orange and "needs you" takes the weather's place until you answer or dismiss it; beside a song, a focus timer or a message it is an orange dot. Point at the logo, or click it, for the list of sessions as before. In Settings > AI Usage the style is now called Logo.

## [0.35.0] - 2026-12-28

### Added

- **Agents bubble.** While Claude Code, Codex, Antigravity or Cursor works, a small pill beside the capsule says so ("Claude · working", "2 working"). When one needs you it turns orange and stays until you answer or dismiss it, instead of leaving after 15 seconds. Point at it, or click it, for a list of the sessions with their project, state and time; click a session to bring its window to the front. The AI usage tab lists them at its top too.
- **Agent indicator style** (Settings > AI Usage): Off, Dot only (as before) or Agents bubble (the default). The bubble can also show above the desktop companion (off by default).
- **Scenes.** Switch the audio output, volume, brightness preset, quiet mode, theme, mascot and focus timer, and open links or programs, all in one step. Coding, Gaming, Study and StandBy are ready to change in Settings > Scenes, and stay off until you tick them. Use a scene from its chip in Controls or Quick settings, with its own shortcut, or by typing its name in the command box. When something is not connected, the rest still happens.

## [0.34.3] - 2026-12-27

### Fixed

- **Alt+Tab no longer ends your game session.** The session waits while the game is still open and goes on when you return, without counting the time away. The session summary shows once, when you close the game, and closes by itself when a game comes to the front. Messages held while you played show a few seconds after you switch away. A game left in the background for 30 minutes ends its session without a pop-up.

## [0.34.2] - 2026-12-27

### Fixed

- **An AMD graphics driver restart can no longer close MochiDock.** It already let go of the sensors when the screens changed, but a restart in the middle of a reading could still end the app. It now asks the driver for a copy of the readings instead of using memory that disappears with the driver.

## [0.34.1] - 2026-12-26

### Changed

- **The Fasting tab is taller.** The dock grows with your planned fasts, so about twice as many show before you need to scroll. Schedule and Log keep their size.

## [0.34.0] - 2026-12-26

### Added

- **Turn Outlook off** (Settings > Email > Outlook > Watch Outlook, on by default). Untick it when your mail comes from another source, such as Mailspring: MochiDock then does not connect to Outlook, and Outlook itself keeps working as before. Each PC has its own choice.

## [0.33.1] - 2026-12-25

### Fixed

- **The dock no longer covers its own pop-ups.** A long update message slid behind the open dock, and came back behind it a few seconds after you clicked it. It now stays in front, and long release notes scroll in the space under the dock.

## [0.33.0] - 2026-12-25

### Added

- **Link your tasks between PCs** (Settings > Updates & Data > Link PCs > Tasks, off until you tick it, because anyone who can open the shared folder can read them). Both lists are joined and nothing is deleted. After that, new tasks, changes, ticks, deletions and Undo reach every PC. A note changed on one PC and a tick on another are both kept, a repeating task ticked on two PCs makes one next task, and a damaged task file never empties the other PCs. A copy of your tasks is kept first.
- **Link your habit ticks** (the same page, with Lists). Habits with the same name on two PCs become one and keep the ticks of both. Mochi's care streak stays about the PC it is on.
- **Link your fasting records and prayer log** (the same page, each off until you tick it). Days marked on either PC are joined, so what you owe is the same on both, and a day you untick is unticked everywhere. When both PCs have an automatic qadha plan, the one that is already linked is used; days you planned by hand stay.

### Changed

- **The prayer sound is no longer linked**, so one PC can be silent while another plays the adhan. Each PC keeps the sound it has now.
- **What you change while typing or dragging reaches the other PCs at once.** Only their changes wait until you are done.

### Fixed

- **A damaged fasting file no longer empties your fasting records.** MochiDock keeps the damaged file and goes back to the last good copy, as it already did for tasks.

## [0.32.0] - 2026-12-25

### Added

- **Link the settings of your PCs** (Settings > Updates & Data > Link PCs, off by default). Choose the same shared folder on each PC (OneDrive, Syncthing, a network folder) and tick what this PC shares: look, tabs, taskbar, notifications, calendar and prayer, lists, shortcuts, and, only if you choose it, WhatsApp chats. The newest change of each setting wins, and habits are joined one by one. When another PC already shares something, MochiDock asks whose settings to use, and it keeps a copy of yours first. Each PC keeps its own city, hardware settings, accounts and secrets, and the page says why.

### Changed

- **Choosing another shared folder, or Unlink, also ends the link of the other settings.** It is the same folder as the one for My days.
- **Animations that never end draw fewer frames** (the music bars, Mochi's moods, scrolling titles), to use less CPU on fast monitors, and they stop while the PC is locked or the display is off. Opening, closing and hover animations stay at the full refresh rate.

### Fixed

- **The privacy screen no longer shrinks to a small window after the monitors were asleep**, which left the desktop in view. While locked, its windows refuse to be moved or resized, every display is checked each second (more often after waking), and the PIN box waits until the main display is covered.
- **The progress bar moves again while a download has no known size yet.** It stayed empty before.

## [0.31.2] - 2026-12-24

### Changed

- **A privacy screen PIN can no longer lock you out.** You type a new PIN twice, so a typo is caught before it is saved. If you forget the PIN, press Win+L and sign in to Windows: that now closes the privacy screen too, and the PIN box says so.

## [0.31.1] - 2026-12-24

### Added

- **A guide for WhatsApp read sync in Settings.** Settings > WhatsApp > Server and advanced now lists the steps that make notifications clear when you read a message on your phone, and **Copy server command** gives the one line to run on the server PC. The user guide has the same steps.

## [0.31.0] - 2026-12-24

### Added

- **Your own days off and work days** (Settings > Calendar > My days, or right-click a day in the Today calendar): breaks such as 年末年始 or お盆休み, once or every year; recommended leave days (有給推奨日), which count as work days until you choose "Taking leave"; and work days, for a Saturday or a holiday you work. They come before the weekend and the holiday lists in the calendar and for fasting suggestions, and the next break is in Countdowns. Tasks that repeat on weekdays can follow them (off by default).
- **The same days on every PC.** Copy them as a code and paste it on the other PC, or choose one shared folder on each PC (OneDrive, Syncthing, a network folder) and a change on one reaches the others.
- **Time left on a qadha day.** The fasting line in Today counts down to imsak and then iftar ("Iftar in 2h 31m · 16:32"), and says when the fast can be ticked. The Prayer card counts down too, and the imsak reminder, when it is on, also comes on these days.

### Fixed

- Hovering a holiday in the Today calendar shows its name again.
- Checkboxes in Settings line up with the buttons and boxes of the other rows.

## [0.30.0] - 2026-12-24

### Added

- **Add files** on the File shelf opens a file picker, and Ctrl+V there adds files copied in File Explorer. Double-clicking a file shows it in its folder.

### Changed

- **The Phone Drop page** is new. It has your theme's colors and font and your mascot, and changes with them while it is open. Send and Get from PC are two tabs (side by side on a tablet or computer). Chosen photos show a preview, files that are too large are marked before sending, each file has a progress bar, and a request can be cancelled from the phone. New files and texts from the PC appear by themselves, a refresh keeps the connection, and the page says clearly when a link has ended.

### Fixed

- **Dragging files onto the dock.** Windows blocked it because MochiDock runs as administrator. Hold a dragged file on the capsule and the dock opens on the File shelf to take it; with the Script tab open, it takes a text file.
- MochiDock no longer closes when Windows refuses a drag that starts in it.
- Dragging a file out of the shelf keeps the dock open, and no longer starts from a tiny movement or from a press on a button.
- **Discord and app notifications** no longer stop arriving when a notification from an app Windows does not know is waiting in the notification center as MochiDock starts.
- The Apps and Discord cards say "1 notification" and "1 message", not "1 notifications".

## [0.29.0] - 2026-12-24

### Changed

- **Capsule notices say more.** Each has an icon, a title and a second line: when a meeting starts, how long an agent worked, which limit is low, how much of a download is left (with a progress bar). The icon's color tells what kind of news it is: green for done, amber for something that wants you, red for a problem, blue for information. The capsule is a little taller while one is showing.
- **AI agent notices** name the project and how long the work took; the chat title shows on hover only. Agents that finish close together share one notice, answers that took under 10 seconds stay silent, and "needs you" stays for 15 seconds or until you answer. An agent that stops with an error, or at its usage limit, now says so.

### Fixed

- **"Claude Code finished" came while it was still working.** MochiDock read only the end of Claude Code's log and took a very large line there for the end of the work. It now uses the state Claude Code itself keeps and reads each new line of the log once. A job left running in the background holds "finished" back until the work is really done.
- "Needs input" no longer comes just because a command takes longer than 20 seconds. It takes a real question, or a permission request.
- Antigravity, Codex and Cursor: a long quiet step, a canceled request or a file that could not be read for a moment no longer counts as finished. Codex's own helper sessions are left out.

## [0.28.0] - 2026-12-24

### Added

- **The other displays can go dark for real while the privacy screen is up.** Settings > Privacy > Other displays: Black (as before), Black and dimmed, which also lowers the monitor's own brightness, or Turn off. Everything comes back when you unlock, and after a crash at the next start. A Test button tries it for five seconds and says what your monitors did. The monitor needs DDC/CI, like the brightness slider in Controls; one that cannot do it just stays black.

### Fixed

- A display that is plugged in, or comes back, while the privacy screen is up is covered too.
- The button on the Email card says "Open in Gmail" again instead of only "Gmail".

## [0.27.1] - 2026-12-23

### Fixed

- **Export and import bring back everything they can.** The taskbar's items, order and look are now in the file. Monitors, positions, ports, folders and devices are in it too, and come back when you import on the PC that made it; another PC keeps its own. Export again to get a complete file: importing an older one leaves your taskbar as it is.
- **The privacy screen's size setting changes everything on it**, also the album art, lists and hours, and all three sizes are smaller. Before, only the clock, Mochi and the cards changed.
- Imported settings take effect right away, without a restart: the dock's position and size, mail filters and folders, the connection check, and more.

## [0.27.0] - 2026-12-23

### Changed

- **The privacy screen fills large displays.** The clock, Mochi and the texts grow with the display. On a wide one, the album art, progress and current lyric line are on the left; today's meetings and prayer times are on the right; the next five hours of weather are under the clock; and up to six notification cards fit at the bottom.
- Later meetings only show their time and "Busy" on the privacy screen. A meeting shows its name from ten minutes before it starts, as before. The same checkboxes in Settings > Privacy decide what is shown.
- The parts of the privacy screen move separately and fade while they do, against burn-in.

### Security

- After five wrong PINs the privacy screen waits 30 seconds, and twice as long after each further wrong one, up to 15 minutes.

## [0.26.1] - 2026-12-23

### Fixed

- The dock closes when you click elsewhere or switch to another window after opening it from a taskbar readout. Before, it stayed open until the mouse had been on it.

## [0.26.0] - 2026-12-23

### Added

- **Turn a message into a task:** **Add as task** on an email, a WhatsApp or Discord message, another app's notification or a copied text opens a small box with the text filled in. Edit it, add a day, and press Enter. The sender and the message go into the task's note. A date in the message is only suggested.
- **Names for pinned texts:** give a pinned clipboard item a name, such as "address". Type the name in the command box to copy it; the paste box shows it too.
- **Keep awake:** "awake 2h" in the command box, or a tile in the Controls tab, stops the PC and its display from turning off until then. It always has an end, and stops when MochiDock closes.
- **Music sleep timer:** "music off in 30 min", or a tile in the Controls tab, pauses whatever is playing.

### Changed

- **Simpler Settings:** options you rarely change are folded away on each page, and rows that need a switch appear once it is on. Search still finds all of them.
- The focus timer's lengths are now in Settings > Tabs & Modules, and the prayer options of the taskbar are in Settings > Taskbar.
- The Controls tab shows its switches in three columns.
- **UV and air quality** have a color for each level, from green (good) over yellow, orange and red to purple (extreme or hazardous). The weather card of the taskbar shows them too.

### Fixed

- Buttons inside a folded part of Settings can be seen again in the Matcha theme.

### Removed

- The taskbar option "Swap upload and download". Upload is always above download.

## [0.25.0] - 2026-12-23

### Added

- **QR code for Phone Drop:** while Phone Drop is running, the File shelf card shows its link as a code. Point the phone's camera at it instead of typing the address.
- **The command box does more:** convert units ("5 miles in km", "70 f to c"), ask about days and cities ("days until 8 Feb", "45 days from now", "time in Tokyo"), mute the microphone, snooze notifications ("snooze 30 min"), start a game or open a tab by its name.
- **Color picker:** copy the color of any pixel on the screen as a hex code, with a magnifier under the pointer. Use **Pick color** in the Clipboard card, or a shortcut (off by default, Ctrl+Alt+P).
- **Checklists in tasks:** type "Pack: passport, charger", or use **Add steps** in a task's ⋯ menu. The row shows how many are done, and a repeating task starts again with nothing ticked.
- **Habit history:** the month of a habit at a glance, with its streaks. You can still tick a day you forgot, up to a week back. Open it with **History** in the Countdowns tab, or by right-clicking a habit.

## [0.24.1] - 2026-12-23

### Fixed

- **Settings > Hardware & Power:** the checkboxes for "Low disk space" and "Keep a 24-hour history" now line up with the control beside them, with the same spacing as on the other pages.
- **Settings > Updates & Data:** the update buttons now reach the right edge like the other rows.

## [0.24.0] - 2026-12-23

### Added

- **Command box:** one shortcut (off by default, Ctrl+Alt+T) opens a small box over any app. Type a timer ("tea 4 min"), a task ("Dentist tomorrow 10:00"), an amount ("5000 yen"), a calculation ("125000 * 11%") or the name of a setting ("charger"). It shows what Enter will do before you press it, and the arrow keys choose another meaning. Results of calculations and conversions are copied.
- **Done and +10 min on task reminders:** answer a reminder in the capsule without opening Today.
- **Paste from the clipboard history:** a shortcut (off by default, Ctrl+Alt+V) lists what you copied last and your pinned items where you are working. Press a number and it is pasted.
- **Text to and from the phone:** the Phone Drop page has a text box that fills the PC's clipboard, and **Send to phone** on a copied text offers it on that page. Only what you mark can be seen there.
- **Habit reminder:** one quiet notice in the evening when a habit is not ticked yet, at a time you choose. Off by default, in Settings > Notifications.

### Changed

- The quick-add task shortcut now opens the command box. It keeps your keys and whether it is on, and works without opening the dock.
- A task you snooze for a few minutes no longer gives an "in 10 min" reminder right away; the next one comes when it is due.

## [0.23.0] - 2026-12-22

### Added

- **What's New page:** Settings > **What's New** lists the changes of every version, newest first, with your installed version open and a search box. It works without internet. **What's new** in Updates & Data, and **Release notes** and **Full notes** in the dock, open it.

### Changed

- **Update pop-up:** it lists every change with a short description, also those of versions you skipped, and grows to fit them. It scrolls only when it reaches the height of the screen.
- The "Updated to" banner says how many more changes there are.
- **Settings search:** it also finds a page by related words, such as "ocr" or "qadha". A page found that way is listed after the matching settings.
- Opening a Settings page from the dock or the tray scrolls the sidebar to that page.

### Fixed

- The buttons of the "Updated to" banner looked like plain text in the Matcha theme.

## [0.22.0] - 2026-12-22

### Added

- **Currency converter:** type "5000 yen" in the FX rates card and see it in the other currencies of your pairs. "Rp 1.5 juta", "$12.50" and "5k yen to rupiah" work too. It uses the market rates already loaded, so the result is approximate.
- **Text from the screen:** press a shortcut (off by default, Ctrl+Alt+C) or **Text from screen** in the Clipboard card, drag a box over anything, and its text is on the clipboard. It is read on this PC and the picture is not kept.
- **Microphone shortcut:** mute and unmute the microphone from any app (off by default, Ctrl+Alt+M). While it is muted, however it was muted, the capsule shows a small red icon; Settings > Shortcuts > **Muted microphone icon** turns that off.
- **Send files to your phone:** **Send to phone** on a file in the File shelf offers it on the Phone Drop page, to download over your Wi-Fi. Nothing is offered until you choose it, and stopping Phone Drop takes everything back.
- **Timers:** buttons for the timers you use most, and **+1 min** and restart on every timer.

### Changed

- **Clipboard card:** pinned items have a tinted background without a strong border, and the item under the pointer gets the border. It was the other way around for pinned items.
- **Mic mute** in the Controls tab mutes both default microphones when Windows has a separate one for calls.

### Fixed

- The clock in the capsule was cut off when neither the weather nor the next prayer was shown beside it.

## [0.21.0] - 2026-12-22

### Added

- **Images in the clipboard:** the Clipboard card can list copied pictures and screenshots, up to 10. Click one to copy it again, or save it as a file. Off by default (Settings > Tabs & Modules > **Keep copied images**), and images stay in memory only.
- **Copy text from an image:** **Copy text** on a copied image reads its text on this PC with Windows' own text recognition, in the languages installed in Windows.
- **Quick timers:** type "tea 4 min" or "laundry 1h 30m" in the Focus card, up to six at once and apart from the focus timer. A sound and a notice tell you when one ends.
- **Exchange rate alerts:** **Set alert** in the FX rates card gives one notice when a pair reaches the rate you type.
- **Low disk space:** a notice when a drive is almost full, at most once a day for each drive. Choose the limit or turn it off in Settings > Hardware & Power.

### Fixed

- The Weather card no longer waits for the air quality, which could hold it back for up to 10 seconds.

## [0.20.0] - 2026-12-22

### Added

- **Search in Today:** the magnifier in the Today card finds tasks (finished ones too), their notes and calendar events. Click a result to go to its day.
- **Notes on a task:** **Add note** in a task's `⋯` menu keeps an address, a link or a short list with it. Rows with a note show an icon, and a web link in it opens from the row or the menu.
- **Focus on a task:** **Focus on this** in a task's `⋯` menu starts the focus timer for it. The Focus card shows the task and can tick it off, and the time spent is added up on the task.
- **Your own focus lengths:** Settings > Notifications > **Focus timer** sets the two focus lengths and the break, and can start the break by itself.
- **UV index and air quality** in the Weather card, with an optional notice for strong sun or poor air (Settings > Weather & Prayer, off by default).

### Changed

- A finished task without a date, or one finished late, now stays crossed out in the list on the day you finished it. Before, it vanished from Today and could not be unticked.

## [0.19.0] - 2026-12-22

### Added

- **Dates when typing a task:** "Dentist 28 Dec 10:00", "Call Ana tomorrow" or "Report next Friday" puts the task on that day, in English or Indonesian. A line under the box shows how it is read before you add it.
- **Next 7 days:** a button in the Today card lists the coming week's events and tasks, day by day.
- **Repeat ends:** a task's Repeat menu can set when the repeat stops.
- **Restore a daily copy:** Settings > Updates & Data brings back the settings or the task list from one of the last three days. What you had is kept first, so a restore can be taken back.
- **Prayer log:** tick your five prayers in the Prayer tab, see the week, and count missed ones to make up. Off by default (Settings > Weather & Prayer > **Prayer log**), and it stays on this PC.

### Fixed

- Reloading or importing settings now also updates the Prayer card's fasting switch.

## [0.18.0] - 2026-12-22

### Added

- **Undo for deleted tasks:** after deleting a task, a line with **Undo** stays in the Today card for 8 seconds. It brings back a whole repeating series too.
- **More ways to repeat a task:** every few days or weeks ("Water every 2 days", "Trash every other Friday"), yearly ("Birthday Ana every 12 March") and with an end ("Gym every Monday until 30 June"). Later occurrences show as faint dots in the month calendar and as gray lines on their day; tasks that repeat every day or weekday are left out.
- **Finished tasks:** **Clear finished tasks** in a task's menu removes them all, with Undo. Settings > Calendar > **Remove finished tasks** does it after a week, 30 or 90 days (off by default).
- **Task backups:** the task list is copied once a day and the newest three copies are kept, as for the settings.
- **Second clock:** Settings > Calendar > **Second clock** shows the time in another city in the Today card (off by default).

### Changed

- With weather in the capsule, the Ramadan countdown now takes the weather's place beside the clock for the last 30 minutes before iftar and imsak, then the weather returns.
- On a fasted Ramadan day the taskbar and the local dashboard pipe call the next prayer Iftar instead of Maghrib.

## [0.17.0] - 2026-12-22

### Added

- **Repeating tasks:** type "Gym every Monday 19:00", "Medicine every day" or "Pay rent every month on the 25th" (or in Indonesian, "setiap hari Senin") in the Today card, or pick **Repeat** in a task's `⋯` menu. Ticking one off adds the next on its schedule, missed ones come back once instead of piling up, and **Skip** moves on without ticking. Snoozing or moving one does not shift the later ones.
- **Ramadan countdown:** with the fasting tracker on, the Prayer card counts down to iftar or imsak on Ramadan days, and the next-prayer badge beside the clock shows it in the last 30 minutes. An optional **Imsak reminder** (Settings > Weather & Prayer, off by default) shows a notice and plays the prayer tone 15 to 90 minutes before, even in quiet hours.
- **AI usage history:** **Usage history** on a tool in the AI usage card opens a chart of its 5-hour and weekly limits over the last 24 hours, 7 days or 30 days, with weekly resets and the times a limit was used up.

### Changed

- **Notification access** is followed while MochiDock runs: after you allow it in Windows Settings, Discord and other apps should connect within a few seconds without a restart.

### Fixed

- Turning notification access off in Windows no longer clears the Discord messages shown in the dock as if they had been read.

## [0.16.0] - 2026-12-22

### Added

- **Holiday updates:** holiday dates are now checked online about once a week while a country's holidays are on, so corrections and new years arrive without a new version. Settings > Calendar shows the state and has an **Update now** button. A bad or missing download keeps the last good list.
- **Joint leave (cuti bersama):** Indonesia's joint leave days show in orange, apart from real holidays, because not every employer gives them. Turn on **Count joint leave as days off** in Settings > Calendar to treat them as holidays in the calendar, fasting suggestions and countdowns.
- **Starting MochiDock again opens the dock** of the copy that is already running, instead of showing a message.
- **Downloads:** the yt-dlp that MochiDock downloads is now kept up to date, checked about once a week and again after a failed download. A yt-dlp you installed yourself is left alone.

### Fixed

- **Indonesian holidays:** wrong or missing dates are corrected against the government's lists: Nyepi and Eid al-Fitr in 2026 and 2027, Eid al-Adha in 2025 and 2027, and the second Isra Mi'raj in 2027.
- The Today card says when a year's holidays are not announced yet instead of showing none.

### Changed

- Updated MailKit to 5.2.0, which includes security fixes for reading email, and ZstdSharp to 0.9.1.

## [0.15.6] - 2026-12-22

### Fixed

- **WhatsApp:** a message is no longer lost when reading its chat fails; the chat is read again at every check for up to 10 minutes. A burst of more than 5 messages in one chat, or of more than 12 chats, is now delivered in full (up to 100 of each).
- **Calendar:** repeating events such as "last weekday of the month" or "every weekday" now show on the right days only, daily events that started years ago no longer disappear, and one event with impossible dates no longer hides the others.
- **Lyrics:** songs without an artist name or longer than an hour are now searched for instead of failing at the first lookup.
- **Exchange rates:** USD pairs no longer fail when Yahoo answers with its short symbol name, and a refresh asks for the selected chart once instead of twice.
- **Email (IMAP):** when a server refuses a login that worked earlier in the session, MochiDock tries again after 5, 20 and 60 minutes instead of stopping until a restart. A wrong password on the first login still stops at once.
- **Clipboard:** copying the same text again after deleting it from the history adds it back.
- **Media:** Zen and other Firefox-based browsers show their name instead of a code.
- **Weather:** the location is looked up once per run instead of at every refresh.
- **Logs and Health:** routine activity is no longer counted as an issue, PCs without a built-in display no longer log a brightness warning each time, and email subjects, senders and reminder titles are no longer written to the log.

## [0.15.5] - 2026-12-22

### Fixed

- **Mailspring:** the newest email already seen is now tracked per account, so mail from an account that syncs late is no longer skipped because another account has something newer.

## [0.15.4] - 2026-12-22

### Fixed

- **Mailspring:** an account added while MochiDock is running is now checked without a restart, and a large batch of new mail (more than 25 per account, for example after sleep) is delivered in full instead of dropping the oldest. Both came from 0.15.3 or earlier account handling.
- **AI agent status:** every recently active session is followed, not only the newest one per tool, so two busy sessions no longer raise false "finished" notices. Antigravity conversations have their own identity and are no longer named "logs". A watched folder that is deleted and recreated is picked up again without a restart.
- **AI token totals:** session logs over 4 MB are no longer skipped, which undercounted long sessions. Each log is now read only from where the last read ended, and yesterday's tokens no longer stay under "today" when a log has not changed.

## [0.15.3] - 2026-12-22

### Fixed

- **Dramatically reduced idle disk I/O (~36 MB/s → ~10 KB/s):**
  - **Mailspring:** gated polling on `(LastWriteTimeUtc, Length)` for `edgehill.db` and `edgehill.db-wal` so unchanged polls skip opening SQLite, and switched queries to use `MessageListDateIndex (accountId, date DESC)` instead of a full `SCAN Message` + temp B-tree sort.
  - **AI agent activity:** replaced 2-second recursive directory walks with `FileSystemWatcher` tracking, added a `(LastWriteTimeUtc, Length)` transcript tail cache, added file length to Cursor/Codex DB signatures, and added an overlap guard plus restart re-seed in `AiAgentActivityService`.
  - **AI usage scans:** stopped Claude Desktop cache scanning once entries fall outside the 30-minute freshness cutoff, limited Codex local token scans to the last 8 date folders, and skipped non-transcript Antigravity subdirectories (`browser_recordings`, `scratch`, `code_tracker`, `implicit`).

## [0.15.2] - 2026-12-21

### Added

- **Provider logos in the taskbar AI hover card:** each provider section starts with its logo (brand color, or the card's text color when **Monochrome icons** is on), and the live state is a small green `Working` or amber `Waiting for input` label on the right of the header instead of a full-width bar.
- **Today hover cards:** hovering an event or task shows its full title, a status line (in progress, starts in, overdue) and time, length, place and calendar. Hovering a calendar day lists that day's holiday and fasting notes and its schedule (up to 6 lines, then `+N more`), so another day can be checked without selecting it.

### Improved

- **Compact Today rows:** the three always-visible task buttons are one `⋯` button (Edit, Snooze, Mark done, Delete; the same menu as right-click) that is faint until the row is hovered, and a task without a time no longer reserves the empty time column.
- The AI provider logos are now covered by the trademark notice in `THIRD-PARTY-NOTICES.txt`, and the release workflow comment no longer says it creates a draft.

## [0.15.1] - 2026-12-21

### Added

- **Real AI provider icons:** replaced placeholder marks with the official SVG brand logos and colors on both the **AI usage** card and the **taskbar** readout block, with a **Monochrome icons** toggle under **Settings → Taskbar → AI usage**.
- **Structured taskbar AI hover popup:** replaced plain wrapped lines with provider sections, dividers, live `Working now` / `Waiting for input` pills, and aligned window rows.

### Improved

- **Sharper live agent timing:** added transcript-tail state parsing for Antigravity / T3 Code and Claude Code so `finished` clears immediately on reply completion instead of waiting on a fixed timeout, and triggers an automatic usage refresh when a turn finishes.
- **Taskbar AI status dot:** smaller `•` dot rendered in green (working) or amber (waiting for input).
- **Today card readability:** wrapped task/event titles onto 2 lines and wrapped the time column onto two compact stacked lines so titles and details have more room.

## [0.15.0] - 2026-12-21

### Added

- **AI usage reader accuracy:** reads Claude Desktop's Chromium HTTP cache (plain, gzip, brotli, and zstd via `ZstdSharp.Port`) before calling Anthropic's OAuth API, persists HTTP 429 backoff deadlines to `%LocalAppData%\MochiDock\ai-backoff.json`, enforces a 5-minute manual attempt floor for Claude, checks Codex's `state_5.sqlite` thread index before walking date folders, and adds GitHub CLI (`gh auth token` / `hosts.yml` / `GH_TOKEN`) fallback for Copilot.
- **Pace tick & burn-rate forecast:** timed AI usage bars now show a 1.5 px elapsed-time tick mark (warning color when ahead of pace) and a `Pace: ...` tooltip with a straight-line run-out forecast (suppressed during the first 1/15th of a window).
- **Quota reset notices:** watches consecutive fresh readings and raises a capsule notice when a used quota window (≥ 10%) rolls over, with a 15-minute cooldown.
- **Per-project token attribution:** clicking `Tokens today / 7d` on Claude Code, Codex, or Antigravity expands the top projects list with 7-day percentage shares (subagent logs rolled up under the parent project).
- **Live AI agent activity:** zero-setup, read-only, mtime-gated watcher across Cursor, Codex, Claude Code, and Antigravity (IDE, `agy` CLI, and T3 Code) with `● Working` / `● Waiting for input` badges on the AI usage card, a right-side status dot in the collapsed capsule, and capsule finish/waiting notices.
- **Taskbar AI usage block:** optional `AI usage` block in **Settings → Taskbar** (linked from **Settings → AI Usage → Show on taskbar**) showing remaining `%` for the top two providers with a live `●` working/waiting indicator and click-to-open **AI usage**.

## [0.14.0] - 2026-12-20

### Added

- **Taskbar readout OLED care:** the existing OLED care switch and dim delay in **Settings → Display → Screen care** now also move the taskbar readout by a few pixels every few minutes and dim it after the chosen time without input, with a separate **Burn-in protection** toggle in **Settings → Taskbar** (on by default, only effective while OLED care is on). The shift happens inside a fixed 6 px margin, so the readout never moves relative to the tray or task buttons and never clips; the dim keeps hover and clicks working, and the prayer pill turns calm and borderless while dimmed. It pauses while locked or the display is off, waits while the pointer is on the readout, brightens at once when you point at it, and adds no timer.

### Fixed

- **Taskbar readout redraw:** switching the prayer alert style or the pulse state now redraws the readout immediately instead of waiting for the text to change.

## [0.13.2] - 2026-12-20

### Added

- **Primary holiday country:** when both Japan and Indonesia holidays are enabled in **Settings → Calendar → Display**, choose a primary country (`Both (treat equally)`, `Japan (local days off)`, or `Indonesia (local days off)`). Primary holidays stay bold red and count for fasting/Qadha day-off logic; secondary reference holidays keep their normal weekday color with a muted amber dot.
- **Privacy Screen PIN prompt OLED protection:** the PIN unlock overlay now shifts position on open (and every 45 seconds while active) using the same drift bounds as the screensaver, and automatically clears and hides after 15 seconds of inactivity in both normal and pure-black modes.

## [0.13.1] - 2026-12-20

### Added

- **Taskbar prayer countdown & alert highlights:** entering the approach window switches all display modes (including `Time` only) to `<Name> HH:mm` with a live second-by-second `mm:ss` countdown and a tinted pill highlight. The post-prayer elapsed window uses the same layout with a green highlight.
- **Configurable prayer alert & alternate interval:** `TaskbarPrayerAlertStyle` (`Pill`, `PillPulse`, `TextOnly`) and `TaskbarPrayerAlternateSeconds` (default `10s`, `0` = off to flip between `HH:mm` and `in Xh Ym` in `Time` mode), available in **Weather & Prayer** and quick submenus when right-clicking the Prayer taskbar block.
- **Adzan audio & volume control:** select a local `.mp3`, `.wav`, `.m4a`, or `.wma` Adzan recording with live volume control (`0%`–`100%`), Preview/Stop in **Weather & Prayer**, and **Adzan** / **■ Stop** pills on the Prayer card. Missing files fall back gracefully to Tone.
- **Settings Back / Forward navigation:** `←` / `→` buttons beside the section title, `Alt+Left` / `Alt+Right` shortcuts, and mouse side button (`XButton1` / `XButton2`) history navigation, plus a subtle `120 ms` section transition.
- **Settings organization & card shortcuts:** consolidated all prayer taskbar readout controls under **Weather & Prayer**, mirrored **Network speed unit** (`Bytes`/`Bits`) in **Hardware & Power**, added `CardSettingsButton` to Stats, Media, Games, and Pomodoro cards, and added missing two-way `"Also in"` links and taskbar right-click `"<Feature> settings…"` items.

### Fixed

- Fixed the taskbar prayer `mm:ss` countdown freezing on whole minutes by computing live remaining/elapsed time directly against `DateTimeOffset.UtcNow` and starting the 1-second prayer timer across all display modes.
- Stabilized the taskbar Prayer block width to prevent horizontal jitter during alternating flips and `mm:ss` ticks.
- Fixed the Prayer card gear button being hidden when the Fasting Tracker is off.
- Fixed Quick Settings **Alerts → Notify**, **Mute**, and **Look → Theme** rows transiently wrapping onto an extra line while the dock opens.

## [0.13.0] - 2026-12-19

### Added

- The AI usage card estimates how much of the weekly limit one full 5-hour window costs (for example `5h ≈ 9% of weekly · 3.1 full windows left`) for Claude Code, Codex and Antigravity. It is measured from how your own 5-hour and weekly bars move together, using readings kept in `ai-limit-history.json` for 30 days, and appears once there is enough movement.

## [0.12.1] - 2026-12-19

### Fixed

- The Claude Code `Tokens today` and `Tokens (7d)` lines counted each assistant message several times, because Claude Code repeats a message's full usage on every content-block line of its log. Each message is now counted once per log file.

## [0.12.0] - 2026-12-19

### Added

- **Antigravity CLI quota:** the AI usage card reads `agy usage --json` (run without administrator rights) when the Antigravity IDE is closed, so the 5-hour and 7-day limits show as Live for `agy` CLI users. The card is now named Antigravity.
- **Local token counts:** Claude Code, Codex and Antigravity cards show a `Tokens today` or `Tokens (7d)` line read from their local session logs (read-only, cached by file time and size, no network).
- **Settings shortcut on every card:** a small gear in each card header row opens that card's Settings section directly. Cards without a header row (Stats, Media, Pomodoro, Script, Games) have none.

### Fixed

- AI usage no longer shows `Error 429` when a provider rate-limits usage reads (seen with Claude Code). The card keeps the last good bars marked `Rate-limited, as of HH:mm`, backs off for 2 to 15 minutes (honoring `Retry-After`), falls back to the Claude app's usage history when there is no earlier reading, and spaces manual Claude refreshes 60 seconds apart.

## [0.11.0] - 2026-12-18

### Added

- **Minimal Eyes** mascot character (`EyesOnly`): eyes-only mode with no body, scaled up for readability at 22×19 with theme-aware ink on both dark and light capsules.
- More lively mascot animations: calm idle habits for Mochi forms (soft squish-breathe, head tilt, double-blink, wave), autonomous look-around when the pointer is still, pop-out waving/cheering paws, sleepy pancake slump, petting warmth escalation before dizziness, Desktop Companion drag-tilt & drop-squish, drowsy pre-sleep blinks, and a waking stretch.
- **Calm transitions** (soft bounce instead of the whirlwind spin) and opt-in **Audio-reactive music bounce** (WASAPI peak meter, pauses when hidden or gaming) in Settings > Mascot > Expressions.
- Quick Settings and Tray Icon Menu updates: **Show mascot** beside the Quick Settings mascot dropdown and in Tray > Dock, **Theme** submenu and **Event and task reminders** in the Tray menu, **Controls** in Tray > Open (when enabled), **Health ›** and **Gaming ›** links in Quick Settings, and an **Open settings section** submenu in the Tray menu.

### Changed

- **Show mascot** off now balances the collapsed capsule: resting clock and clock + weather/prayer collapse the empty left column into a tight 2-item pill, and Media shows a 22×22 rounded mini album-art thumbnail on the left so song titles and synced lyrics stay dead-center opposite the equalizer bars.
- Hidden `MascotControl` instances now stop all continuous `RepeatBehavior.Forever` mood animations as well as timers.
- Increased the Clipboard card height from 250 to 360 DIPs so more items fit without clipping.
- UI consistency cleanup: named display `FontSize` tokens in `TypographyResources.xaml` and shared combo-box helpers in `TaskbarSectionView`.

## [0.10.0] - 2026-12-18

### Fixed

- Network page usage rows: totals just under 1 TB showed as "1000.0 GB" or "1023.9 GB" and could be cut off. They now switch to TB at 999.95 GB, and the value boxes are wider.

### Added

- Controls tab (off by default; turn it on in Settings): switches for Wi-Fi, Bluetooth, mobile hotspot, microphone mute and dark/light mode, and an output volume slider with mute.
- Controls tab, displays: brightness for the built-in display and brightness and contrast for external monitors (over DDC/CI), listed by the monitor's model name. Each monitor has its own sliders, so three monitors fit in the card.
- Controls tab, brightness presets: Day, Night and Movie, plus your own. Each preset remembers the level of every monitor. Right-click a preset to save the current levels, rename or delete it. The active preset is highlighted.
- **Show mascot** switch: turn the mascot off for a pill-only dock.
- Network status alerts: a capsule notice when the internet connection is lost, when it comes back (with how long it was down) and when pings keep timing out. A loss is only called after the ping hosts fail three times in a row and a Windows connectivity check (one request to msftconnecttest.com, at most every 10 seconds, only while pings fail) also fails, so a network that blocks ping is not flagged. The Network page status now shows No internet or Unstable. Tap the notice to open Network. Turn it off in Settings > Notifications; nothing is probed while it is off.

### Changed

- Ping: when the ping host does not answer, two backup hosts (8.8.8.8 and 9.9.9.9) are tried, so one blocked host no longer shows "—". They are listed in Settings > Gaming > Backup ping hosts, and the Network page tooltip names the host that answered.
- The meeting countdown in the capsule now shows for the 5 minutes before a meeting and goes when it starts (it was 10 minutes before until 5 after). The 10-minute reminder and the privacy screen are unchanged.
- The smallest text (9 to 9.5 pt, such as the FX currency labels) is now 10 pt.

### Fixed

- The meeting countdown in the capsule was cut to the first few characters of the title, hiding "in N min"; the capsule now widens to fit it, and longer text scrolls.
- Quick settings on a PC with one display: the display button sat above its **Display** label; the "Only one display connected" note is now beside the button.


## [0.9.0] - 2026-12-17

### Added

- Quick settings: choose the dock's display, switch between the native and gaming resolution, turn the desktop companion on or off and pin stats to the capsule.
- Games tab: Steam-style `.url` shortcuts and the Riot tiles show the game's own icon; **Icon…** and **Reset icon** in Settings > Gaming set a custom one; **+ Add game** stays on the tab when games are listed.

### Changed

- Quick settings: rows share one left edge and sit closer together, and the old Look group is split into Look and Screen.
- Settings > Home: the dropdowns are one width.

### Fixed

- Settings: a wide set of controls now moves below its description instead of squeezing the text (Appearance > Dock visibility showed about one word per line).

### Removed

- The **Pin dock open** checkbox in quick settings. The pin button in the dock header and the tray item do the same.

## [0.8.1] - 2026-12-16

### Fixed

- FX rate values on the FX rates tiles were drawn at 12 pt instead of 17 pt since the rolling-number change; they are back to their original size.

## [0.8.0] - 2026-12-15

### Added

- Auto-settling capsule notifications: new notifications take over the capsule briefly and then settle into the companion bubble with an unread badge; can be toggled in Settings → Notifications.
- Games tab: per-game Recent sessions list with game icons, `fps · low` readout, and 30-session-per-game (300 total) history.
- Wireless battery scanner: Windows `ContainerId` deduplication across HID/HID++ and Bluetooth.

### Changed

- Tab overflow menu (`...`) now scales with the dock's interface scale.
- Backgrounded `GowaService.StartAsync`, taskbar readout sampling, and power sampling off the UI thread; cached monitor enumeration and throttled prayer schedule updates.

### Fixed

- Taskbar readout blinking caused by per-tick z-order raises.
- Security and P/Invoke hardening across `UpdateInstaller`, `DeElevatedProcessLauncher`, `ShellLaunchPolicy`, `OutlookHelperHost`, and `MailCredentialStore`.
- UI motion regressions in `TaskbarHoverCardWindow`, `CardSelectionMotion`, `RefreshFeedback`, `StaggerMotion`, and `ListReflow`.

## [0.7.3-beta] - 2026-12-15

### Changed

- Animations share one set of timings across the dock, cards, tabs and lists, and respect the Windows reduced-motion setting.
- The place you typed is shown everywhere. The prayer card also shows the name the map lookup returned beside it.

### Fixed

- A failing selection animation on the Email, Discord, WhatsApp or Apps cards no longer closes MochiDock; it is logged instead.

## [0.7.2-beta] - 2026-12-15

### Added

- **Ramadan and qadha fasting tracker** (off by default, Settings → Weather & Prayer): a Fasting page in the Prayer tab keeps the number of fasts still owed and spreads them over the best days before Ramadan (shorter fasts, Monday and Thursday, Ayyamul Bidh, days off; at most 2 in a row). Days you plan yourself stay when the plan is rebuilt. Planned fasts have a checkbox like tasks, planned days show a ring and done days a ticked disc on the Today calendar, Ramadan is tinted with day chips 1–30 (fasted/missed) and a right-click menu, and a capsule notice after Isha announces a fast planned for tomorrow. The log stays on this PC, outside the settings file.

### Fixed

- **Verification code false positives on dates**: daily report emails (e.g. `1214` with `ソースコード` / `コードレビュー` or `source code` / `code review`) and unlabelled numbers matching the email's arrival date are no longer offered as verification codes.
- **Dock closing while a pop-up is open**: moving the mouse to a confirmation or message from the dock no longer closes the dock, and those pop-ups now appear just under it.
- **Stats pages no longer cut off at the bottom**: removed the extra minimum height on Network's "Last minute" box and compacted Games' "In front" telemetry into a 2×3 grid so recent sessions fit without hidden scrolling.

## [0.7.1-beta] - 2026-12-14

### Changed

- **Pop-ups in MochiDock's own style**: the update prompt, confirmations and error messages follow your theme and show your mascot, instead of the plain Windows box. The update prompt lists what's new, with **Update now** and **Not now**. The "already running" and startup-error messages are unchanged.

## [0.7.0-beta] - 2026-12-14

### Added

- **Dock header right-click menu**: right-clicking the expanded dock header opens snooze, privacy screen, pin dock open, reset to top center, move to monitor and settings; right-clicking a tab button offers hiding that tab or opening Tab settings.
- **Games in the tray menu** (when the Games tab is enabled).
- **Games tab** (off by default, Settings → Tabs & Modules): launch your games and see today's, this week's, 30-day and all-time hours, a daily chart, average FPS and when you last played. Add games in Settings → Gaming; League and VALORANT appear when the Riot account switcher is on. All-time totals start from the history already recorded.
- **Riot account switcher** (Settings → Gaming → Riot accounts, off by default): keep one Riot sign-in for League of Legends and one for VALORANT, then launch either from Settings or the Games card. It copies the Riot Client's own "Stay signed in" session, encrypted for your Windows account; no password is typed or stored. It refuses to switch while a Riot game is running, or when the signed-in account has not been saved. Riot does not officially support this.
- **AMD custom scaled resolutions** (Settings → Display): add and remove custom resolutions for Radeon cards, with a backup of the registry values and a display-driver restart.
- **Home page in Settings**, with everyday settings and shortcuts to every area. Search now finds individual settings, not only pages.
- **"Not a game"**: tell MochiDock an app is not a game, from the Games card or Settings → Gaming.
- **OLED care** (Settings → Appearance → Screen care, off by default): helps prevent burn-in on OLED screens. The compact dock moves by a few pixels every few minutes, so its text and edges don't stay on the same pixels. After a chosen time without keyboard or mouse input (2 to 15 minutes, or never) it dims, and it brightens again as soon as you're back or a notice arrives.

### Changed

- **Tray icon menu reorganized** into the same groups as Settings (`Dock`, `Alerts`, `Privacy`, `Display`), with everyday actions at the top and `Reset dock to top center` in the main list.
- **American spelling** for all on-screen text (`color`, `center`, `maximized`, `canceled`, `gray`, `behavior`).
- **Quick settings in the dock reorganized**: snooze, the privacy screen and pin dock open sit in a row at the top; below are Alerts, Look and Privacy, colored like the Settings sidebar. Monitor, position, badge style, desktop companion and pin stats moved to their Settings pages, one "›" link away. The tab count no longer reads more than its total.
- **Settings reorganized** into Look, Alerts, Daily, PC, Privacy and System. New **Display** and **Privacy** pages; General is merged into **Theme & Dock**; the birthday moved to Calendar and gaming Do Not Disturb to Notifications; rarely used options sit under "More options". Saved settings are unchanged and old links still open the right page.

### Fixed

- **Copy Code missing for Japanese, Chinese and Korean mails**: codes such as Meta's ログインするにはコード「852010」 are now found, including full-width digits and codes in 【】. Order numbers and yen amounts are still ignored. A mail already in the dock gets the button after the next mail refresh.
- **Taskbar readouts missing on secondary monitors after RDP, unlock, sleep or display changes**: strips now stay visible on top and rebuild across a 15-second sweep when monitors reconnect.
- **Full-screen video treated as a game**: playing YouTube or other media full screen (for example in Zen Browser) no longer switches the dock to gaming mode.
- **Taskbar readouts covering app icons** on narrow or crowded taskbars: the readouts now shorten their labels, drop trailing blocks or hide, and each monitor can be set to Auto, right side only or off.
- **Drop-downs and tooltips too big at a larger Interface size**: at 125% they showed at about 156% because the zoom was applied twice, and drop-down lists came out wider than their box. They now match the rest of the dock and the Settings window.
- **Outlook helper failing over and over (portable and source builds)**: these copies held an incomplete `MochiDock.OutlookHelper.exe` beside the app, which MochiDock started instead of the complete one in `OutlookHelper\`. It failed about every 80 seconds, filling the Windows Application log, and no Outlook mail arrived. Only a complete helper is started now. If it keeps failing, MochiDock tries five times with growing pauses, then stops and says so in **Settings → Health**. The installed version was not affected by the incomplete copy.

## [0.6.9-beta] - 2026-12-12

### Fixed

- **YouTube thumbnails cut off**: the Media card showed only the left side of a YouTube thumbnail. The art is now centered in a tile whose width follows its shape: wider for videos (with only a little trimmed from each side, so the audio output name still fits), narrower for Shorts, square for album covers. The audio output button's tooltip shows the full device name.

## [0.6.8-beta] - 2026-12-12

### Added

- **More for dashboards on the local dashboard pipe**: besides media, system and the capsule text, dashboards now also get the weather, your FX pairs with their 24-hour change, the next prayer, today's remaining events, AI usage and the Pomodoro timer. They can start, pause and reset the Pomodoro, and ask for one FX pair's 7-day, 1-month or 1-year chart. The pipe is still off by default (**Settings → Updates & Data → Local dashboard pipe**) and only your own Windows account can connect; with it on, today's event titles are part of what it shares.

## [0.6.7-beta] - 2026-12-12

### Fixed

- **AI usage rows in one order**: every card in the AI usage tab now lists its limits shortest first (5 hours, then 7 days, then month). Antigravity used to show 7 days before 5 hours while Claude Code showed the reverse.
- **Antigravity keeps its last reading when closed**: MochiDock saves each live Antigravity reading, and while the IDE is closed the card shows it as "Last seen HH:mm" in a grey chip, after a MochiDock restart too, with the renewal countdowns still running. Before, it fell back to figures without the 7-day and 5-hour limits and could still be marked "Live". A saved reading never triggers low-usage alerts.

## [0.6.6-beta] - 2026-12-12

### Added

- **Local dashboard pipe (opt-in)**: dashboard tools such as WigiDash, Stream Deck, Rainmeter or a script can read the playing track (with album art), CPU, GPU, RAM, volume and the capsule text, and send play/pause, next/previous track, mute, volume and show-card commands. Turn it on in **Settings → Updates & Data → Local dashboard pipe**; it is off by default, and while it is off nothing listens. Only your own Windows account can connect, never another PC.

### Changed

- **Long romanized lyric lines scroll**: the romanized reading under a lyric line in the capsule now scrolls with the line's timing instead of being cut off with "…".

## [0.6.5-beta] - 2026-12-10

### Fixed

- **Network speed read too high**: the dock and taskbar added up every adapter, so Tailscale, Hyper-V and other virtual adapters counted traffic twice, and a speed test on a gigabit line showed about four times the real rate. Speeds now come from the one physical adapter in use, the time is taken right after the counters are read, and a sample faster than the adapter's link speed is dropped and logged in the diagnostic log.

### Added

- **Network usage totals**: the Stats Network page shows what you downloaded and uploaded today, this month, this year and in total (with the date it started), kept as one small row per day. Traffic while MochiDock is not running is not counted. **Settings → Updates & Data → Reset usage totals** starts them over.

## [0.6.4-beta] - 2026-12-09

### Changed

- **Network speed unit in the Stats card**: the Stats card's network speeds, peaks and chart scale now follow **Settings → Taskbar → Network speed unit**, so choosing Bits shows Mb/s (as internet speeds are quoted) on both the taskbar and the Stats card. Disk speeds and data totals stay in bytes.

## [0.6.3-beta] - 2026-12-09

### Fixed

- **Settings reset after a Windows shutdown**: if Windows ended MochiDock while it was saving, `settings.json` could be left missing and MochiDock started with default settings. Saves now swap the file in one step, settings are saved as soon as Windows announces shutdown, and a missing or damaged file is restored from the newest good copy.

## [0.6.2-beta] - 2026-12-08

### Added

- **Set the order of the dock's tabs**: choose which tabs appear and drag them (or use the arrows) into the order you want in **Settings → Tabs & Modules**. Earlier tabs stay on the dock strip and later ones move into ⋯ when space is tight. **Reset order** goes back to the default.
- **Drag to reorder taskbar blocks**: blocks in **Settings → Taskbar → Blocks, side and order** can now be dragged as well as moved with the arrows. Each block keeps its Left or Right side.
- **Clearer dragging**: the card you hold fades, a copy follows the cursor, a line shows where it will land, and rows slide into place when they move. Turning off Windows animation effects turns the slide off.

### Changed

- **FX times in your time zone**: the FX card shows when rates were checked in your PC's local time. The tooltip gives both local time and UTC.

### Fixed

- **FX rates marked "stale" while working**: "stale" now appears only when checks are failing. A pair whose market publishes slowly (such as IDR in the Jakarta afternoon, or any pair at the weekend) shows the time its rate is from instead.
- **An older daily rate replacing a newer one**: the daily backup rates now fill in only pairs that Yahoo Finance could not fetch, and never replace a newer rate. Failed FX checks are written to the log.
- **Tab names sitting above their descriptions** in Settings → Tabs & Modules.

## [0.6.1-beta] - 2026-12-07

### Added

- **Privacy screen lock-screen notifications and glanceable info**: the Privacy Screen now live-displays active dock notifications (WhatsApp, Email, Discord, Other apps) with three privacy detail levels (**Icons & counts only**, **Sender & title**, or **Full preview**), plus optional **Now playing**, **Weather**, **Next prayer**, and **Next meeting** readouts using MochiDock's native vector icons and a **Small / Medium / Large** overlay size setting (**Settings → General → Privacy screen**).

### Fixed

- **Header "⋯" menu staying visible after disabling tabs**: the overflow cutoff no longer charges the extra active "⋯" pill width when all enabled tabs fit without a More button, and wide strip labels no longer inflate the reserve for shorter overflow tabs.

## [0.6.0-beta] - 2026-12-07

### Added

- **Countdowns tab**: count down to dates (a trip, a release, Eid), with each chosen country's next public holiday (with its flag) and your birthday added for you (switch these in Settings > Calendar and Settings > Mascot), and tick off daily habits with streaks.
- **Week tab**: a week in review with focus time, tasks done, meetings, game time and messages against the week before, focus per day, the face your mascot wore most and your best day. A capsule notice says when last week's review is ready (Settings > Notifications).
- **Room tab**: your mascot's room with pets today, today's faces and a daily care streak (pet it or tick a habit). Streaks of 3, 7, 14 and 30 days unlock a bow, a flower clip, a beanie and a tiny crown to wear; unlocked items stay unlocked.
- **Join from a meeting reminder**: click **Join** on the timed capsule reminder to open the displayed meeting's conferencing link. Clicking the reminder text still opens **Today**.

### Changed

- **Countdowns from your calendar**: the Countdowns tab now lists the all-day events from your linked calendars for the next 60 days, next to holidays and your birthday. Countdowns can no longer be added by hand.
- **Habits take less room**: daily habits are a row of tick chips under the countdowns; right-click a chip to delete it.
- **Countdowns stay in their tab**: countdowns no longer take over the capsule, so the clock and weather stay there.
- **Tabs that don't fit go into a stable "⋯" menu**: with many tabs on, the strip keeps a fixed cutoff so tabs never jump in or out on click. Selecting a tab from the menu highlights the **⋯** button with that tab's icon and label and marks it in the menu.
- **Stats module strip**: all seven module chips share equal width, with **Battery / Power** grouped before **Games** (`CPU · GPU · Memory · Drives · Network · Battery · Games`).
- **Timed "All tasks done" celebration**: finishing the last task due today plays a 5-second cheer followed by a 30-second **Proud** checkmark celebration before returning to the normal resting rotation.
- **One name per feature**: the timer is Focus everywhere (it was also Pomodoro, Focus Session and Studying), and the system tab is Stats everywhere (it was also Performance). Other names were made consistent too: Media, Clipboard, File shelf and Phone Drop, AI usage, FX rates and Desktop companion.
- **Pengu redesigned**: Pengu now has small flippers at his sides and a feather tuft on top, so he no longer has Mochi's plain squircle shape. A smaller heart-shaped face mask shows more of his dark hood. His look is now frost: an ice-blue rim and glow, and a red scarf whose loose end sways now and then and flicks when he is petted. On the Snowy face he keeps his own scarf instead of getting a second one. His beak now sits between his eyes. With **Mascot mouth** turned off for Pengu he keeps a small closed beak instead of none.
- **Email and Discord card code**. Dedicated view models now own the message histories, selection and actions. The main view model handles notification rotation, quiet rules and dock navigation.
- **Old WhatsApp engine removed from the repository**: the GOWA program committed with the first release was out of date and never used; MochiDock downloads and verifies its pinned version on demand, as before. `GOWA/*.exe` is now ignored, and the notice in THIRD-PARTY-NOTICES.txt says the program is not bundled.
- **Settings reorganised**: every setting now has one place, in 19 sections. New **Shortcuts** holds every keyboard shortcut, each recorded by pressing the keys: privacy screen, quick-add task, cycle audio output, toggle resolution and window sizes. New **Capsule** gathers what the collapsed capsule shows (weather, next prayer, meeting countdown, pinned stats, ping while gaming) and its layout. New **Discord & Other Apps** shows whether Windows allows notification access and which other apps go to the Apps card. Reminders moved to Calendar, Do not disturb while gaming and its let-through list to Gaming & Display, charger pop-ups to Hardware & Power, and AI Usage to Daily & Media. WhatsApp now asks where the engine runs first, and Email has headings for adding an account, filtering and Outlook folders. Labels use the same words in the window, the dock's quick settings and the tray menu.
- **Quick settings regrouped**: the dock's Settings tab now follows the Settings window: Notifications, Dock, Privacy, Look and Tabs, with the same names. It adds Pin dock open, Pin stats to capsule and a Privacy screen button, the mascot is a dropdown instead of ten buttons, and each group's link opens its own Settings section (reminders open Calendar).
- **Settings search finds rows**: searching for words such as "discord", "charger" or "do not disturb" now finds the section and scrolls to the matching row.
- **Tray menu regrouped**: Open, Dock, Notifications, Privacy, Display (Monitor and Resolution together), then Settings; Start with Windows sits next to Settings, the lyric and alert toggles stay in Settings, and a shortcut key is shown only while that shortcut is on. **Settings…** keeps an open Settings window on its current section.
- **Animal mascots have idle habits**: every 20 to 60 seconds, while relaxed, Pengu flaps his flippers, tilts his head or hops. Usagi flops an ear, twitches her nose or tilts her head, Shiba flicks an ear, Kuma twitches an ear, and Kuro and Shiro flick an ear on top of their tail sway. Petting a cat also flicks an ear.
- **Kuro looks electric without the star**: the little stars beside Kuro's and Shiro's tails and Pengu's sparkle are gone. Kuro's yellow glow and outline now crackle like static now and then, when petted, and all through the Electric face. Petting Pengu also flaps his flippers, and petting Shiba or Kuma flicks both ears.
- **Pengu acts like a penguin**: he beams and flaps in Freezing and Snowy weather instead of shivering, his flippers hang limp when Hot, and his waddle (Music, Cheering) is a slower step from foot to foot instead of a fast shake. He also has his own round, glossy eyes with a highlight.
- **Kuro's and Shiro's mouth lowered**: their nose, mouth and whiskers sit a little lower, so the mouth no longer runs into the eyes at the capsule size.

### Fixed

- **Focus timer missing from the capsule**: with weather in the capsule too, the running timer had no room and only the tomato and the weather showed. The capsule now widens to fit the timer.
- **Week tab crash**: opening the Week tab crashed MochiDock on Windows set to a language with one-character day names (Japanese). The day labels are fixed, and a drawing error in a new card no longer closes the app.
- **Companion speech bubble behind the mascot**: the bubble sometimes slipped behind the companion after it was shown, dragged or moved back on screen. It now always stays in front.
- **Companion speech bubble off-centre and rough**: the Desktop Companion's speech bubble now sits centred over the mascot, stays on screen near the screen edges with its tail still pointing at the mascot, and is one smooth shape with a curved tail, a shadow under the tail too, and a short pop-in.
- **Mascot faces off-centre**: noses, mouths, beaks and some faces sat to the side of the eyes. Pengu's beak and Usagi's, Shiba's and Kuma's noses and mouths were about a pixel to the right in the capsule, more on Matcha. Kuro's and Shiro's star eyes, coin eyes and sunglasses were up and to the left. Mochi's star, coin, sunglasses and tear faces were off on Matcha. Every face now lines up with the eyes on every theme. Kuro's and Shiro's tears now sit at the same height as the other mascots' (a unit lower).
- **Clock hidden by the next prayer**: with weather off, the capsule showed "Fajr in 4h" all evening instead of the time. The clock now always stays, and the next prayer sits beside it in the weather's place as a crescent and "Fajr 3h 37m".
- **Ping in the gaming capsule did nothing**: the switch only changed a text version of the capsule that is not shown during a game. The gaming readout now shows the ping after the FPS.
- **Pinning stats snapped the capsule**: with the Performance card's Gaming mode on, pinning stats jumped straight to the gaming readout instead of sliding to its size; it now animates like other capsule changes.
- **Pin dock open from the tray**: pinning a closed dock from the tray menu now also opens it, and unpinning it from the tray closes it again (unless the pointer is on the dock).
- **Dock staying open after the quick-add shortcut**: a dock opened by a shortcut or the tray, without the mouse, never closed when you clicked another window. It now closes when another window takes the focus, unless it is pinned.
- **Holiday flags on the Today card**: Japanese and Indonesian holidays showed the letters "JP" or "ID" instead of a flag, because Windows' emoji font has no country flags. The holiday banner and the day tooltip now draw small flags.
- **Meeting reminder links after a calendar refresh**. Join uses the current link for the displayed meeting. If the meeting is removed or its link is no longer supported, the Join button disappears.
- **Updates & Data out of date**: the "Check for updates automatically" box now follows an import or reload.
- **Tray menu's Start with Windows check**: it now updates as soon as Windows reports the logon task.
- **Settings saved from an old copy**: "Start with Windows" (from the tray or the startup check), the FX chart span and the save on exit now go through the same settings path as everything else. Before, they could save a copy of the settings held from before an import, and the tray's Start with Windows did not update an open Settings page.
- **Care streak after a missed day**: the Room no longer shows 0 on the morning after one missed day.
- **Long countdown titles cut mid-word**: long countdown names now end with an ellipsis and show the full title on hover.
- **Dock closing after the Countdowns tab**: the dock no longer stays open after deleting or adding a habit.
- **Activity cards resetting every minute**: background face tracking no longer rebuilds open activity cards or saves the activity log every minute.
- **Unticking an earlier task**: unticking a task completed on an earlier day now removes it from that day's count instead of today's.
- **Week in review notice shown twice**: changing when the week starts mid-week no longer shows that week's review notice a second time.
- **UI/UX consistency, accessibility and mixed-DPI polish**: unified primary/secondary button and Room accessory chip sizing, Matcha contrast and live theme redraws, PerMonitorV2 mixed-DPI window scaling, keyboard focus and activation across cards and controls, declarative Media per-app volume mixer, Weather loading/unavailable states and `Change city` alignment, WhatsApp send safety, and Downloads error and cancel feedback.

## [0.5.19-beta] - 2026-12-04

### Added

- **Automatic quiet**: pop-ups can now hold themselves during a calendar meeting, a Pomodoro focus session or a full-screen app or presentation (**Settings → Notifications → Automatic quiet**, each off by default). Games keep their own Do Not Disturb; apps on the gaming allow-list still come through.
- **While you were away**: when automatic quiet, quiet hours or a snooze ends, one summary card lists what arrived in the meantime (WhatsApp, Discord, other apps and email, with the latest previews). Muted apps are not counted; turn it off with **Show a summary afterwards**.
- **Meeting countdown**: the capsule shows the next meeting from your calendar (`Standup · in 7 min`, then `· now`) from 10 minutes before until 5 minutes after it starts; clicking it opens **Today**, where the meeting link is. Media, notifications and alerts still take the capsule first. Turn it off in **Settings → Calendar**.
- **Health page**: **Settings → Health** shows each integration (WhatsApp, email, notification access, calendar, weather, CPU temperature, automatic quiet) as working, needing attention, estimated or off, with a button to the settings that fix it, and **Copy diagnostics** copies the version, these states and recent log lines with keys, tokens and passwords masked.
- **Quick-add task shortcut**: an optional global hotkey (**Settings → Calendar → Tasks**, off by default, `Ctrl+Alt+T`) opens **Today** with the task box focused, so you can type something like `Call Sam tomorrow 5pm` and press Enter. It needs the Today tab (otherwise it shows a short capsule notice), never takes focus from a running game, and reports a shortcut already used by another app.
- **Clipboard search & filter**: a search box (every word must match, any order) and an **All / Pinned / Links** filter on the **Clipboard** card; `Esc` clears the search, and the empty state says when nothing matches.

### Fixed

- **WhatsApp draft sent to the wrong chat**: muting a chat, or dismissing or reading a message so the card moved to another chat, could leave the first chat's unsent text in the reply box, ready to be sent to the next chat. The text now always stays with the chat it was typed for.
- **Discord messages staying in the dock after being read**: a Discord item now leaves the dock when its Windows notification leaves Action Center, for example after opening the message in Discord or clearing the notification.
- **First-run welcome hidden with hardware alerts off**: the capsule's welcome notice only appeared while hardware alerts were on; it now shows for every new install.
- **Capsule notice opening the wrong page**: after a sustained-heat notice, clicking a later low-battery, rain, AI usage, PUBG, reminder or hardware notice could open the Stats 24 h page instead of its own page. Each notice now replaces the previous one completely.
- **Links and folders opening with Administrator rights**: web pages, meeting links, the WhatsApp, Discord and Mailspring apps, Outlook and Explorer folders opened from MochiDock now start with your normal rights instead of MochiDock's Administrator rights. Only web, mail and those app links are opened; a calendar or provider link to a file or another kind of program is refused.
- **Mailspring opening with Administrator rights**: opening an email from a per-user Mailspring install now starts Mailspring with your normal rights instead of MochiDock's elevated ones.
- **Games readout weather**: the FPS readout showed a blank gap instead of the temperature when weather was available; it shows the temperature again and stays empty only when there is no forecast.
- **Shiro on light themes**: Shiro's outline is a little thicker so the white mascot keeps its edge on the Matcha background.
- **WhatsApp reply switching chats**: after you replied in the WhatsApp card, it jumped to the most recent conversation even when the chat you had open was still there. It now stays on your chat and moves only when that chat is gone.
- **Damaged or hand-edited settings**: a settings file with a missing or `null` value (for example the download folder) no longer breaks the app. Startup and **Import settings** now prepare settings the same way; import still rejects invalid mail accounts and prayer sound modes.
- **Button actions crashing the app**: an error in an asynchronous button action (media controls, refresh buttons, WhatsApp send, settings actions and more) is now logged instead of closing MochiDock.
- **Phone drop timeout reply**: when a phone transfer timed out or was stopped, the phone now gets the "stopped or timed out" answer instead of a dropped connection.
- **WhatsApp read sync clearing the wrong chat**: a read receipt or reply for one chat could clear another chat whose number contained it (for example `628123` and `6281234567`). Chats now match exactly, still treating `628123:12@s.whatsapp.net`, `628123@c.us` and `628123@s.whatsapp.net` as the same person, and never matching a group or linked id by its digits.

### Security

- **Bundled SQLite patched**: the bundled SQLite now comes from Microsoft.Data.Sqlite 11 (SQLite 3.53.4 through `SQLitePCLRaw` 3.0.5) instead of `SQLitePCLRaw` 2.1.6, whose SQLite had CVE-2025-6965 (GHSA-2m69-gcr7-jv3q, High).

### Changed

- **Taskbar readout, updater, battery and WhatsApp code**: the taskbar readout (settings, sampler, blocks), the updater (check, banner, chip, What's New, one-click install), device batteries with total power (device list, Battery chip, power history and log) and the WhatsApp card (messages, drafts, sending, read sync) moved out of the main view model into `TaskbarReadoutViewModel`, `UpdatesViewModel`, `BatteryViewModel` and `WhatsAppViewModel`, each with app tests; nothing changes on screen. The power chip's tooltip now follows each new reading. What's New now also reappears as soon as the first-run welcome banner closes. Tray and hotkey handlers no longer wait on the UI thread, and the prayer card redraws once per change.
- **Documentation check**: Markdown changes now run a link and whitespace check in CI.
- **UI tests**: a new `MochiDock.AppTests` project builds every card and settings section in the Default and Matcha themes and checks that all themes define the same resources; CI runs it. The render checks in `tools/verify` were brought up to date with the current controls.
- **.NET 10**: MochiDock, its Outlook helper and the GOWA relay now target .NET 10 (`net10.0-windows10.0.19041.0`), with the .NET 10 versions of Microsoft.Data.Sqlite, System.Management and ProtectedData. The portable `Publish\` folder needs the **.NET 10 Desktop Runtime**; the installer stays self-contained.
- **Code analysis**: package versions live in one `Directory.Packages.props`, the recommended .NET analyzers run on every build, and CI fails on any new analyzer warning (`.editorconfig` lists the rules whose existing hits are still to be fixed).
- **Reproducible builds**: `global.json` pins the .NET SDK, NuGet versions are locked in `packages.lock.json` (CI and release restore with `--locked-mode`), GitHub Actions are pinned to commit SHAs, Dependabot proposes weekly updates, CI reports code coverage and fails below 85 % for `MochiDock.Core`, and a `MochiDock.sln` builds and tests everything from the root.

## [0.5.18-beta] - 2026-12-04

### Added

- **Three New Mascots — Usagi, Shiba & Kuma**: added **Usagi** (bunny mochi with wiggling ears), **Shiba** (golden Shiba Inu with cream cheeks and eyebrow dots), and **Kuma** (honey-cocoa bear with round ears and cream snout) across the dock, 4-column Mascot gallery, Quick Settings, and Desktop Companion.
- **In-App What's New & Pre-Update Highlights**: added a post-update **What's New** banner parsed from the embedded changelog (with **What's new** replay in **Settings → Updates & Data**), plus pre-update highlights in the update banner and confirmation prompt.
- **Per-Mascot Mouth Toggles**: split **Mascot mouth** into independent toggles for **Kuro**, **Shiro**, **Pengu**, **Usagi**, **Shiba**, and **Kuma** while keeping legacy `ShowCatMouth` compatibility.

### Changed

- **Pengu 3D Polish & Personality Pack**: smoothed Pengu's brow curve, added 3-stop cream face shading, a plump two-tone amber beak with specular highlight, happy chirp beak, music/cheering waddle tilt, mood-reactive hood tints, and petting blush pulse across mascots.

### Fixed

- **Dynamic Banner Window Height**: `MainWindow` now dynamically expands for visible top banners (`FirstRunWelcomeBanner`, `UpdateBanner`, `WhatsNewBanner`) so tall cards like **FX Rates** and **File Shelf** are never clipped at the bottom.
- **WhatsApp Send Button & Smooth Beak Tracking**: matched the WhatsApp **Send** button height (`30` DIPs) to the reply box, and disabled layout rounding on `FaceExtras` and `PenguinBeak` for smooth sub-pixel gaze tracking.

## [0.5.17-beta] - 2026-12-03

### Added

- **Pengu Mascot & Penguin Theme**: added **Pengu** (`PenguinMochi`) as a selectable mascot across the dock, Mascot gallery, and Desktop Companion, along with the **Penguin** deep arctic-charcoal dark theme (`#191E2B` surfaces, `#F5F1E6` cream text, `#EAA34A` amber accents; Auto mascot selects Pengu).
- **Clear Cached Media Button (`×`)**: added a compact `×` button beside the Media card track title to clear stale cached media, artwork, and lyrics (such as closed YouTube tabs left paused in Windows GSMTC) until playback resumes or a new track starts.
- **Configurable Download Folder & Live Capsule Progress**: added a folder picker and Reset control in **Downloads** (`DownloadDirectory`, local-only), live de-elevated `yt-dlp` progress streaming, and compact capsule progress/completion notices when the dock collapses mid-download.

### Changed

- **Retired Legacy Keyed FX Provider**: removed the unused legacy keyed FX provider and credential store, keeping the keyless FX rates cache and display.

### Fixed

- **Downloads "Show file" Selection**: fixed **Show file** to highlight the downloaded file directly in File Explorer instead of opening the Documents folder on paths with spaces.

## [0.5.16-beta] - 2026-12-03

### Added

- **Opt-In Pinned Clipboard Persistence & Reordering**: enable **Settings → Tabs → Save pinned items across restarts** to store pinned clipboard items encrypted locally (`%LocalAppData%\MochiDock\clipboard-pinned.dat` via Windows DPAPI, deleted when turned off or uninstalled). Pinned items stay grouped at the top, support drag-and-drop and `Alt+Up`/`Alt+Down` reordering, and include an inline **Show more / Show less** expandable preview with richer hover tooltips.
- **Clear Logs Action**: added a **Clear logs** button under **Settings → Updates & Data → Diagnostic logs**.

### Changed

- **Clearer Pinned Clipboard Styling**: pinned rows now stand out across all themes with a left accent bar, highlighted row border/tint, `· Pinned` label, and a filled accent pin button.
- **De-Elevated Child Processes & Hardened Update Staging**: local GOWA and `yt-dlp` child processes now launch de-elevated with the desktop user's token; one-click updates stage installers under `%ProgramData%\MochiDock\Updates` with Administrators/SYSTEM-only ACLs and reparse-point checks.
- **Privacy & Redaction Hardening**: clipboard history collection is now opt-in (default off, capped at 32 KB, honoring Windows password-manager privacy formats), diagnostic/crash logs scrub WhatsApp payloads and sensitive paths/tokens, and settings imports normalize and report skipped fields.
- **Accessibility & Keyboard Navigation**: deliberate tray opens activate keyboard focus, header tabs advance in a single `Tab` press, WhatsApp message rows are keyboard-focusable, and Today calendar days expose full automation labels.
- **Stats Tab Prewarming & Calendar Task Dots**: prewarms the **Stats** card in the background after startup for faster first open, and centers task indicator dots on **Today** calendar days.

### Fixed

- **Clipboard Capture Reliability**: switched to a single `IDataObject` read with short retry backoff on clipboard-busy (`COMException`) errors so rapid copies from Chromium/Electron apps are no longer missed, and kept the dock expanded during in-dock drag-and-drop.
- **WhatsApp Draft & Target Routing**: drafts are now isolated per `(DeviceId, ChatJid)` and quick replies/reactions stay anchored to the active chat even when other conversations receive updates.
- **Core Reliability & Timing**: fixed `yt-dlp` output verification in `DownloadsCardView`, serialized game-capture transitions and exit flush, fixed stale weather/prayer state on city changes, moved Mailspring polling off the UI thread with composite `(date, id)` pagination, fixed calendar ETag date rollover, added Phone Drop idle batch expiry and download chunk timeouts, and tightened Pomodoro/Script Reader/FX 24h delta accuracy.

## [0.5.15-beta] - 2026-12-02

### Changed

- **Unified Audio Output Switch Notice**: changing the default playback device from anywhere (Windows taskbar, plugging in headphones/Bluetooth, Media card, or `Ctrl+Alt+A`) now shows a speaker icon and `Audio · <Device Name> (<vol>%)` (or `(Muted)`) in the capsule without being overwritten by the volume bar, refreshes the Media card output label automatically, and peeks cleanly in Auto-hide modes.

## [0.5.14-beta] - 2026-12-01

### Added

- **Selectable Audio Output Cycle Devices**: choose which playback devices are included when cycling via the Media card Audio Output button or `Ctrl+Alt+A` under **Settings → Music & Lyrics → Cycle devices** (also reachable via right-click Audio Output → **Choose cycle devices…**).
- **WhatsApp Multi-Reply & Multi-Line Flow**: `Shift+Enter` for multi-line messages, indented `"You"` sent bubbles in the message feed, a 6-second smart grace window (paused while typing, focused, or hovered) with GOWA outgoing-echo suppression, and one-click **Dismiss** / `Esc`.

### Changed

- **Per-App Volume Mixer polish**: hybrid dynamic Media card height (`170` → `290` DIPs for up to ~6 apps, then smooth scrolling), crisp fixed-position vector speaker/mute icons, click-anywhere-on-track sliders (`ModernDarkSlider`), and per-app mouse-wheel volume (`±5%`) without intercepting mixer list scrolling.
- **Fullwidth Lyric Normalization**: converts fullwidth Latin letters, digits, spaces, and ASCII-style punctuation in synced/plain lyrics and romaji to halfwidth while preserving Japanese kana, kanji, punctuation, and Hangul.

### Fixed

- **Per-App Volume Mixer session detection**: fixed Core Audio COM interop (`IAudioSessionEnumerator` IID typo, flat vtable layout with `[ComImport]`, shared `MMDeviceEnumeratorComObject` RCW) and added `eCommunications` endpoint lookup so active apps and System Sounds appear reliably (including over RDP).

## [0.5.13-beta] - 2026-12-01

### Added

- **Dock Visibility Modes (`Always`, `Minimal dot`, `Auto-hide`, `Auto-hide when maximized`, `Mascot only`)**: configurable in **Settings → Appearance & Dock**, Quick Settings (**Privacy & Dock**), and the tray menu, with 4 DIP top-edge cursor peek and automatic Desktop Companion speech-bubble notification forwarding (click bubble to open MochiDock) in `Mascot only` mode.
- **Top Position Presets (`Left` / `Center` / `Right`)**: one-click horizontal snap buttons in both **Settings → Appearance & Dock** and Quick Settings (**Privacy & Dock**).

### Changed

- **Expanded & compact drag-to-move**: drag horizontally from any non-button area of the expanded header bar (or the compact pill without hover-expand interrupting) to reposition the dock along the top edge.
- **Smooth auto-hide & peek animations**: slides up/fades out when auto-hiding and slides down/fades in when peeking (Privacy Screen and fullscreen games remain instant).
- **Dev publish script (`scripts/publish.ps1`)**: skips creating a Desktop shortcut by default so the installed release `MochiDock.lnk` is never overwritten; passing `-CreateShortcut` creates `MochiDock (Dev).lnk`.

## [0.5.12-beta] - 2026-12-01

### Added

- **Per-app Volume Mixer (`IAudioSessionManager2`)**: added a clean-room Windows Core Audio session mixer button inside the **Media** card (next to the audio output switcher) with per-app mute toggles, sliders, percentages, and 2-second live refresh.
- **Global Audio Output Switch Hotkey**: added an opt-in global shortcut (default `Ctrl+Alt+A`, configurable under **Settings → Music & Lyrics → Audio output**) to cycle between playback devices (e.g., speakers ↔ headset) with a brief capsule notice.
- **Device battery charge & awake tracking**: persists per-device last-charged timestamps and active awake time (`%LocalAppData%\MochiDock\device-battery-stats.json`) and displays `Charged … · … awake` in the **Taskbar Batteries** hover card.

### Fixed

- **Unfilled `0%` wireless battery guard**: treats sudden `0%` readings from waking or newly-seen non-charging wireless devices as unknown (`—`) unless the device was previously observed below `10%`.

## [0.5.11-beta] - 2026-12-01

### Added

- **Privacy Screen (Soft Lock)**: multi-monitor blackout overlay (`Ctrl+Alt+L`, tray menu, and **Settings → General**) that covers all connected screens without triggering Windows `Win+L` multi-monitor resets, with a dim drifting clock + sleeping mascot (or Pure black), optional local salted-hash 4–8 digit PIN, and automatic hiding of both the top dock and Desktop Companion while active.

### Changed

- **Quick Settings & Full Settings polish**: added `Mute Other Apps`, a `Taskbar ›` shortcut link, and an aligned `Show floating companion` toggle to Quick Settings; reordered **Settings → Mascot** (`Live preview → Character → Desktop companion → Expressions`); and updated sidebar search keywords and the `"companion"` alias.
- **Stats Games chip status**: displays `Pinned`, `Idle`, `<N> FPS`, or `Running` with descriptive tooltips instead of `Off` when **Pin readout** is checked.

### Fixed

- **Task editing & active dock protection**: keeps the dock open while editing a task in **Today** or typing in an active dock input, and stops incoming WhatsApp, Email, Discord, and App notifications from switching tabs while the dock is already expanded.

## [0.5.10-beta] - 2026-11-29

### Fixed

- **Unified Kuro & Shiro head + ears outline**: replaced the separate squircle border, ear strokes, and ear-base cover-up patches with one continuous closed vector contour (`CatOutline`) so the head and ears share a seamless outline at every scale.
- **Desktop Companion clipping & click-through margin**: removed the 1%-alpha hit-test background around the companion so empty space passes clicks through to underlying windows, and scaled the transparent overflow margin with companion size (`Small` / `Medium` / `Large`) so cat ears, tail, glow, squish, and bounce are never cropped during animations.

## [0.5.9-beta] - 2026-11-29

### Added

- **Desktop Companion Mascot mode**: opt-in floating, draggable, always-on-top mascot buddy on the desktop (keeping Mochi in the dock capsule too), with toggleable themed speech bubbles for petting reactions, prayer arrival, reminders, power alerts, and birthday greetings, a right-click context menu (**Small** / **Medium** / **Large**, **Speech bubbles**, **Lock position**, **Reset position**, **Hide**), tray toggle, **Settings → Mascot** controls, multi-monitor clamping, and automatic hiding during games, fullscreen apps, workstation lock, or display sleep.

### Changed

- **Visual mascot gallery**: replaced the Mascot dropdown in **Settings → Mascot** with a clickable 3×2 mascot card grid (**Auto**, **Mochi**, **Matcha Mochi**, **Hojicha Mochi**, **Kuro**, **Shiro**) with live vector previews.
- **24-hour Weather hourly forecast**: formatted hourly forecast labels as `HH:mm` (`19:00`, `09:00`) in both the **Weather** card and the **Taskbar Weather** hover card to match MochiDock's 24-hour clock.
- **Compact CPU name in Stats → CPU**: shortened the CPU brand string under **DETAILS** (e.g., `Intel Core i9-13900KF`) with 2-line wrapping so it doesn't clip, while keeping the full raw string in tooltips and the Taskbar hover card.

## [0.5.8-beta] - 2026-11-29

### Added

- **Rich, fixed-size taskbar hover cards**: hovering any taskbar readout block now shows detailed, structured, live-updating telemetry at a fixed `280` DIP width (with a 1-second timer only while hovered): **Prayer Times** (live `HH:mm:ss` countdown, active Fard/Dhuha pill, full today's schedule, City/Hijri/Qibla), **CPU & GPU** (real CPU & GPU model names, load + User/Sys split, temps, clocks, VRAM, GPU power, uptime), **Memory & Disk** (`Used / Total GB`, available, pressure/commit/cache, disk read/write), **Network** (adapter, live + peak speeds, session totals, link/ping), **Weather** (city, today's High/Low & rain chance, next 4 hours forecast), and **Device Batteries** (status & connection type).
- **CPU model name in Stats > CPU**: reads the CPU brand string from the Windows Registry once on startup and displays it under **DETAILS** on the CPU stats page (mirroring **GPU > ADAPTER**) as well as on the taskbar hover card.
- **Wireless controller battery support**: added clean-room battery readers for **PlayStation DualShock 4 / DualSense / DualSense Edge** (USB & Bluetooth), **Nintendo Switch Pro / Switch-mode** controllers (`057E:2009`), **Xbox Wireless / Bluetooth / GameSir GIP** (`Windows.Gaming.Input`, explicitly filtering out synthetic wired Xbox 360 `045E:028E` placeholders), **XInput** wireless fallback, and generic HID gamepads.

### Fixed

- **Gaming FPS capsule weather**: kept weather visible in the gaming FPS capsule while Spotify, YouTube, or browser media is playing (`IsWeatherInGamingReadout`).

## [0.5.7-beta] - 2026-11-28

### Added

- **Task inline edit & snooze/reschedule**: edit any registered task's title, time, or date directly in the **Today** card (via the Edit button, double-click, or right-click), and snooze/reschedule open tasks (`+10m`, `+30m`, `+1h`, `+3h`, `Tomorrow`, `Next week`, `Remove due time`) via the inline Snooze button or right-click menu.
- **Visual Dhuha & active prayer period glow**: added the visual-only **Dhuha** period (`Sunrise + 15 min` to `Dhuhr − 10 min`) and unified live `"<Prayer> now · HH:mm–HH:mm (… left)"` status pill and glowing arc span across all 5 Fard prayers and Dhuha on the **Prayer** card.
- **All Windows apps notifications mode**: added **All Windows apps** (`WatchAllApps`) under **Settings > Notifications > Other apps** to forward all non-Discord/non-MochiDock Windows toast notifications, seeded **Recent apps** from existing Action Center toasts on startup, refreshed the picker live, and logged listener errors.

### Changed

- **Cleaner Today card**: removed duplicate `JP 祝日` / `ID Libur` toggles from the calendar header (keeping them in Settings) and removed the unused `+5m/+15m/+30m/+1h/No time` quick-add chip row to give the Agenda & Tasks list more vertical room.
- **Detailed AI remaining-quota display**: show up to 2 decimal places when providers report fractional remaining quotas (`<0.01%`, `0.35%`, `37.65%`) with exact hover tooltips, and draw an empty bar at true `0%`.

### Fixed

- **Selected-date task registration**: adding a task while viewing another calendar date now attaches clock times to that selected date and creates date-only all-day tasks (`TodoTaskItem.AllDay`) instead of defaulting to today.
- **CheckBox, RadioButton, and Prayer arc concentric dot centering**: fixed `ModernDarkCheckBox` and `ModernDarkRadioButton` (`8 × 8` inner dot on pixel-snapped `16 × 16` container) and disabled layout rounding on `PrayerCardView.ArcCanvas` so concentric dots stay centered across DPIs, and tied the ongoing Fard ring strictly to the active Fard period.

## [0.5.6-beta] - 2026-11-27

### Fixed

- **Prayer arrival mascot expression**: replaced the static crescent moon in the 60-second prayer arrival pill (`CapsulePrayerArrivalOverlay`) with the live mascot and status badge, and extended `MascotMood.Praying` from 20 seconds to 60 seconds so the peaceful praying expression is actually visible when prayer time arrives.
- **Task reminder acknowledgement & overdue `Angry` timing**: clicking an early `"Task: … in X min"` reminder now opens the **Today** tab without silencing the `"is due now"` / overdue reminders or Mochi's `Angry` mood (only clicking due-now/overdue notices or checking off the task acknowledges it), and Mochi now turns `Angry` 1 minute past due (`1–90 min`, matching Today's `Overdue` status) instead of waiting 10 minutes.

### Changed

- **Refreshed documentation & visual assets**: regenerated all four 38-mood mascot sheets, refreshed the live Visual Tour card screenshots, and updated `README.md` and `tools/verify/verify-mascot.ps1`.

## [0.5.5-beta] - 2026-11-26

### Added

- **Calendar activity mascot badges & right-click tagging**: added **Gym / Workout** (dumbbell), **Eating / Lunch** (utensils), and **Working** (briefcase) status badges (with live previews in **Settings > Mascot**), smart EN/JP/ID keyword + conferencing-link classification with overlap priority (`Meeting` > `Eating` > `Workout` > `Working`), and a right-click menu on timed schedules in the **Today** tab to override badges by event title or set a default for an entire calendar feed.
- **Working mode 45-minute Coffee micro-break**: during an active `Working` calendar schedule, Mochi suppresses bored sighs and 2-minute resting dozes and switches to a 5-minute `Coffee` break after 45 minutes of continuous active PC work (resetting after 3+ minutes away; real 10-minute away `Sleeping` and lock/screen-off sleep still work normally).

### Fixed

- **3D Charm & Speech Bubble badge centering**: disabled inner `<Viewbox>` layout rounding on `MascotControl.StatusBadge` and `MascotStatusBadge.BadgeRoot` so badge icons sit centered across compact, expanded, detail previews, and all DPI scales.
- **Update version button during download**: preserved `Content`/`IsEnabled`/`ToolTip` data bindings in `RefreshFeedback` so checking for updates no longer freezes the header chip on the old version string during downloads, and disabled the chip while checking/downloading/installing so clicking it can never accidentally abort a download (explicit **Cancel** stays on the Update banner and **Settings > Updates & Data**).
- **Calendar Meeting mood accuracy**: non-meeting timed events (such as errands or appointments) no longer trigger the Meeting headset/mic face unless they have a conferencing link, meeting keyword, or explicit user tag.
- **Prayer countdown sync (taskbar vs. compact dock)**: aligned taskbar `FormatPrayerRemaining` and `PrayerSchedule.CountdownText` to round whole minutes up like the compact dock reminder (`PrayerCountdownState.Minutes`), eliminating the 1-minute difference and refreshing immediately across the `<1m` boundary.

## [0.5.4-beta] - 2026-11-26

### Added

- **Multiple calendars (Work, Personal & more)**: link up to 10 named, colour-coded Google Calendar or `.ics` feeds together in DPAPI-encrypted `gcal.dat`, with per-feed offline caching, parallel refresh, colour dots on the Today month grid and agenda rows, and `Calendar · Title` reminder prefixes when 2 or more calendars are connected (auto-migrates existing single-link setups).
- **CPU temperature & unified Orange/Red thermal limits**: compact gaming / pinned FPS capsule now shows measured CPU temperature alongside GPU temperature, with separate CPU and GPU Orange/Red thresholds in **Settings > Hardware & Power** that also drive hardware alerts, Mochi's hot face, and taskbar warnings (one-time migration for legacy customized temperature alert limits).
- **Optional cat mouth toggle**: toggle the `:3` mouth on Kuro and Shiro in **Settings > Mascot** (`ShowCatMouth`).

### Changed

- **Reorganized Hardware & Power settings**: consolidated into four sections (**Alerts & temperatures**, **Sensors & history**, **Wireless devices**, **Power use**), keeping CPU/GPU temperature colour sliders enabled even when popup alerts are off.
- **Tighter gaming capsule weather spacing**: replaced the wide right-aligned weather slot in the compact gaming readout with a compact divider, icon, and left-aligned temperature.
- **Refreshed README & demo media**: reworked the GitHub landing page with framed feature GIF/PNG/MP4 demos (including gaming, power, Japanese lyrics, masked prayer, and FX rates) and collapsible mascot/theme galleries.

### Fixed

- **Notification mute suppression**: muted, snoozed, and quiet-hours notifications no longer re-enter the capsule/takeover queue after WhatsApp read receipts or message switches, and toggling mute immediately clears already-queued items while still keeping incoming messages stored in their tabs.
- **Stats > Games playtime clipping**: made the left column scrollable and moved **PLAYTIME** above **FPS** so Today, This week, and per-game playtime rows are not cropped.

## [0.5.3-beta] - 2026-11-26

### Changed

- **Shiro & Kuro cat silhouette**: raised and sharpened the cat ears, seamlessly blended the ear bases into the head, added a subtle cat nose, `:3` mouth, and cheek whiskers (following gaze and spin) for Shiro and Kuro, enriched Shiro's inner-ear pink, and added a soft cool-white ear/tail halo for Shiro on dark themes.

## [0.5.2-beta] - 2026-11-25

### Fixed

- **Idling compact update pop-up**: update notices now wait until the dock is collapsed/idle (never firing invisibly behind the open dock), stay on screen for 12 seconds with the notification pop sound (when sounds are enabled), hide the right-side weather/anchors while shown, dynamically size the pill to fit the full text without clipping, and start the update flow directly when tapped.
- **Resting `↑` update dot & expanded `UpdateBanner` layout**: measured the persistent `↑` update indicator alongside the weather badge so it no longer crowds the clock, and reserved height for `UpdateBanner` so short expanded cards are not clipped.
- **Update confirmation prompt**: owned the confirmation dialog to `MainWindow` and paused auto-collapse while it is open so it never hides behind the topmost dock; shortened periodic background update checks from 12 hours to 4 hours.

## [0.5.1-beta] - 2026-11-25

### Added

- **Themed taskbar hover card**: hovering a taskbar readout block now shows a rounded MochiDock-themed card matching the active theme and tray menu, with an icon header, live 1-second updates, warning badge, and click/right-click hint.
- **Block-aware taskbar widget menu**: right-clicking any taskbar block now adapts to that block with quick actions to open its card, move it between the Left and Right sides of the taskbar, open Taskbar settings, or hide that specific block.

### Changed

- **Reorganized Quick Settings**: pinned the top status/update header above the scroll area, moved **Focus & Alerts** (Snooze, Mutes, Sounds, Gaming DND, Reminders) above the fold, grouped **Privacy & Dock** and **Look & Mascot** (including a quick **Badge** style switcher), collapsed **Tabs** by default with a live enabled count, and added `More ›` links to full Settings sections.
- **Reorganized system tray menu**: grouped daily controls into **Quick Toggles ▸** (adding `Quiet while Gaming` and `Hide from Screen Capture`) and secondary items into **More ▸** (`Lyrics ▸`, alerts, settings files), with distinct theme-aware icons.

### Fixed

- Fixed taskbar hover cards spilling onto a stacked bottom second monitor or adjacent display by clamping placement strictly above a bottom taskbar (or below a top taskbar) inside that taskbar's own monitor bounds.

## [0.5.0-beta] - 2026-11-25

### Added

- **Update nudge**: while an update is available and not dismissed, the compact capsule shows a small static accent ↑ dot (tooltip "Update available") that steps aside for gaming, notifications, hardware notices and the audio waveform, and the expanded dock shows a banner with **Update**, **Release notes** and **Dismiss** (progress and **Cancel** while downloading). Dismiss is remembered per version (`DismissedUpdateVersion`, local-only); a newer release shows the dot and banner again, and the quick settings button, tray item and Settings > Updates & Data still show the update.
- **Notification selection indicator & reply hint**: email, WhatsApp, and Discord cards now highlight the actively selected item with a clear visual badge/ring and reply target cue when multiple notifications are queued.
- **Mascot status badge styles & live preview**: added selectable status badge styles (`3D Charm`, `Speech Bubble`, `3D Sticker`, and `Off`) positioned beside the mascot in the compact capsule and inside the mascot frame in the expanded dock, complete with a live multi-scale preview in Settings > Mascot.
- **Settings sidebar search**: instant filtering across all Settings pages, controls, and descriptions without losing cursor focus while typing.

### Changed

- **Reorganized Settings**: grouped pages into 5 Title Case categories (**Dock & Look**, **Mascot & Media**, **Integrations**, **System & Gaming**, and **Updates & Data**), gave **Mascot** its own dedicated page, moved `Date format` to **General** and **Taskbar** into **Dock & Look**, renamed modules/data sections to **Tabs & Modules** and **Updates & Data**, and added collapsible cards with priority ordering in dense pages.

### Fixed

- The README no longer pins an old version in its beta note and reflects verified hardware testing across laptop NVIDIA GPU, desktop AMD GPU, and Intel iGPU configurations.
- Fixed a crash when opening the Taskbar settings page caused by a missing `DynamicResource IslandFocusVisual` reference inside `SettingsExpander`.

## [0.4.1-beta] - 2026-11-25

### Fixed

- **Taskbar weather icon day/night matching**: daytime Clear Sky now uses the cloud-sun icon (`⛅`) to match the Weather tab, and nighttime Clear Sky switches to a crescent moon (`🌙`) using Open-Meteo's `is_day` indicator.

## [0.4.0-beta] - 2026-11-24

### Added

- **Moon phase on Prayer card**: shows the current lunar phase visual, phase name and illumination percentage beside the Hijri date, calculated offline from the lunar cycle.
- **Taskbar readouts**: Settings > Taskbar puts small two-line blocks on the Windows taskbar, like Traffic Monitor, with a live Dark/Light preview bar: pick which monitor(s) show the readout (Primary, same as MochiDock, any display, or All displays), toggle individual items (CPU load/temp, GPU load/temp, memory, disk, upload, download, next prayer with scheduled time / remaining countdown and 10-minute highlight, weather temp in `°C`/wind with colour emoji or monochrome weather icon, wireless device batteries), assign each block to the **Left** edge or **Right** side (left of the tray or after the task buttons) and reorder blocks within each side, fine-tune Left/Right/Vertical pixel offsets, pick the font (defaults to the Windows taskbar font), size (Auto scales to fit the taskbar height, including enlarged Windhawk taskbars), bold text, block spacing, stable non-jittering column widths, device battery layout (`Auto` classic single-row for 1 device / stacked for 2+, `Side by side`, or `Always stacked`), next prayer display (`Time & remaining`, `Remaining only`, `Time only`), configurable approaching countdown window (switches even `Time only` to a highlighted `in Xm` before prayer) and ongoing current-prayer elapsed window (such as `Asr / +5m` after start), weather icon (`Colour emoji` or `Monochrome`), compact labels (`C/G/M/D`), network arrow style (`↑ ↓`, `▲ ▼`, or colour emoji `🔼 🔽`), speed units (`Bytes`/`Bits`), swapped upload/download lines, refresh interval (1–3 s), and optional label/value colours that keep contrast on light and dark taskbars. Kept per PC (importing settings never changes it; existing block toggles migrate automatically). Warnings turn red at your alert thresholds, a click opens the matching card, the right-click menu and per-block tooltips stay steady on hover without flashing on refresh, and a small-icons taskbar gets one line per block. The numbers come from a light sampler that runs only while a sampled item is on, pauses while locked, and falls back to Windows `GPU Engine` counters and hardware sensors on non-NVIDIA GPUs. The device-battery taskbar options moved from Hardware & power to the Taskbar section.
- **Short names for WhatsApp accounts**: Settings > WhatsApp > Account names gives each linked account a short name (for example JP or ID), shown after the sender instead of the long account name when several accounts are linked.

### Changed

- **Colour emoji in the capsule**: emoji in a WhatsApp, email or app notification are shown in colour in the compact capsule too, the same pictures as on the cards, instead of plain one-colour symbols.

### Fixed

- **Live memory readout**: memory usage now reads live from Windows instead of the last garbage collection.
- **Taskbar prayer countdown stability**: stopped the taskbar prayer block from flashing or flipping between `Fajr xx:xx` and `in xxh xxm` on 1-second ticks after Isha.

## [0.3.1-beta] - 2026-11-24

### Changed

- **Bigger icons on Kuro and Shiro**: their status icons (new message, sleep, battery, gaming, meeting and the rest) are drawn bigger beside the head, without the small circle that was too small to read, and music shows a violet note that drifts up instead.

### Fixed

- **The open dock no longer closes right after dismissing a notification**: when a dismissed notification (or Clear all) made the dock shorter, the still cursor ended up outside it and the dock closed at once. It now stays open until you move the mouse away, or for a few seconds.

## [0.3.0-beta] - 2026-11-23

### Added

- **Mascot picker and Shiro**: Settings > Appearance & Dock > Mascot chooses who is drawn: Auto (the theme's own: Mochi on Default, Hojicha Mochi on Hojicha, Matcha Mochi on Matcha, Kuro on Kuro Night), Mochi (grey), Matcha Mochi, Hojicha Mochi, Kuro or **Shiro**, a new white cat with dark eyes, pink cheeks and inner ears and an ice-blue spark on his tail. Any mascot works with any theme; switching spins the mascot into the new one inside the whirlwind, and the choice is also in the dock's quick settings, under Theme. On the light Matcha theme the light mascots get a darker, thicker outline so they stay visible. The fourth theme is called **Kuro Night**; a setting saved by an earlier build still loads. The tail now sways now and then and flicks when a cat is petted. No cat ever turns yellow: on Electric, Victory and the other yellow faces Shiro stays white with the colour in his outline.
- **Matching headsets**: the music, gaming and meeting headset now matches the mascot (graphite and silver for grey Mochi, roast brown and caramel for Hojicha Mochi, deep matcha and foam for Matcha Mochi; charcoal and yellow for Kuro; white and ice blue for Shiro) instead of bright blue or red. The cats wear the band behind their ears; gaming faces show small red lights on the cups and a meeting a microphone.
- **Kuro Night theme**: a fourth theme, a storm-night dark (deep indigo, not pure black) with an electric-yellow accent, next to Default, Hojicha and Matcha in Settings > Appearance & Dock. In it Mochi becomes **Kuro**, a black electric cat: the same round body with cat ears, a tapered tail behind him with a small spark at its tip that sways now and then and flicks when he is petted, yellow eyes and a soft glow instead of the shadow. Every face keeps the charcoal body; its own colour (red when angry, orange when hot, blue when freezing) shows in the rim and the glow, and the neutral faces glow electric yellow. The electric face glows brighter, petting him crackles, and his spin whirlwind is electric yellow.

### Changed

- **Mascot faces read at capsule size**: one status badge on the corner instead of small props above the head, and faces that looked alike have their own eyes. A new message and a notice show a red "!" badge (it pops in once) and wide eyes; sleeping, up late, coffee, the prayer bell, the break pause, victory, an overdue task, a low battery, money up and down, the weather faces, studying and all tasks done each have their own badge; thinking glances aside, waking, bored, up late and studying have half-lidded eyes, and surprised has round ones. Kuro and Shiro wear no headset any more: music, gaming and meetings are a note, a controller and a mic badge between their ears, Shiro on Matcha has one even outline on body, ears and tail, and Hot no longer has side puffs.

### Fixed

- **Volume after changing the audio output**: scrolling on the capsule or the volume bar sometimes stopped working right after switching the output (speakers, a Bluetooth headset). The audio endpoint is now rebuilt off Windows' notification thread without holding a lock during the audio calls, a dead endpoint is rebuilt and the call retried once, and a failed read no longer shows an invented 50.

## [0.2.2-beta] - 2026-11-23

### Fixed

- **Outlook**: new mail from classic Outlook was not picked up in 0.2.0-beta and 0.2.1-beta. In the installed app the Outlook helper started but never finished connecting (it was built for a different version of a library it shares with MochiDock), so it was restarted every minute. The installer build now checks the helper's connection before it packages it.
- **Outlook helper on PCs without Outlook**: when classic Outlook is not installed, MochiDock no longer starts the helper at all; it looks again every 10 minutes.
- **Welcome banner**: **Got it** always hides the banner, also after settings were imported while it was showing.

## [0.2.1-beta] - 2026-11-23

### Fixed

- **Welcome banner**: the first-run welcome banner no longer cuts off the bottom of the open card. After importing or reloading settings the banner could stay on screen while the dock sized itself as if it were gone; the dock now leaves room for the banner that is actually shown and re-sizes when it appears, disappears or rewraps.

## [0.2.0-beta] - 2026-11-23

### Added

- **Power chart**: the Battery page's top row is now one full-width **This PC** panel. A chart starts at 0 W under a round scale (for example 200 W), fills in from the right and, on a desktop, stacks the power into CPU, GPU and the rest of the PC, so a game spike shows as GPU; a laptop on battery shows its measured draw as one area. A dashed line marks the average and a dot the latest peak, with the latest watts, average, peak and this session's energy beside it.
- **WhatsApp engine in Settings**: Settings > WhatsApp has a **Local engine** row that shows whether the engine is bundled, downloaded (with its version) or missing, with **Download** (with progress) and **Remove** for the downloaded copy while it is not running. It shows in Remote server mode too, where the engine is not used. Your WhatsApp login is kept.
- **First-run welcome**: a short onboarding cue on first start, and a **Change city** link on the Weather card.
- **Keyboard and screen readers**: **Escape** closes the dock and menus, every control shows a focus outline, and controls across the dock and Settings have accessible names.

### Changed

- **Smaller download and install**: the WhatsApp (GOWA) engine is no longer bundled. It downloads (about 13 MB, checked against a pinned SHA-256) when you turn on WhatsApp in Local mode, and also at startup when Local WhatsApp is on but the engine is missing (a clean reinstall or settings moved to a new PC). Remote mode never downloads it. Together with dropping Windows Forms, a duplicate .NET runtime under OutlookHelper and unused language files, the installer is much smaller. Upgrades keep the engine the old version installed.
- **Stats charts**: the live charts fill in from the right while their history builds, instead of starting as a flat line across the chart, and they keep recording while the Stats card is closed (whenever hardware alerts are on, the readout is pinned or a game runs), so they are already filled when you open it.
- **Games page**: Playtime moved to the left column as separate **Today** and **This week** rows, and the right column fits without a scrollbar.
- **Tray menu**: grouped by purpose: the update (only while one is available), then Show Dock, Music, Stats and WhatsApp Dashboard; Pin Dock Open, Pin Stats to Pill and Snooze; Monitor, Display Resolution and Reset Dock Position; Settings…, Preferences and Settings & Data; Exit. Pins show a checkmark, Snooze shows when an active snooze ends, Start with Windows is in Preferences, and device-battery refresh lives in the battery widget's menu and on the Battery page.
- **Faster and lighter**: dock cards load the first time you open them, hardware stats are read off the UI thread, and idle animations (equalizer, marquee, Mochi's eyes, clock) no longer redraw when nothing changes. The system volume is followed through Core Audio callbacks instead of polling.
- **Matcha theme**: the Stats and Prayer cards follow the theme colours instead of fixed dark-mode colours.
- **Clipboard and Media**: clipboard items show when they are pinned or copied; the Media card shows the active audio output, keeps seek errors from overlapping and offers **Retry lyrics** only when lyrics failed.

### Fixed

- **Import settings**: a successful import is now a normal note instead of red error text. As before, passwords and the WhatsApp server login are not part of an export and have to be entered again on the new PC.
- **Crash when switching tabs**: the dock could close a few seconds after start when you switched tabs, because chart data read in the background was handed to the Stats card.
- **Settings recovery**: a corrupt `settings.json` is restored from its backup again instead of being reset to defaults at startup.
- **Saved mail passwords**: a failed read could wipe every saved IMAP app password; credential files are now written atomically.
- **Email**: IMAP no longer re-announces the whole inbox after a reconnect or stalls 30 s when disconnecting, and Outlook no longer drops new mail past 30 unread.
- **Fullscreen and dragging**: the dock no longer hides on an empty desktop or steals focus when it comes back, and dragging the compact pill no longer jitters.
- **Prayer**: the old "Adzan" option, which could silently mute prayer alerts, is gone.
- **Remote Desktop and monitors**: disconnecting Remote Desktop or turning every display off no longer crashes the dock, and positioning is correct on monitors with different scaling.
- **Upgrades**: the installer stops OutlookHelper and the WhatsApp engine before replacing files.
- **Stability**: fixes across the audio device reader, media sessions, the update download, lyrics fetching, FPS capture, the hardware sensors, WhatsApp message handling, Phone Drop, global hotkeys, wireless battery reads and weather parsing.

## [0.1.5-beta] - 2026-11-22

### Added

- **FX rates**: pick the three currency pairs the card shows (25 currencies) in Settings, Tabs, FX rates, with a swap button per pair. The default stays USD/JPY, USD/IDR and JPY/IDR. Pairs Yahoo does not list (VND/IDR, AED/IDR, MXN/IDR...) are built from the two USD rates, chart included, and the daily fallback computes any pair as a cross rate.

### Fixed

- **Wireless batteries**: Arbiter Studio Akitsu mice (Akitsu, Akitsu 3950, Akitsu Medium) are now named as such instead of "LAMZU wireless mouse", and the cable and receiver show as one device.
- **Email**: **Open Mail** on the game-session and welcome-back summary opens the newest mail where it came from (Mailspring, the account's web inbox or Outlook), like the Email card's Open. It used to start a `mailto:` link, which made Mailspring and other mail apps open an empty new message.

## [0.1.4-beta] - 2026-11-21

### Added

- **LAMZU small dongle**: wireless batteries now read LAMZU mice on their small/default 2.4 GHz dongle (a generic "2.4G Wireless Receiver", 25A7:FA7C), with the charging state. The dongle does not say which model is paired, so the mouse shows as "Wireless mouse". Read on a LAMZU Maya; charging not yet seen on hardware.

### Fixed

- **Settings window**: each section keeps its own scroll position when you switch between sections.

## [0.1.3-beta] - 2026-11-21

### Added

- **Updates in quick settings**: a version button in the top-right of the dock's settings card, next to Reconnect. Click it to check for updates; when a new version is waiting it turns accent and reads "Update to x", and it shows the download progress (click to cancel). When the automatic check finds a new version, a capsule notice says so once; tap it to open the quick settings.
- **Mail passwords**: removing a mail account now reminds you that its app password still works until you revoke it, with a button to the provider's app password page. Uninstalling always deletes saved passwords and secrets (mail app passwords, the WhatsApp server login, the calendar link), even when you keep your settings.

### Fixed

- **Gmail link**: opening a Gmail notice in the browser no longer ends on Gmail's "Temporary Error (404)" page; the account is now passed in a form Gmail reads.
- **Email settings**: a connected mail account now lines up with the rows below it (the address no longer floats in the middle of the row).

## [0.1.2-beta] - 2026-11-21

### Added

- GitHub Actions: every push and pull request is built and tested, and a version tag builds the installer and drafts the release on GitHub.
- **Apps card**: Windows notifications from the apps you choose (LINE, Telegram, Slack, Teams...) in Settings > Notifications > Other apps, with the app's own icon, a recent list and **Open**. Mutes, quiet hours, snooze, the gaming queue and the missed-while-away summary apply as for Discord. When Windows denies notification access, the settings page now says so.
- **Rain soon**: a short capsule notice when rain, snow or a thunderstorm is expected within the hour (Open-Meteo 15-minute forecast); tap it to open Weather. Settings > Location & Prayer > Rain soon.
- **Stats 24-hour history**: the CPU, GPU and Memory charts switch between the live 2 minutes and the last 24 hours (load, measured temperature and the day's peak; the line breaks where the PC slept). A light reading every 15 seconds, one point a minute, kept on this PC in `StatsHistory.json`; paused while locked or the screen is off; off or cleared in Settings > Hardware & power > History.
- **Sustained-heat alert**: a capsule notice once a measured CPU or GPU temperature has stayed at 80 °C or more for 10 minutes (both adjustable); Mochi looks hot while it lasts, and tapping the notice opens that chart's 24-hour view.
- **Hojicha theme**: a third theme, a warm roasted-tea dark with a caramel accent, next to Default and Matcha in Settings > Appearance & Dock. Mochi wears a kinako-tan body and a caramel whirlwind on it.
- **Mochi's day**: new faces for being up late (a crescent moon), your birthday (a party hat; set it in Settings > Appearance & Dock), a calendar meeting (a headset with a microphone) and all of today's tasks done (a green tick, with a cheer when you tick off the last one). Hovering over Mochi gets a quick happy glance.

### Changed

- **Settings export** writes your settings and tasks to one file for another PC and leaves out the shared WhatsApp server's webhook token and this PC's own values (monitor, positions, ports, startup, power and device choices). Import keeps this PC's values, adds or updates tasks and keeps the others, and still accepts an older settings.json.
- The Stats per-core load is a grid like Task Manager's: many threads wrap into rows (32 threads as 2 x 16) instead of hair-thin bars. On a hybrid CPU the P-core threads and the E-cores always get rows of their own, the header says how many of each ("PER CORE · 8P + 16E"; the tooltip has the thread counts) and the grid takes the page's spare height.
- The Stats pages (CPU, GPU, Memory, Drives, Network) use their full height: each column ends at the bottom of the card instead of leaving an empty band. The process lists show the top 10 instead of 8, and Memory's details add Total, Committed and Cached.
- The email card shows **Mark Read** only when it really marks the email read: in Outlook, or on the server for a mail account with "Mark as read on the server" turned on. For Mailspring and read-only accounts it used to only remove the email from MochiDock, which **Dismiss** already does.

### Fixed

- The Weather card's hourly forecast was labelled in GMT (Open-Meteo's default) instead of your local time; the three-day forecast now follows the city's own days.
- Locking the PC did not reset the missed Discord count, so an old count could reappear in the next summary.

## [0.1.1-beta] - 2026-11-20

### Added

- **Coffee face**: Mochi sips a coffee as one of his resting faces.

### Fixed

- Mochi no longer falls asleep while you type: only the pointer on the dock used to count as activity. He now rests (idle thoughts, a coffee, a bored sigh, a short doze) while you work elsewhere, and sleeps after 10 minutes without keyboard or mouse input.
- The Stats per-core bars are all the same width at every display scale and interface size.
- The FX one-month chart uses hourly prices like the seven-day chart (it showed about 22 daily points) and refreshes every 30 minutes.
- Running the setup again no longer tries to install PawnIO when it is already installed (the option is hidden then).
- Over Remote Desktop, MochiDock thought the screen was off (Windows reports the PC's physical monitors as off) and paused FX updates, hardware readings and Mochi's faces for the whole session. A remote session now counts as an awake display.

### Documentation

- The mood sheets in the README are labelled grids of every face, the same on both themes, and the user guide explains what makes each one appear.

## [0.1.0-beta] - 2026-11-20

First public release.

### Added

- **Dock and capsule**: a dynamic-island overlay that stays compact and expands on hover, with PerMonitorV2 multi-monitor and high-DPI support, Default and Matcha themes, tray controls, an Advanced Settings window, an interface size setting and Mochi, an expressive mascot.
- **Media and lyrics**: Windows media session (GSMTC) controls, a seekable timeline, audio-device switch, synced lyrics from LRCLIB with an adjustable offset, and romanized readings for Japanese, Korean and Chinese. Original-script lyrics are preferred over romaji copies, and a line too long for the capsule scrolls once, timed to finish before the next line.
- **Notifications**: WhatsApp through a local or shared GOWA engine (several accounts, replies, chat muting), Email from Outlook Classic and Mailspring (spam filtering, verification-code copy that ignores links and IDs), and Discord toast notifications.
- **Stats and gaming**: CPU, GPU, memory, drives, network and top processes; a gaming mode with a bottom-edge click-through readout (FPS, 1% and 0.1% lows, frame-time chart, ping statistics), per-game profiles and session summaries.
- **Window-size shortcuts**: resize the window you are using to a set size and centre it (Ctrl+Alt+1-4 for 1920x1080, 2560x1440, 1080x1920 and 720x1280, Ctrl+Alt+F to swap width and height), editable in Settings > Gaming & Display. Off until turned on.
- **Mochi's card faces**: Mochi reacts to what you are looking at, and spins round in 3D (three fast turns in about 0.6 s, in an anime-style whirlwind of glowing brush strokes, in the theme's colours) whenever his face changes: Electric on the Stats Battery page (circling lightning), Money on FX Rates (coin eyes, sad when the rate fell), the current sky on Weather (sunny, rainy, snowy or cloudy) and Studying while a Pomodoro runs. Warnings, notifications, games and sleep still come first; the user guide lists every face and its trigger.
- **Date format**: Settings > Appearance & Dock chooses how dates are written in the header, the Today calendar, tasks, prayer times and power sessions: Automatic (the Windows region, the default), year first (`2026/11/19 木`), day first, month first or ISO.
- **Capsule clock and weather**: the resting capsule measures itself so the clock is never clipped; Settings > Appearance & Dock chooses "At the edges" (clock centred) or "Even spacing".
- **Prayer**: location-aware prayer times with a timeline, qibla bearing, a ten-minute pre-notification and a Tone or Silent chime. Off until turned on in Settings > Location & Prayer.
- **Weather**: current conditions, hourly and three-day forecast for a configured city.
- **Today and calendar**: month calendar, events from a Google Calendar iCal link, tasks with quick add, event and task reminders, and optional Japan and Indonesia holidays.
- **FX**: USD/JPY, USD/IDR and JPY/IDR rates with a trajectory chart, using keyless providers.
- **AI usage**: remaining usage for Claude, Codex, Antigravity, Cursor, Gemini and GitHub Copilot, with a low-usage alert. Plans and windows that a provider does not report are left blank instead of guessed.
- **Wireless device batteries**: mouse, keyboard and headset battery levels in the Stats Battery page and an optional taskbar readout.
- **Power chip**: on a desktop the Stats header's Power chip shows the PC's total power with a sparkline. It is sampled continuously with the other readings, so the chip and the Battery page's power history keep running while other tabs are open.
- **Also**: Pomodoro, File Shelf with approved phone drop, Clipboard history, Script teleprompter, Downloads (yt-dlp and ffmpeg) and a missed-while-away Summary.
- **Installer**: a self-contained Inno Setup installer (`scripts\build_installer.bat`) with optional Desktop shortcut and logon task.

### Changed

- **Email for everyone**: add Gmail, Yahoo, iCloud, Fastmail or any IMAP account in Settings > Email with an app password (checked once, then stored encrypted; read-only unless "Mark as read on the server" is turned on). Outlook Classic and Mailspring keep working.
- **Opt-in WhatsApp**: the GOWA engine no longer starts by default; turn on "Enable WhatsApp" in Settings > WhatsApp. Existing installs that already linked a device or use a remote server keep it on.
- **Compact defaults**: new installs show Media, Stats and Weather; prayer times, holidays, window-size shortcuts and the other tabs are switched on in Settings.
- The installer's "Launch MochiDock" option now elevates correctly.
- **Optional PawnIO driver**: Settings > Hardware & power > CPU sensors shows whether it is installed and links to it; the setup has an unchecked task that installs it through winget (never bundled, never required).
- **Power total without a driver**: the Battery page's PC power estimate now reads CPU power from Windows' Energy Meter counters when the PawnIO driver is not installed, instead of showing "-".
- **Updates**: MochiDock looks for a newer GitHub release at startup and every 12 hours (can be turned off). **Update now** (Settings > Data & diagnostics, or the tray) downloads the release's setup, checks it against GitHub's SHA-256 checksum, installs it silently and restarts MochiDock; nothing happens without your click, and a copy not installed with the setup links to the release page instead.

### Fixed

- Network and disk rates of 1 MB/s and more were shown wrong (5 MB/s read "51 MB/s").
- Keyboard focus rings were cut off in Settings and did not fit checkboxes, toggles and radio buttons.
- After a theme switch, the AI usage, Prayer, FX, Today and Battery views kept the previous theme's colours until their data refreshed; they now redraw right away.
- The AI usage card is only as tall as its list of tools.
- Settings safety: running the developer tests could overwrite the settings file with defaults. The tests now use a scratch folder, WhatsApp setup never saves settings on its own, and MochiDock keeps a daily copy of the last three days' settings (`settings.backup-yyyyMMdd.json`).

### Known limitations

- This is a beta. Many features are implemented and unit-tested but have not been verified in a running app on real hardware or services.
- Administrator rights are required (the app manifest asks for them) because FPS capture uses ETW.
- The installer and binaries are unsigned, so Windows SmartScreen warns on first run. The installer has not been tested on a clean machine.
- The Discord toast listener is unverified for unpackaged installs; Windows may deny notification access.
- Mailspring "mark as read" is a no-op, because its database is opened read only.
- Phone drop and the shared GOWA server use plain HTTP on the local network, which is not encrypted.
- The CPU temperature is an estimate unless the optional PawnIO driver is installed.
- The one-click update has not yet been run against a real newer release: the download and checksum checks are tested, the silent install and restart are not.
