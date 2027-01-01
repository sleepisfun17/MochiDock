| Desk scenes (Settings > Scenes, chips, shortcuts, command box) | Not runtime-verified | Starter scenes are off. Model, service (partial failures, replacing a running scene), launch lines and command box rules unit-tested; the chips and the Settings page rendered in `MochiDock.AppTests`; real audio devices, monitors, shortcuts and opening programs need the running app |
# MochiDock developer documentation

Short developer reference: layout, build commands, verification harnesses, feature status and the human runtime checklist. The detailed project guide is [`../AGENTS.md`](../AGENTS.md); user-facing information is in the [root README](../README.md) and the [user guide](USER_GUIDE.md). Implementation status is recorded separately from runtime verification: "not runtime-verified" means built and unit-tested, but never observed in the running app.

## Project layout

| Path | Contents |
| --- | --- |
| `MochiDock/` | WPF application (`net10.0-windows10.0.19041.0`): `Views/`, `ViewModels/`, `Services/`, `Models/`, `Controls/`, `Scripts/` (logon-task scripts copied next to the exe) |
| `MochiDock.Core/` | Pure logic with no WPF or I/O dependencies (policies, parsers, validation, Outlook COM reader) |
| `MochiDock.OutlookHelper/` | Non-elevated helper process that reads Outlook Classic over a named pipe |
| `MochiDock.Tests/` | xUnit regression tests |
| `MochiDock.AppTests/` | WPF tests on an STA thread: every card and settings section is built in Default and Matcha, and all themes define the same resources (App.xaml resources are loaded without starting `App`) |
| `GOWA/` | `readme.md` only; the pinned WhatsApp engine is downloaded on demand to `%LocalAppData%\MochiDock\GOWA\bin\` (never package session storage) |
| `installer/` | Inno Setup script (`MochiDock.iss`) and notes |
| `scripts/` | Portable publish and installer build scripts (`build_and_publish.bat`, `build_installer.bat`, `publish.ps1`) and `release-notes.ps1`; run from anywhere |
| `.github/workflows/` | `ci.yml` (build and unit tests on push and pull request), `docs.yml` (link and whitespace check for documentation) and `release.yml` (installer and release on a `v*` tag) |
| `tools/` | Render harnesses (`verify/verify-*.ps1`), icon/capture scripts, GOWA server and relay helpers |
| `docs/` | This file, [`ROADMAP.md`](ROADMAP.md) (open work, pending runtime checks, known limits), [`USER_GUIDE.md`](USER_GUIDE.md), README pictures (`images/`) and demos (`media/`) |
| [`promo-film/`](../promo-film/README.md) | The current promo videos: scenes drawn off-screen by `MochiDock.AppTests/PromoFilm.cs` with made-up data, so the app is never launched |
| `promo/`, `promo-hyperframes/` | Earlier promo video projects (not part of the app build; recorded clips and renders stay local) |
| `notes/` | Working notes |
| `MochiDock.sln`, `global.json` | Solution with the five projects; SDK pin used locally and by CI |

## Build, test and publish

Run from the repository root.

```powershell
dotnet build MochiDock/MochiDock.csproj -c Release
dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release
dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release
.\scripts\build_and_publish.bat      # portable build to Publish\ (elevates, never launches the app; /nopause for scripts)
.\scripts\build_installer.bat        # self-contained Publish-Installer\ then installer\Output\MochiDock-Setup-<version>.exe (Inno Setup 6)
```

- `dotnet build` and `dotnet test` also work on `MochiDock.sln` from the root. `global.json` pins the .NET SDK (10.0.4xx, latest patch); install that SDK if the build reports it missing.
- Package versions are set once in `Directory.Packages.props` and locked in each project's `packages.lock.json`; CI restores with `--locked-mode`. After adding or changing a package, change its version in `Directory.Packages.props` (a `PackageReference` in a csproj has no `Version`), run `dotnet restore MochiDock/MochiDock.csproj --force-evaluate`, `dotnet restore MochiDock.Tests/MochiDock.Tests.csproj --force-evaluate`, `dotnet restore MochiDock.AppTests/MochiDock.AppTests.csproj --force-evaluate` (the AppTests lock file lists the app's packages through its project reference) and `dotnet restore MochiDock.OutlookHelper/MochiDock.OutlookHelper.csproj --force-evaluate`, then commit the updated lock files. Dependabot (`.github/dependabot.yml`) opens weekly update pull requests for NuGet packages and the pinned GitHub Actions. Dependabot leaves the AppTests lock file stale, so `.github/workflows/dependabot-lockfiles.yml` regenerates the lock files on its pull requests, pushes them to the pull request branch and starts CI on that commit with `workflow_dispatch`; Dependabot no longer rebases a pull request after that commit, so use `@dependabot recreate` if one falls behind `main`.
- The recommended .NET analyzers run on every build (`Directory.Build.props`). Locally their warnings stay warnings; on CI (`CI=true`) they fail the build. Rules with existing hits are lowered to suggestions in `.editorconfig`: fix a rule's hits, then delete its line.
- Coverage: `dotnet test MochiDock.Tests/MochiDock.Tests.csproj -c Release --collect:"XPlat Code Coverage" --results-directory MochiDock.Tests/TestResults`, then `pwsh -NoProfile -File scripts/coverage-summary.ps1 -ResultsDirectory MochiDock.Tests/TestResults`. Only `MochiDock.Core` is measured (app files compiled into the test project are excluded); CI fails below 85 % of its lines.
- `Publish\` needs the .NET 10 Windows Desktop Runtime and must be kept together as a folder. The installer payload is self-contained. The Outlook helper is in `Publish\OutlookHelper\`, and in the app folder in the installer layout; a helper `.exe` without its `.dll` is never valid.
- Publish logs are under `MochiDock/obj/publish-logs/`. See `installer/README.md` for installer details.
- Do not launch `MochiDock.exe` from automated tools: it needs Administrator and holds a global single-instance mutex.

## Render harnesses

The scripts in `tools/verify/` render real controls and check layout, fonts, contrast and DPI (100/125/150/200%) without launching the app, reading settings or contacting services. Run them **after** the Release build finishes and **one at a time**: loaded assemblies lock the build output. They load the .NET 10 app DLL into PowerShell, so use a `pwsh` that runs on .NET 10 or later (check with `[Runtime.InteropServices.RuntimeInformation]::FrameworkDescription`).

```powershell
pwsh -NoProfile -STA -File tools/verify/verify-typography.ps1
```

| Harness | Checks |
| --- | --- |
| `verify-typography.ps1` | Shared styles, bundled fonts, header, Hardware, Prayer, Media, FX, slider templates |
| `verify-card-design.ps1` | Every card layout, tray rows, glyph faces, DPI manifest (also runs `verify-header-animation.ps1`) |
| `verify-navigation.ps1` | Tab order and deliberate card/Stats selection retention |
| `verify-island-chrome.ps1` | Capsule and expanded body chrome in both themes and docking modes |
| `verify-compact-typography.ps1` | Compact capsule modes, digit centering, role transitions and meeting reminder Join at its production width |
| `verify-agents-capsule.ps1` | Running AI agents inside the capsule: logos and status words touch nothing, the clock keeps its width while the capsule grows, a lyric, song title and the focus timer stay centered, and another word does not resize it |
| `verify-clock-weather-balance.ps1` | Resting clock + weather capsule: clock centered, equal gaps to Mochi and weather, no clipping |
| `verify-prayer-capsule.ps1` | Prayer reminder capsule widths, gaps and state handling |
| `verify-power-chart.ps1` | Battery page power panel: desktop stacked chart, laptop single area and empty state in both themes at four scales (right-anchored fill, no clipping or overlap) |
| `verify-games-readout.ps1` | Gaming readout contrast, layout (no overlapping text, no scrolling column) and view-model getters |
| `verify-email-theme.ps1` | Email card controls across theme switches |
| `verify-apps-card.ps1` | Apps card (other apps' notifications) in both themes at four scales, with and without app logos |
| `verify-header-animation.ps1` | Header selection pill animation and the former NaN crash |
| `verify-theme-contrast.ps1`, `verify-color-icons.ps1` | Palette contrast and colored icon resources |
| `verify-theme-redraw.ps1` | Code-drawn views repaint after a theme switch (visible now, hidden when shown) |
| `verify-core-bars.ps1` | Stats per-core grid: every thread a cell, equal whole-pixel cells for 8, 32, 64 and a 6P+8E CPU (P and E in rows of their own) under interface zooms from 100 to 200 % |
| `verify-interface-scale.ps1`, `verify-text-hint.ps1` | Interface zoom and text box hint alignment |
| `verify-mascot.ps1` | Renders every Mochi mood (output in `MochiDock/obj/mascot`) |
| `verify-taskbar-readout.ps1` | Taskbar readout blocks at 100/125/150/200% on light and dark taskbars (40, 48, 64 px Windhawk, and one-line fallback): GPU line, item subsets, Left/Right zone split, custom block order, classic/triangle/color-emoji arrows, compact labels, bits/sec, block spacing, stable width, battery layouts (single/stacked/horizontal), bold/explicit fonts, custom colors, no clipping, hit rectangles, contrast, warnings (PNGs in `MochiDock/obj/taskbar-readout`) |
| `verify-device-battery.ps1`, `tools/gowa-relay/test-gowa-relay.ps1` | Wireless battery read probe; GOWA relay fan-out on loopback |
| `make-icon.ps1` | Icon regeneration |

Captures and reports are written under `MochiDock/obj/`. Capturing the README screenshots is described in [`images/README.md`](images/README.md).

## Feature status

| Feature | Status | Notes |
| --- | --- | --- |
| Dock, capsule, hover and navigation | Implemented | Mutually exclusive capsule content; manual card selection persists |
| Themes, typography, Advanced Settings window | Implemented | Default, Hojicha, Kuro Night, Matcha and Penguin; 23 sections in 6 groups (`Look`, `Alerts`, `Daily`, `PC`, `Privacy`, `System`) with a Home page and setting-level search; dedicated **Mascot** section with character picker (Auto, Mochi, Matcha Mochi, Hojicha Mochi, Kuro the black cat, Shiro the white cat, Pengu, Usagi, Shiba, Kuma) and optional Desktop Companion, 4 corner status badge styles (`3D charm`, `Speech bubble`, `3D sticker`, `Off`) and live multi-size preview; the headset matches each mascot; distinct eyes (wide, round, half-lidded, glancing); settings saved atomically; window not runtime-verified; Hojicha and Kuro Night render-verified only |
| Date format (Automatic, year/day/month first, ISO) | Implemented | `DateDisplay` unit-tested across regions; header, Today, tasks, prayer, power and FX dates follow it |
| Interface size (80-200%) | Not runtime-verified | `InterfaceScalePercent`; tooltips and drop-downs follow the zoom without a second scale |
| Games tab | Not runtime-verified | Opt-in, off by default; stats rules unit-tested, card render-verified |
| Controls tab (switches, volume, displays) | Not runtime-verified | Opt-in, off by default; Wi-Fi and Bluetooth through `Windows.Devices.Radios`, hotspot through the tethering API, mic mute and output volume through Core Audio, light/dark mode through the Personalize registry values, built-in brightness through WMI, external brightness and contrast through DDC/CI (`dxva2`, model names from `QueryDisplayConfig`), brightness presets; conversions, names and presets unit-tested, no render harness yet |
| Control Center (tray flyout, shortcut) | Partly runtime-checked | Opt-in, off by default; in use on the user's PC since 0.40.0. Keyboard use, menus with an outside click and the contrast of presets (0.40.6) are not runtime-verified |
| App volume list and volume locks | Not runtime-verified | Lock rules unit-tested; drag and refresh covered on real controls in `InteractionFixesTests` |
| Riot account switcher | Not runtime-verified | Opt-in, off by default; session-file policy unit-tested |
| AMD custom scaled resolutions | Partly runtime-checked | Adding a resolution worked on the user's PC; the refresh rate in the custom mode is unconfirmed |
| Full-screen video vs game detection, taskbar readout fitting | Not runtime-verified | `GameDetectionPolicy` and `TaskbarStyle` fitting unit-tested |
| OLED care (pixel shift, idle dim) | Not runtime-verified | Opt-in, off by default; covers the compact dock and the taskbar readout; `OledCarePolicy` unit-tested, taskbar frame render-tested |
| Startup (logon task) and publish/installer scripts | Implemented | Installer not run on a clean machine; unsigned |
| Media, GSMTC controls, seeking | Implemented | Art tile follows the art's shape (width rule unit-tested); real-player art and seek behavior not runtime-verified |
| Lyrics (LRCLIB, offset, romanization) | Implemented | Race guards and cache unit-tested; live latency unmeasured |
| WhatsApp (GOWA local and shared, multi-account) | Not runtime-verified | Read sync and relay tested on loopback only; own mute state not readable |
| Email (Outlook Classic, Mailspring) | Partial | Card actions are covered with a fake mail service. Outlook scanning needs a human check. A missing or failing Outlook helper is retried five times, then shown on the Health page (policy unit-tested, not runtime-verified). Mailspring is read only (Mark Read is hidden for its mail). |
| Email (IMAP, app password) | Not runtime-verified | Logic and reconnect covered by fake-session tests; never run against a real server |
| Discord toasts | Not runtime-verified | Exact toast removal is covered with a fake dock. Windows listener access and removal still need a live check. |
| Apps card (other apps' toasts) | Not runtime-verified | Filter unit-tested and card rendered; shares the Discord listener, so the same access caveat applies |
| Rain soon notice | Not runtime-verified | Policy unit-tested; the Open-Meteo 15-minute fields were checked against the live API |
| Stats 24-hour history and sustained-heat alert | Not runtime-verified | History, chart series and heat policy unit-tested; the 24 h chart is rendered by `verify-card-design.ps1` with synthetic lines; the light sampler's cost is unmeasured |
| Mochi day faces (meeting, birthday, eating, workout, working, all tasks done, up late) and hover glance | Not runtime-verified | Rules unit-tested; faces rendered by `verify-mascot.ps1` |
| Stats (CPU, GPU, memory, drives, network, processes) | Partial | CPU temperature is an estimate (real value needs PawnIO); some fallbacks remain. Network speed counts only the primary physical adapter (link-speed guard drops impossible samples, logged as Network warnings); Today / Month / Year / All time usage is kept in NetworkUsage.json (one row a day) and misses traffic while MochiDock is not running |
| Battery page and wireless device batteries | Not runtime-verified | One mouse verified on hardware; LAMZU small dongle (Areson 25A7:FA7C) read by a probe, not in the running app; Logitech HID++ untested |
| Gaming readout, profiles, summaries, ping | Not runtime-verified | Needs admin for ETW FPS; PUBG API and League local API untested in real games |
| Display resolution hotkey (default Ctrl+Alt+R) | Not runtime-verified | Conflicts with other programs are reported in Settings |
| Window-size shortcuts (Ctrl+Alt+1-4, flip Ctrl+Alt+F) | Not runtime-verified | Core rules unit-tested; Settings rows not rendered by a harness |
| Prayer (Aladhan, timeline, reminders, Tone/Silent) | Implemented | Audio and lock/resume checks are manual |
| Weather | Implemented | Open-Meteo; the UV index, air quality and wind fields were checked against the live API. Wind levels, the outlook sentence and the card in all five themes are tested without the app |
| Automatic quiet and "while you were away" summary | Not runtime-verified | `AutoQuietPolicy` and the missed tally unit-tested; meeting, focus and full-screen holds and the summary card need a human check |
| Meeting countdown in the capsule | Not runtime-verified | `MeetingCountdownPolicy` unit-tested. Clicking the countdown opens Today. |
| Join from a meeting reminder | Not runtime-verified | Join resolves the displayed occurrence's current conferencing link and disappears if the link becomes unavailable. The reminder's text opens Today. |
| Settings Health page and Copy diagnostics | Not runtime-verified | Row rules and report redaction unit-tested; the view is built by the app tests |
| Today, calendar (iCal), tasks, reminders | Not runtime-verified | Secret links are DPAPI-protected; Google feed lag is a known limit |
| Day log page in Today | Not runtime-verified | Off by default. Writing, changing, deleting, Undo, Markdown, a damaged file and linking (two pretend PCs and a file as the phone writes it) are tested; the page is rendered in tests in all five themes. The dock's size change, typing in the running dock and a real phone need the real app |
| World clock page in Today | Not runtime-verified | Off by default. Hours, date changes, the shared awake hours, the city list and search are unit-tested; the page, its switch and the settings list are rendered in tests in all five themes. Dragging and the dock's size change need the real app |
| FX rates | Implemented | Yahoo with keyless fallbacks (only for pairs Yahoo failed, never over a newer rate); "stale" means checks are failing, an old market rate shows its time; times are local, UTC in tooltips; indicative prices only |
| AI usage | Implemented | Parsers, row order and the saved Antigravity reading unit-tested; sign-in states and Antigravity "Last seen" (IDE closed, after a restart) need a human check |
| AI agent status and notices | Not runtime-verified | Log reading, status and texts unit-tested, and replayed over real Claude Code logs; Cursor's end of a run and Claude Code's permission requests need a human check |
| Agents in the capsule, session list and click to focus | Not runtime-verified | Labels, priority, dismissals, spacing and window matching unit-tested; the capsule states and the list drawn in both themes. The hover list, the animations, bringing real windows forward and the companion bubble need the running app |
| Two-line capsule notices | Not runtime-verified | Every kind drawn in both themes by the app tests |
| Header tabs with the "⋯" More menu | Not runtime-verified | `TabOverflowLayout` unit-tested; every tab checked reachable by `verify-typography.ps1` |
| Countdowns and habits, Week in review, Room and accessories | Not runtime-verified | Countdowns are the linked calendars' all-day events (60 days) plus holidays and the birthday, with duplicates of holidays dropped; no manual countdowns (old ones are kept in settings, not read); habits are chips under the list. Core rules unit-tested; accessories checked by `verify-mascot.ps1`; the cards rendered with fixture data by `verify-card-design.ps1` |
| My days (own days off, leave and work days, link between PCs) | Not runtime-verified | Rules, the code, the shared folder (two links on one folder), calendar colors, menu and settings page are tested; two real PCs with a sync tool are not |
| Linked tasks, habit ticks, fasting and prayer records (between PCs) | Not runtime-verified | Rules (parts, deletions, lost files, old ticks, habits with one name, one automatic qadha plan) and the view model's own sync with two pretend PCs on one folder are tested; the open Today card while changes arrive and two real PCs with a sync tool are not |
| Phone clipboard over the shared folder (opt-in) | Not runtime-verified | File rules and two devices on one folder are unit-tested; the phone side is a private app, and no text was sent between a real phone and a running MochiDock yet |
| Linked settings (chosen groups, between PCs) | Not runtime-verified | Rules (newest wins, joined habits, mixed versions, damaged files), two links on one folder and the settings page are tested; the live refresh in the running app and two real PCs with a sync tool are not |
| Holiday dates (Japan, Indonesia) | Not runtime-verified | `data/holidays.json`, built in and updated online weekly; file checks, updater and calendar colors are tested |
| Focus, Clipboard, Script, Downloads | Implemented | Downloads use `yt-dlp` (MochiDock's own copy is updated weekly; `ffmpeg` is required only for MP3 extraction); Clipboard collection is opt-in when its tab is enabled |
| Clipboard images and Copy text, quick timers, FX alerts, low disk space notice | Not runtime-verified | Rules unit-tested; reading an image, its row, the timers and the FX target rendered and tested in `MochiDock.AppTests`; the capsule notices need the running app |
| Currency converter, timer buttons, text from the screen, microphone shortcut and icon | Not runtime-verified | Rules unit-tested; the cards, the selection window and reading a small line of text rendered and tested in `MochiDock.AppTests`; the shortcuts, several displays with different scaling, and muting itself need the running app |
| Command box, paste from history, task reminder buttons, text over Phone Drop, habit reminder | Not runtime-verified | Rules, the calculator and the text requests unit-tested; both boxes, the buttons and the cards rendered in `MochiDock.AppTests`; the shortcuts, keyboard focus and pasting into another app need the running app |
| QR code for Phone Drop, units, dates and actions in the command box, color picker, task checklists, habit history | Not runtime-verified | Rules unit-tested; the QR encoder's output for versions 1 to 10 was read back by a separate decoder (jsQR) on 2026-12-23; the cards and the magnifier rendered in `MochiDock.AppTests`; scanning with a phone, the shortcut, displays with different scaling or HDR, and starting a game need the running app |
| Add as task, names for pinned texts, keep awake, music sleep timer, simpler Settings pages | Not runtime-verified | Rules unit-tested; the buttons, links, tiles and changed Settings pages rendered in `MochiDock.AppTests`; the box opening from the dock, keeping the PC awake and pausing players need the running app |
| Privacy screen on large displays, PIN wait, one size setting for every part | Partly runtime-checked | The size and the look were seen on the user's PC in 0.27.0; the 0.27.1 sizes, the moving parts and the PIN wait need the running app. Layout, sizes and the PIN rule unit-tested; ten display shapes rendered in `MochiDock.AppTests` |
| Privacy screen: other displays dimmed or off | Not runtime-verified | Rules, saving and the order of jobs unit-tested with a made-up monitor, the Settings row rendered in `MochiDock.AppTests`; what a real monitor does needs the running app |
| Export and import of settings and tasks | Not runtime-verified | What is exported, what stays on one PC and what never leaves it are unit-tested (a new setting must be exported or listed); applying an imported file without a restart needs the running app |
| Update check and one-click update (GitHub Releases) | Not runtime-verified | Feed, asset checks, download and SHA-256 verification unit-tested with fakes; the silent install and restart need a real newer release to verify; the repo must be public for the live check |
| Phone drop (File Shelf) | Implemented | Both directions. Loopback tests, and the page in headless Chrome (send, reject, cancel, download, theme change, ended link) on 2026-12-24; real phone and firewall checks are manual |
| Local dashboard pipe (`\\.\pipe\MochiDock.Dashboard`, for WigiDash and similar) | Not runtime-verified | Opt-in (Settings > Updates & Data, off by default). Sends media, system, status, weather, FX (with an on-request chart), prayer, today's events, AI usage and Pomodoro. Reported in daily use by the maintainer, but the roadmap check below has not been run in full. Protocol, pipe server (snapshot, commands, reconnect, over-long lines, stop), FX chart requests and downsampling unit-tested over real pipes; `tools/dashboard/Test-DashboardPipe.ps1` checked against a test server only, not the running app or a real WigiDash widget. See [roadmap check 13](ROADMAP.md#waiting-for-a-person-runtime-checks) |
| Taskbar readouts (CPU/GPU, memory/disk, network, prayer, weather, device batteries) | Implemented | Multi-monitor display picker (`Primary`, `FollowDock`, specific display, `All`), per-block Left/Right taskbar zones, per-item toggles, custom block order, placement (`LeftOfTray`/`AfterTaskButtons` + per-side & vertical offsets), Windows taskbar font + auto/explicit size + bold + block spacing + stable width + device battery layout (`Auto`/`Horizontal`/`Stacked`) + adaptive colors, compact labels, network units (`Bytes`/`Bits`, also used by the Stats card's network speeds), arrow styles (incl. color emoji), 1/2/3 s refresh, live settings preview, PDH `GPU Engine` + sensor GPU fallback; core rules unit-tested; render-verified at four scales incl. 64 px Windhawk; GPU readouts checked on an NVIDIA laptop GPU, AMD desktop GPU and Intel iGPU (no GPU temp sensor exposed on Intel iGPU); live multi-monitor/Left+Right placement, Windhawk-tall taskbar, Explorer restart and sampler cost are manual checks |
| Mochi expressions, card faces and the face-change spin | Implemented | Every face, the spin and the whirlwind bounds checked by `verify-mascot.ps1`; the card faces and the spin seen in the running app; rare triggers (match results, overdue tasks, laptop battery) not runtime-verified |
| Persistence | Partial | Atomic queued saves; a daily copy of the last three days of settings; tests write to a scratch folder only; asynchronous loading and full validation pending |
| Service lifecycle and performance | Partial | No performance baseline measured; make no performance claims |

## Continuous integration

`.github/workflows/ci.yml` restores packages from the lock files, builds the app, runs the unit tests with coverage, checks the Core coverage minimum and runs the WPF app tests on Windows for every push to `main` and every pull request (documentation-only changes are skipped there). `.github/workflows/dependabot-lockfiles.yml` fixes lock files on Dependabot pull requests (see "Build, test and publish" above). `.github/workflows/docs.yml` runs `scripts/check-docs.ps1` for Markdown changes instead: every relative link in a tracked `.md` file must resolve (the vendored `GOWA/readme.md` is skipped) and the change must pass `git diff --check`; run it locally with `pwsh -NoProfile -File scripts/check-docs.ps1`. Actions are pinned to commit SHAs and the SDK comes from `global.json`. It never launches the app, and the render harnesses are not run there.

## Releasing a version

1. Change `<Version>` in `MochiDock/MochiDock.csproj` and `MyAppVersion` in `installer/MochiDock.iss` to the same value (a test fails if they differ). Add the notes to `CHANGELOG.md` under `## [x.y.z] - yyyy-mm-dd` (a test fails without the date).
2. Build, run the tests and harnesses (the harnesses only run locally).
3. Commit, tag `v<version>` (for example `v0.37.0`) and push `main` and the tag.
4. The **Release** workflow (`.github/workflows/release.yml`) then checks that the tag matches `<Version>`, runs the tests, builds the installer with `scripts\build_installer.bat` and publishes the release (not a draft and not a pre-release, so it is the Latest release at once) with `MochiDock-Setup-<version>.exe` attached and notes from the version's `CHANGELOG.md` section (`scripts/release-notes.ps1`). To release without GitHub Actions, run `scripts\build_installer.bat` and attach the setup under exactly that name yourself. GitHub records the asset's SHA-256 digest itself; installed copies use it to verify the download before **Update now** runs the setup silently (`/VERYSILENT ... /RELAUNCH`). Without the asset, or under another name, running copies only link to the release page.

