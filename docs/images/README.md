# README images

- `mochi-icon.png`: 512 px render of the current Mochi, also the source of `MochiDock/icon.ico`. Regenerate both with `pwsh -NoProfile -STA -File tools/make-icon.ps1` after a Release build.
- `mochi-moods-*.png`: the labeled face grids from `tools/verify/verify-mascot.ps1` (`MochiDock/obj/mascot`), copied here: `moods-grid-default.png` / `moods-grid-matcha.png` as `mochi-moods-default.png` / `mochi-moods-matcha.png`, `moods-kuro.png` as `mochi-moods-kuro.png` and `moods-shiro.png` as `mochi-moods-shiro.png`.
- `mascots-on-themes.png`: every mascot (Mochi, Matcha Mochi, Hojicha Mochi, Kuro, Shiro, Pengu, Usagi, Shiba, Kuma) on every theme's ground (Default, Hojicha, Kuro Night, Penguin, Matcha), with the Idle, Music and Angry faces, from the same harness (`MochiDock/obj/mascot/mascots-on-themes.png`, copied here). Drawn by the real mascot control, not captured.
- `command-box.png`, `paste-box.png`, `today-tasks.png`, `email-card.png`, `phone-drop.png`, `privacy-screen.png`: drawn by the real views from made-up data in `MochiDock.AppTests/ReadmePictureTests.cs`, not captured. To redraw them, set `MOCHIDOCK_CAPTURE` to an existing empty folder, run `dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release --filter "FullyQualifiedName~ReadmePictureTests"` and copy `readme-<name>.png` here as `<name>.png` (`readme-email.png` as `email-card.png`). Other view tests save pictures there too, but some of those show this PC's network address, so do not publish them.
- `social-preview.png`: the 1280 x 640 card GitHub shows when the repository link is shared. Regenerate with `pwsh -NoProfile -STA -File tools/make-social-preview.ps1` after a Release build, then upload it by hand in the repository's Settings > General > Social preview (GitHub has no API for it).
- `live/<card>-<theme>.png` (and `live/<card>-<theme>-<mascot>.png`): captures of the running dock in any theme (Default, Hojicha, Kuro Night, Penguin, Matcha) and, optionally, with a chosen mascot. See below.
- `../media/mochidock-*.{webp,png,mp4}` contains the framed README demos. The inline WebP animations are made from the 30 fps MP4s at 15 or 20 fps, about 1100 px wide (990 for gaming, 1320 for Settings) and quality 55 to 62, with identical frames merged into one longer frame. Without that merging a nearly still card is several MB instead of about 50 KB, so keep each file below 1.5 MB. `mochidock-notifications.*` and `mochidock-popup.*` were recorded by mistake with the quick settings card open: they have no WebP and must be retaken before use. The desktop and gaming demos come from `promo-hyperframes/out/mochidock-promo.mp4`. The opening shows the recorded hover transition into Media. The compact Japanese lyrics footage comes from `promo-hyperframes/out/mochidock-v1-mixed-lyrics-both.mp4`. Mask Weather and Prayer location lines and Network IP/MAC fields before committing any capture.

## How the live captures are made

From an **elevated** PowerShell on the local console (not RDP, which gives wrong CPU/GPU readings), with MochiDock already running and "Exclude from screen capture" off in Settings:

1. `pwsh -NoProfile -STA -File tools/capture/backdrop.ps1` in a separate window: a borderless gradient window behind the dock so no other program shows. It closes itself after 30 minutes or on Esc.
2. `tools/capture/capture-stills.ps1 -Theme default|hojicha|kuro-night|penguin|matcha [-Mascot auto|mochi|matcha-mochi|hojicha-mochi|kuro|shiro|pengu|usagi|shiba|kuma] [-Apply]`: clicks each tab and saves a cropped PNG per card. Without `-Apply` the dock must already wear that theme; with `-Apply` (or a `-Mascot`) the script switches the theme and mascot in quick settings itself and puts the previous ones back at the end. For example `-Theme kuro-night -Mascot kuro -Apply` saves `live/<card>-kuro-night-kuro.png`. It uses UI Automation to find the tabs (opening **More tabs** when a tab overflows), and it blanks text matching the patterns in the script (account line, calendar title). It skips Settings and Clipboard because they show personal data.
3. `tools/capture/capture-clips.ps1 -Clip hover|tour|theme|mascot`: direct ffmpeg (`gdigrab`) fallback recorder for quick standalone GIF captures in `docs/media` (switches theme/mascot in quick settings and restores them afterwards).

Before capturing: turn on the tabs the scripts visit (Media, Stats, Weather, Focus, Prayer, Today, Countdowns, Week, Room, AI usage, FX rates; they are found by automation name and via **More tabs** if overflowed, so other tabs may stay on; prayer times are off by default on new installs), and play a track whose cover art and lyrics you may publish (your own or royalty-free), so no commercial album art or lyrics end up in the README.

`tools/capture/capture-lib.ps1` holds the shared helpers (dock lookup, auto-crop, mouse movement, redaction, `Select-StatsChip`, and `Set-Theme` / `Set-Mascot` / `Get-Look` / `Restore-Look`, which select the theme radio buttons by AutomationId and the mascot from `MascotCombo`). Review every image for private data before committing, and put your settings back (theme, Focus tab, Stats module) when done.

