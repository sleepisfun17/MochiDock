# MochiDock promo film

Makes two videos from the real dock with made-up data: a vertical short (1080 × 1920, about 41 s) and a wide tour (1920 × 1080, about 80 s), each with English or Japanese captions.

`MochiDock.exe` is never started. The scenes in `MochiDock.AppTests/PromoFilm.cs` load the app's own XAML and draw it off-screen, one frame at a time, so your running dock, settings and accounts are not touched or shown.

## Make the videos

Needs the .NET SDK from `global.json`, Node.js 22+ and FFmpeg on PATH. From the repository root in PowerShell:

```powershell
$env:MOCHIDOCK_FILM = "$PWD\promo-film\clips"
New-Item -ItemType Directory -Force $env:MOCHIDOCK_FILM
dotnet test MochiDock.AppTests/MochiDock.AppTests.csproj -c Release --filter "FullyQualifiedName~PromoFilm"
Remove-Item Env:MOCHIDOCK_FILM

cd promo-film
npm ci
node build.mjs short --draft   # half size, to look at first
node build.mjs short
node build.mjs tour
node build.mjs tour --ja        # Japanese captions, also for the short
```

The videos land in `out/`. Render one at a time. Without `MOCHIDOCK_FILM` the film tests do nothing, so the normal test run stays fast.

- One scene: `--filter "FullyQualifiedName=MochiDock.AppTests.PromoFilm.TourTasks"`.
- Quick small film: set `MOCHIDOCK_FILM_SCALE` to `1`.
- Other sounds: `node sounds.mjs` makes three sets (`mochi`, `kalimba`, `wood`); add `--sound=wood` to the build. `mochi` is the chosen one.

## Files

| File | What it does |
| --- | --- |
| `../MochiDock.AppTests/PromoFilm.cs` | The scenes and their sample data |
| `../MochiDock.AppTests/PromoStage.cs` | The off-screen dock, its clock, the desktop behind it and the film itself |
| `../MochiDock.AppTests/OffscreenRender.cs` | Lets WPF draw without a display, for the film and the tests |
| `app.mjs`, `build.mjs` | Texts, order, camera and render (HyperFrames and GSAP) |
| `sounds.mjs` | The sounds, made from sine waves and noise |
| `video/` | Look, motion, font and icon |

## Good to know

- The pointer, click marks and camera moves are added in the build, so they can change without filming again.
- The scenes take place at 10:24 on the day you film them. Film all scenes on the same day, so the dates match.
- The app is English only, so the Japanese videos show the same scenes with other captions (the end card says so). They use Noto Sans JP, which comes with Windows 11.
- The song, lyrics and people are invented. Keep it that way: no real accounts, messages or music.
- After a change, check the result for black frames, for single empty frames (compare each frame with the ones around it; sampled stills miss them) and for sound level (peak around -16 dB).
- `clips/`, `out/`, `.work/` and `node_modules/` stay out of git. The finished videos are on the website (`dist/video/mochidock-tour.mp4` and `mochidock-short.mp4`, with `-ja` for Japanese).
