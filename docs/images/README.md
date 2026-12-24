# README images

- `mochi-icon.png`: 512 px render of the current Mochi, also the source of `MochiDock/icon.ico`. Regenerate both with `pwsh -NoProfile -STA -File tools/make-icon.ps1` after a Release build.
- `mochi-moods-*.png`: the labeled face grids from `tools/verify/verify-mascot.ps1` (`MochiDock/obj/mascot`), copied here: `moods-grid-default.png` / `moods-grid-matcha.png` as `mochi-moods-default.png` / `mochi-moods-matcha.png`, `moods-kuro.png` as `mochi-moods-kuro.png` and `moods-shiro.png` as `mochi-moods-shiro.png`.
- `mascots-on-themes.png`: every mascot (Mochi, Matcha Mochi, Hojicha Mochi, Kuro, Shiro, Pengu, Usagi, Shiba, Kuma) on every theme's ground (Default, Hojicha, Kuro Night, Penguin, Matcha), with the Idle, Music and Angry faces, from the same harness (`MochiDock/obj/mascot/mascots-on-themes.png`, copied here). Drawn by the real mascot control, not captured.
- `command-box.png`, `paste-box.png`, `today-tasks.png`, `email-card.png`, `phone-drop.png`, `privacy-screen.png`: drawn by the real views from made-up data in `MochiDock.AppTests/ReadmePictureTests.cs`, not captured. To redraw them, set `MOCHIDOCK_CAPTURE` to an existing empty folder, run `dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release --filter "FullyQualifiedName~ReadmePictureTests"` and copy `readme-<name>.png` here as `<name>.png` (`readme-email.png` as `email-card.png`). Other view tests save pictures there too, but some of those show this PC's network address, so do not publish them.
- `social-preview.png`: the 1280 x 640 card GitHub shows when the repository link is shared. Regenerate with `pwsh -NoProfile -STA -File tools/make-social-preview.ps1` after a Release build, then upload it by hand in the repository's Settings > General > Social preview (GitHub has no API for it).
- `live/<card>-<theme>.png` (and `live/<card>-<theme>-<mascot>.png`): captures of the running dock in any theme (Default, Hojicha, Kuro Night, Penguin, Matcha) and, optionally, with a chosen mascot. See below.
- `phone-page.png`: the real Phone Drop page in headless Chrome at 390 px wide, with made-up files and texts (waiting for approval, Get from PC, an empty list).
- `../media/mochidock-*.{webp,png,mp4}` contains the framed README demos. The inline WebP animations are made from the 30 fps MP4s at 15 or 20 fps, about 1100 px wide (990 for gaming, 1320 for Settings) and quality 55 to 62, with identical frames merged into one longer frame. Without that merging a nearly still card is several MB instead of about 50 KB, so keep each file below 1.5 MB. The privacy screen clip is not published, because it is nearly black and still; the drawn picture shows more. There are no GIFs. The desktop and gaming demos come from `promo-hyperframes/out/mochidock-promo.mp4`. The opening shows the recorded hover transition into Media. The compact Japanese lyrics footage comes from `promo-hyperframes/out/mochidock-v1-mixed-lyrics-both.mp4`. Mask Weather and Prayer location lines and Network IP/MAC fields before committing any capture.

## How the live captures are made

From an **elevated** PowerShell on the local console (not RDP, which gives wrong CPU/GPU readings), with MochiDock already running and "Exclude from screen capture" off in Settings:

1. `pwsh -NoProfile -STA -File tools/capture/backdrop.ps1` in a separate window: a borderless gradient window behind the dock so no other program shows. It closes itself after 30 minutes or on Esc.
2. `tools/capture/capture-stills.ps1 -Theme default|hojicha|kuro-night|penguin|matcha [-Mascot auto|mochi|matcha-mochi|hojicha-mochi|kuro|shiro|pengu|usagi|shiba|kuma] [-Apply]`: clicks each tab and saves a cropped PNG per card. Without `-Apply` the dock must already wear that theme; with `-Apply` (or a `-Mascot`) the script switches the theme and mascot in quick settings itself and puts the previous ones back at the end. For example `-Theme kuro-night -Mascot kuro -Apply` saves `live/<card>-kuro-night-kuro.png`. It uses UI Automation to find the tabs (opening **More tabs** when a tab overflows), and it blanks text matching the patterns in the script (account line, calendar title). It skips Settings and Clipboard because they show personal data.
3. `tools/capture/capture-clips.ps1 -Clip hover|tour|theme|mascot`: direct ffmpeg (`gdigrab`) fallback recorder for quick standalone GIF captures in `promo/clips` (switches theme/mascot in quick settings and restores them afterwards).

