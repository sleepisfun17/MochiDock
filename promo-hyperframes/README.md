# MochiDock HyperFrames promo

## Current promo

Follow the [capture guide](../docs/images/README.md#promo-video-shorts--reels), then run these commands from `promo-hyperframes` with FFmpeg and FFprobe on PATH.

```powershell
npm ci
npm run assets:current
npx hyperframes lint .work/current
npx hyperframes render .work/current -o out/mochidock-promo.mp4 --fps 30 --quality delivery --video-frame-format png
```

The preparer reads `../promo/clips` by default and lists any footage it omits. For a different capture folder, run `npm run assets:current -- "<capture folder>"`. It brings in the desktop cards and available separate takes, combines the recorded taskbar strips, and leaves the end card version-free.

For a manual take where the action happens later in the clip, put `promo-trims.json` in the capture folder and rerun preparation. Keys are the clip name without `promo-` or `.mp4`. The times are in seconds.

```json
{
  "notifications": { "start": 3.1, "duration": 6.5 },
  "audio-switch": { "start": 2.5, "duration": 5 }
}
```

## Original 32-second promo

`index.html`, `style.css` and `timeline.js` define the 32-second silent portrait composition. HyperFrames handles clip timing and media playback. The GSAP timeline animates the opening crop, captions, progress bar and end card. The edit uses read-only inputs from `../promo/clips` and `../promo/public`.

From `promo-hyperframes`, with Node.js 22+, npm and FFmpeg available:

```powershell
npm ci
npm run assets
npm run lint
npm run studio
```

HyperFrames uses its managed Chrome by default. On a machine with an existing compatible Chrome or headless shell, set `HYPERFRAMES_BROWSER_PATH` to its executable. Set `HYPERFRAMES_CACHE_DIR` to a writable directory if the default cache location is unavailable.

```powershell
npm run draft
python review/storyboard.py
```

The draft command renders the same composition at 540 × 960, 30 fps. The storyboard script requires Pillow and makes a matched-time storyboard and a side-by-side player at `out/compare.html`. The player reads the approved `../promo/out/mochidock-short.mp4` in place.

After approval, run `npm run render` to produce `out/mochidock-hyperframes.mp4` at 1080 × 1920, 30 fps. Tool and font credits are in [THIRD-PARTY-NOTICES.txt](../THIRD-PARTY-NOTICES.txt).