## Human runtime checklist

Record date, build/commit, Windows version, monitor layout/DPI, hardware, prerequisites, expected and actual result for each check. Mark unavailable checks NOT RUN.

| Scenario | Expected result |
| --- | --- |
| Idle and hover | Capsule stays positioned; hover opens, leaving collapses unless pinned |
| Playback and rapid track changes | Controls stay responsive; old lyric requests never replace the new track's lyrics |
| Notifications | Correct source, message, selection and dismissal; no false successful sends |
| Email and Discord cards | Check selection, the Email and Summary open actions, Mark Read and Copy Code, Discord toast removal, and capsule rotation and dismissal. See [roadmap check 10](ROADMAP.md#waiting-for-a-person-runtime-checks). |
| Network status alerts | Turn the network adapter off: within about 10 s the capsule shows "Internet connection lost" (tap opens Network, status reads Offline or No internet). Turn it on: "Back online · was down N s". On a network that blocks ping but has internet there is no alert. No alert right after starting, waking or unlocking the PC. Snooze and quiet hours hide it; during a game it appears as a text line. |
| Quiet hours and snooze | No presentation while suppressed; overnight intervals handled |
| Automatic quiet | With each option on: no pop-up during a calendar meeting, a Pomodoro work session or a full-screen video or presentation; allow-listed apps still come through; one summary card afterwards lists what arrived |
| Meeting countdown | From 5 minutes before a calendar meeting until it starts the capsule shows `Title · in N min` (behind media and notifications); clicking opens Today |
| Join from a meeting reminder | With event reminders enabled, click Join on the timed notice in Default and Matcha. The exact meeting link opens with normal rights and the dock stays collapsed. Clicking the notice text opens Today. Tasks and events without an allowed link have only the text action. See [roadmap check 9](ROADMAP.md#waiting-for-a-person-runtime-checks) for the grouped, expiry and gaming cases. |
| Health page | Settings > Health shows each integration's real state; Fix/Open buttons go to the right section; Copy diagnostics pastes a report with no keys or tokens |
| Gaming transitions | Dock applies `EffectiveGamingTopOffset` in floating mode (zero offset in notch mode), click-through, a session summary when the game is closed (Alt+Tab only pauses the session) |
| Lock and display wake | Summary correct; no replayed stale actions or sounds |
| Monitors | Mixed DPI, negative coordinates, removal and reconnection keep the dock reachable |
| Themes and cards | All cards readable in Default, Hojicha, Kuro Night and Matcha at 100/125/150%; in Kuro Night the capsule, the gaming capsule and the card header show Kuro with ears and a tail on the left (Shiro the same, in white; pick each in the quick settings Mascot row or Settings > Mascot with each theme, test the 4 badge styles in the live preview, and check Auto follows the theme; the headset matches each mascot, with red lights on the cups for gaming and a microphone in a meeting) (it sways now and then, never while he sleeps or the dock is hidden), petting him crackles and flicks the tail, the Stats Battery page gives the electric face and FX/Weather the spin |
| Startup | Enable and disable the logon task; only one launch at logon |
| Phone drop | Old or invalid links rejected, approval required, limits enforced, Stop/lock removes staging files |
| FX rates | Quotes, 24-hour badges, trajectory, fallback labels, refresh cooldown, lock/resume |
| Wireless batteries | Taskbar readout, tooltip, one silent low notice, survives an Explorer restart |
| Taskbar readouts | Turn individual items on/off, assign each block to the Left or Right side and reorder blocks (arrows or drag) in Settings > Taskbar (check the live preview bar); drag a tab in Tabs & Modules and a block in Taskbar (held card dimmed, ghost follows, line marks the slot, Esc restores), rows slide unless Windows animation effects are off, both themes; test Primary / Follow MochiDock / specific display / All displays; test Left edge vs `Left of the tray` vs `After the task buttons` and horizontal/vertical offsets; GPU readouts verified on NVIDIA laptop, AMD desktop and Intel iGPU (expected `-` for Intel iGPU temp); check Windhawk-tall taskbars (auto/explicit font size, bold, block spacing, stable width, custom colors); test compact labels, bits/sec and all 3 network arrow styles (`↑ ↓`, `▲ ▼`, `🔼 🔽`); click each block (Stats, Prayer, Weather, Battery); check light/dark taskbars, small-icons taskbar, Windows 10/11 and an Explorer restart; CPU use stays low |
| Shutdown | No owned listeners, processes or ETW sessions remain; persistence flushed |
| Face changes | Opening Stats Battery, FX or Weather spins Mochi three times into the card's face; idle thoughts do not spin him; with Windows animations off faces switch without a spin |
| One-click update | Installed copy on an older version: Update now downloads, verifies, installs silently and restarts on the new version with settings and the logon task kept; a portable copy only links to the release; quick settings update button, the one-time "update available" notice, the capsule ↑ dot and the expanded-dock update banner with Dismiss are render- and unit-tested only, not runtime-verified |

## Storage and ports

- `%AppData%\MochiDock`: `settings.json`, `tasks.json` (atomic saves: the previous file is copied to `.bak`, then the new one is renamed into place in one step, so the file never goes missing if Windows ends the app mid-save; invalid files are kept as `.corrupt-<id>`; a missing or invalid file is recovered from the newest valid `.bak` or leftover `.tmp-*` copy).
- `%LocalAppData%\MochiDock`: GOWA session (`GOWA\storages`), `PairedDrop`, `FxRates\rates.json`, `timers.json`, `timer-uses.json`, `Lyrics`, `Calendar\events.json`, `prayer-cache.json`, `logs\`.
- Ports: GOWA `3099`, webhook `47823`, phone drop `47824`. Local named pipe for dashboards: `\\.\pipe\MochiDock.Dashboard` (current user only, only while Local dashboard pipe is on).

## Phone drop limits

Start from File Shelf, pick a LAN IPv4 address and copy the fresh link to your phone (same Wi-Fi). The PC shows sanitized file names and exact sizes; nothing is accepted until you approve.

In the other direction the page lists only the files marked **Send to phone** on the shelf, by name and size, never their folder. Each download uses a link that works for two minutes, at most two run at once, and a download stops when the file is taken back. There is no size limit for these.

- Up to 10 files, 512 MiB per file, 1 GiB per request, two simultaneous uploads.
- A request expires after 60 seconds awaiting approval; uploads with no progress for 60 seconds abort; sessions expire after 15 minutes of inactivity.
- Stop, workstation lock and exit invalidate the link and delete partial transfers.
- Existing files are never overwritten (a numbered suffix is added).
- The secret travels in the URL fragment and an Authorization header. This is plain LAN HTTP, not encrypted; no firewall rules are changed.