Before capturing: turn on the tabs the scripts visit (Media, Stats, Weather, Focus, Prayer, Today, Countdowns, Week, Room, AI usage, FX rates; they are found by automation name and via **More tabs** if overflowed, so other tabs may stay on; prayer times are off by default on new installs), and play a track whose cover art and lyrics you may publish (your own or royalty-free), so no commercial album art or lyrics end up in the README.

`tools/capture/capture-lib.ps1` holds the shared helpers (dock lookup, auto-crop, mouse movement, redaction, `Select-StatsChip`, and `Set-Theme` / `Set-Mascot` / `Get-Look` / `Restore-Look`, which select the theme radio buttons by AutomationId and the mascot from `MascotCombo`). Review every image for private data before committing, and put your settings back (theme, Focus tab, Stats module) when done.

The Visual Tour stills cover the public cards. The promo workflow below includes gaming and a sample notification.

## Record the README demos

One command checks the dock, records the clips and takes the card pictures in three looks. In an **Administrator PowerShell**, with MochiDock open and a song playing whose cover and lyrics you may publish:

```powershell
pwsh -NoProfile -STA -File tools/capture/record-readme.ps1 -CheckOnly
pwsh -NoProfile -STA -File tools/capture/record-readme.ps1
```

The first line only checks, and names every setting that is still missing. Leave the mouse and keyboard alone during the second. The results go to `promo/clips/readme`, which is not in git: look at every clip and picture for private data before anything is copied to `docs/`. Then `node promo-hyperframes/extract-media-v3.mjs promo/clips/readme/clips` writes the MP4, poster and WebP of each clip to `docs/media` (add an output folder and a list of names to do only some).

What the automatic clips (`tools/capture/capture-demos.ps1`) do to the running app, and undo:

| Clip | What it does |
| --- | --- |
| `promo-notifications` | Sends a sample Windows notice from Windows PowerShell, opens it and dismisses it. The Apps card must be empty and must watch that app. |
| `promo-today-task` | Goes to an empty day two months ahead, adds "Dentist 10:00" and deletes it. |
| `promo-pomodoro` | Starts the focus timer and "tea 1 min", then resets and removes them. |
| `promo-controls` | Clicks two brightness presets and puts every slider back. Monitor names are in the picture. |
| `promo-command-box` | Types three examples and closes the box without confirming one. |
| `promo-paste-box` | Copies twelve sample texts. Unpin your own pinned items first. They stay in the clipboard history and push out the oldest entries when it is full (30). The clip stops if one of your own texts would show. |
| `promo-privacy-screen` | Opens and closes the privacy screen. It needs no PIN, and notifications as counts only. |
| `promo-popup` | Opens the question before the network totals are reset, and presses Cancel. |
| `promo-settings` | Searches Settings for "ocr" and opens the result. |
| `promo-audio-switch` | Clicks the output chip until the first output is back. Not part of the one command, because it moves the sound: `capture-promo.ps1 -Only promo-audio-switch`. |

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
| Auto-hide | `-Only promo-auto-hide` | Keep the backdrop open and use Snooze. Select **Auto-hide**. The script moves the pointer to the top edge to reveal the dock, then moves away. Restore your visibility setting after the recording. |

The auto-hide take records 15 seconds; use `-ManualSeconds` to change that. Gaming uses `-GamingCountdown` and `-GamingSeconds` (20 and 12 seconds by default).

Review every take for clipping, notifications, account labels, calendar entries, process and device names, and publishable artwork and lyrics. Retake any affected clip before preparing the edit. The older Remotion edits can still use `npm run clips` and `npm run studio` from `promo/`.