The Visual Tour stills cover the public cards. The promo workflow below includes gaming and a sample notification.

## Still to film

Each clip is 5 to 10 seconds in the Default theme on the backdrop, with Snooze on for the clips that are not about notifications. Use made-up names, texts and events.

| Clip | What to show |
| --- | --- |
| `notifications` | A sample message arrives: the small notice appears, you hover, the card opens, you dismiss it. (`-Only promo-notifications`) |
| `popup` | A themed confirmation below the dock: with the fasting tracker on, rebuild the automatic plan in Prayer > Fasting, then Cancel. |
| `audio-switch` | Click the output chip and see the device name change. The current clip only shows the chip. |
| `focus` | Start the timer and a "tea 1 min" quick timer. The current clip is a still timer. |
| `today` | Type "Dentist tomorrow 10:00", read the line under the box, add it, open the 7-day list. The current clip shows an empty day. |
| `command-box` | In a browser press Ctrl+Alt+T, type "5000 yen", then "tea 4 min" and Enter. |
| `paste-box` | In Notepad press Ctrl+Alt+V, then 2. Fill the history with sample texts first. |
| `controls` | Click the Day and Night presets. Hide monitor names you do not want to show. |
| `privacy-screen` | Ctrl+Alt+L with music playing, wait for a lyric line to change, Esc. Set notifications to counts only. |
| `settings` | Type "ocr" in the search and open the page. The current clip barely moves and shows an older version. |

## Promo video (Shorts / Reels)

The [HyperFrames workflow](../../promo-hyperframes/README.md) makes the current 1080 × 1920, 30 fps promo with a version-free end card. Prerequisites are FFmpeg, FFprobe, and Node.js 22 or later. Recorded clips and renders are git-ignored.

### Desktop pass

Start MochiDock yourself. Set dock visibility to **Always**, turn off **Exclude from screen capture**, dismiss any update banner, and enable Media, Stats, Weather, Focus, Prayer, Today, Countdowns, Week, Room, AI usage, and FX rates. Play a track with cover art and synced lyrics you can publish. Start a Focus timer with enough time left to show the countdown if you want a running timer in the take. Choose a calendar day with no entries and no personal countdowns, or prepare sample data and use `-DemoCalendar`.

From the repository root, run a preflight check first, then run the capture in one elevated PowerShell (`capture-promo.ps1` starts and closes `backdrop.ps1` automatically, and defaults to `-Theme default -Mascot mochi`):

```powershell
pwsh -NoProfile -STA -File tools/capture/capture-promo.ps1 -Preflight
pwsh -NoProfile -STA -File tools/capture/capture-promo.ps1 -DemoCalendar
```

This records hover, expanded Media, compact lyrics, the mixer, all seven Stats views (including Games), the daily cards, Room, themes, and mascots in `promo/clips/`. Leave the mouse alone while the script runs. The recorder enables Snooze if needed, restores it and the prior appearance afterward, and masks location, network address and account fields in the relevant clips. It keeps media artwork visible.

Run `tools/capture/capture-promo.ps1 -ListClips` for the exact names. Use `-Only promo-media,promo-prayer` to retake individual desktop clips. The default region is 660 × 420 physical pixels at 100% dock size. Use `-Width 880 -Height 580` at 125%, or `-Width 990 -Height 630` at 150%. Use `-OutDir <folder>` for a clean take or when changing dock size or style. The recorder saves the effective scale in `promo-layout.json` so HyperFrames can crop it.

### Separate takes

Run each take from an elevated PowerShell with the same `-OutDir` as the desktop pass.

| Take | Option | Setup |
| --- | --- | --- |
| Taskbar readouts | `-Only promo-taskbar` | Close the backdrop and enable the readouts on the primary taskbar. The script records each visible MochiDock strip. |
| Gaming | `-Gaming` | Close the backdrop. Switch to a borderless game during the countdown and verify the FPS capsule is visible. |
| Sample notification | `-Only promo-notifications` | Keep the backdrop open. Clear Snooze and mute other notification sources so only your demo source can appear. Trigger a sample notice when recording starts and hover it. |
| Audio output switch | `-Only promo-audio-switch` | Keep the backdrop open and use Snooze to quiet unrelated popups. Set up two safe playback devices. Click the Media output chip after recording starts, then restore the original device. |
| Auto-hide | `-Only promo-auto-hide` | Keep the backdrop open and use Snooze. Select **Auto-hide**. The script moves the pointer to the top edge to reveal the dock, then moves away. Restore your visibility setting after the recording. |

The notification and audio takes default to a 12-second countdown and 15-second recording. Use `-ManualCountdown` and `-ManualSeconds` to adjust them. Gaming uses `-GamingCountdown` and `-GamingSeconds` (20 and 12 seconds by default).

Review every take for clipping, notifications, account labels, calendar entries, process and device names, and publishable artwork and lyrics. Retake any affected clip before preparing the edit. The older Remotion edits can still use `npm run clips` and `npm run studio` from `promo/`.
