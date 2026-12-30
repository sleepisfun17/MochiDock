// Cuts the recorded scenes and renders a video. Usage: node build.mjs <short | tour> [--draft] [--ja] [--sound=mochi | kalimba | wood]
import { execFile, spawnSync } from "node:child_process";
import { cpSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { promisify } from "node:util";
import { japanese, newRun, product, promo } from "./app.mjs";

const draft = process.argv.includes("--draft");
const FPS = 30;
const OUTRO = 3.6;
/** How long a scene stays under the next one while that slides in. */
const TAIL = 0.4;

/**
 * from, to: seconds of the film. speed: how much faster it plays. hold: extra seconds on the last picture.
 * camera: [seconds of the film, zoom, x, y]. x and y are places on the filmed screen.
 */
const short = [
  { id: "needs", heading: "Your AI agent<br>needs you.", detail: "Mochi tells you at the top of your screen.", camera: [[0, 2.1, 330, 0]] },
  { id: "open", heading: "One click<br>back to it.", detail: "Claude Code, Codex and others, in one list.", camera: [[0, 1.75, 300, 0], [2.75, 1, 330, 318]] },
  { id: "type", heading: "Just type it.", detail: "Tasks, timers, sums and unit changes from one box.", camera: [[0, 1.08, 330, 250]] },
  { id: "lyrics", heading: "Lyrics in<br>the capsule.", detail: "In time with the song, with romaji if you like.", camera: [[0, 1.65, 330, 0], [3.55, 1, 330, 0]] },
  { id: "world", heading: "When is<br>everyone awake?", detail: "Drag along the day and every city follows.", camera: [[0, 1, 330, 0]] },
  { id: "desk", heading: "Switch your<br>whole desk.", detail: "Volume, screens, theme and apps, one scene each.", camera: [[0, 1, 330, 0]] },
  { id: "yours", heading: "Make it yours.", detail: "Five themes and nine mascots.", camera: [[0, 1, 330, 318]] },
];

const tour = [
  { id: "tour-needs", heading: "Your AI agent needs you.", detail: "Mochi tells you at the top of your screen.", camera: [[0, 1.9, 440, 0]] },
  { id: "tour-open", heading: "One click back to it.", detail: "Claude Code, Codex and others, in one list.", camera: [[0, 1.75, 410, 0], [3, 1, 440, 274]] },
  { id: "tour-type", heading: "Just type it.", detail: "Tasks, timers, sums and unit changes from one box.", camera: [[0, 1.3, 440, 260]] },
  { id: "tour-tasks", heading: "Tasks in plain words.", detail: "Repeating ones too, next to your calendar.", hold: 0.4, camera: [[0, 1.2, 440, 0], [1.4, 1.75, 600, 260]] },
  { id: "tour-lyrics", heading: "Lyrics in the capsule.", detail: "In time with the song, with romaji if you like.", camera: [[0, 1.75, 440, 0], [4.3, 1.35, 440, 0]] },
  { id: "tour-world", heading: "When is everyone awake?", detail: "Drag along the day and every city follows.", camera: [[0, 1.3, 440, 0]] },
  { id: "tour-desk", heading: "Switch your whole desk.", detail: "Volume, screens, theme and apps, one scene each.", camera: [[0, 1.08, 440, 200]] },
  { id: "tour-stats", heading: "How is the PC doing?", detail: "Processor, graphics and network, live.", camera: [[0, 1.35, 440, 0]] },
  { id: "tour-drop", heading: "Files to your phone.", detail: "Scan the code, on the same Wi-Fi.", camera: [[0, 1.3, 440, 0]] },
  { id: "tour-privacy", heading: "Stepping away?", detail: "A calm, dim screen covers your work.", camera: [[0, 1, 440, 274], [1.4, 1.6, 297, 235], [3.6, 1.6, 603, 235]] },
  { id: "tour-yours", heading: "Make it yours.", detail: "Five themes and nine mascots.", camera: [[0, 1, 440, 274]] },
];

/** The same scenes in Japanese: [heading, line below it]. A tour heading fits about 8 letters on a line. */
const translated = {
  needs: ["AIがあなたを<br>待っています。", "返事が必要なとき、Mochiが画面の上で知らせます。"],
  open: ["ワンクリックで<br>その画面へ。", "Claude CodeやCodexなどを、ひとつの一覧に。"],
  type: ["入力するだけ。", "タスク、タイマー、計算、単位換算を1か所で（英語入力）。"],
  lyrics: ["歌詞を<br>カプセルに。", "曲に合わせて表示。ローマ字も付けられます。"],
  world: ["みんなが<br>起きている時間は？", "1日をなぞると、各都市の時刻が動きます。"],
  desk: ["デスク環境を<br>まるごと切り替え。", "音量、画面、テーマ、アプリをシーンごとに。"],
  yours: ["自分好みに。", "5つのテーマと9種類のマスコット。"],
  "tour-tasks": ["普段の言葉で<br>タスク追加。", "繰り返しの予定も、カレンダーの横に（英語入力）。"],
  "tour-world": ["みんなが<br>起きている<br>時間は？", "1日をなぞると、各都市の時刻が動きます。"],
  "tour-desk": ["デスク環境を<br>まるごと<br>切り替え。", "音量、画面、テーマ、アプリをシーンごとに。"],
  "tour-stats": ["PCの調子は？", "CPU、GPU、ネットワークをリアルタイムに表示。"],
  "tour-drop": ["スマホへ<br>ファイルを。", "コードを読み取るだけ。同じWi-Fi内で使えます。"],
  "tour-privacy": ["席を外すときは。", "落ち着いた暗い画面が、作業内容を隠します。"],
};
if (japanese) for (const scene of [...short, ...tour]) [scene.heading, scene.detail] = translated[scene.id] ?? translated[scene.id.replace("tour-", "")];

/** frames: the size of the screen in the video. */
const formats = {
  short: { scenes: short, size: [1080, 1920], frames: { desktop: { width: 1000, height: 960 } }, leave: {}, arrive: {} },
  tour: { scenes: tour, size: [1920, 1080], frames: { desktop: { width: 1360, height: 846 } }, leave: {}, arrive: {} },
};
const name = process.argv[2] ?? "";
if (!Object.hasOwn(formats, name)) throw new Error(`Choose what to build: ${Object.keys(formats).join(" or ")}.`);
const { scenes, size: fullSize, frames, leave, arrive } = formats[name];

const run = newRun();
const folder = join(run, name);
cpSync(join(promo, "video"), folder, { recursive: true });
mkdirSync(join(folder, "assets"), { recursive: true });
cpSync(join(promo, "node_modules/gsap/dist/gsap.min.js"), join(folder, "assets/gsap.min.js"));

const frame = (seconds) => Math.round(seconds * FPS) / FPS;
let clock = 0;
const plan = scenes.map((scene) => {
  const { from = 0, speed = 1, hold = 0 } = scene;
  const info = JSON.parse(readFileSync(join(promo, "clips", `${scene.id}.json`), "utf8"));
  const to = Math.min(scene.to ?? info.length, info.length);
  const start = clock;
  clock = frame(start + (to - from) / speed + hold);
  return {
    ...scene, from, to, speed, start, end: clock, kind: "desktop", size: [info.width, info.height], pointer: info.pointer,
    moves: info.moves.filter(({ t }) => t >= from && t < to).map(({ t, length, x, y }) => ({ t: (t - from) / speed, length: length / speed, x, y })),
    cues: info.cues.filter(({ t }) => t >= from && t <= to).map(({ t, name }) => ({ t: (t - from) / speed, name })),
    camera: scene.camera.map(([t, ...rest]) => [(t - from) / speed, ...rest]),
    taps: info.taps.filter(({ t }) => t >= from && t <= to).map(({ t, x, y }) => ({ t: (t - from) / speed, x, y })),
  };
});
const outro = clock;
const total = frame(outro + OUTRO);

await Promise.all(plan.map(({ id, from, to, speed, start, end }) => promisify(execFile)("ffmpeg", ["-v", "error", "-y", "-ss", String(from), "-t", String(to - from), "-i", join(promo, "clips", `${id}.mp4`),
  "-vf", `setpts=(PTS-STARTPTS)/${speed},fps=${FPS},tpad=stop_mode=clone:stop_duration=6`, "-t", (end - start + TAIL).toFixed(3),
  "-an", "-c:v", "libx264", "-crf", "12", "-g", String(FPS), "-pix_fmt", "yuv420p", join(folder, "assets", `${id}.mp4`)])));

const time = (seconds) => seconds.toFixed(4);
const shot = ({ id, kind, size, pointer, taps, start, end }, index) => {
  const pixel = frames[kind].width / size[0];
  return `<div class="shot" id="shot-${id}"><div class="camera" style="width:${frames[kind].width}px;height:${size[1] * pixel}px">
  <video id="video-${id}" class="clip" src="assets/${id}.mp4" data-start="${time(start)}" data-duration="${time(end - start + TAIL)}" data-track-index="${1 + (index % 2)}" muted playsinline></video>
  ${taps.map(({ x, y }) => `<span class="tap" style="left:${(x * pixel).toFixed(1)}px;top:${(y * pixel).toFixed(1)}px"></span>`).join("")}
  ${pointer ? '<svg class="pointer" viewBox="0 0 24 24"><path d="M5 2.5v16.2l4.3-4 2.7 6.3 3-1.3-2.7-6.1h5.9z" /></svg>' : ""}</div></div>`;
};
const shots = (kind) => plan.map((scene, index) => (scene.kind === kind ? shot(scene, index) : "")).join("\n");
const captions = plan.map(({ id, heading, detail, start, end }) => `<section id="caption-${id}" class="clip caption" data-start="${time(start)}" data-duration="${time(end - start)}" data-track-index="3"><span class="heading">${heading}</span><span class="detail">${detail}</span></section>`);
/** Length and volume of each sound in video/assets/<product.sound>. */
const mixer = { tap: [0.12, 0.13], key: [0.06, 0.035], enter: [0.3, 0.12], look: [0.3, 0.08], page: [0.4, 0.08], alert: [0.9, 0.17], end: [1.6, 0.15] };
const sounds = [
  ...plan.slice(1).map(({ start }) => ["page", start]),
  ...plan.flatMap(({ start, taps }) => taps.map(({ t }) => ["tap", start + t])),
  ...plan.flatMap(({ start, cues }) => cues.map(({ t, name }) => [name, start + t])),
  ["end", outro],
].map(([sound, start], index) => `<audio id="sound-${index}" class="clip" src="assets/${product.sound}/${sound}.wav" data-start="${time(start)}" data-duration="${mixer[sound][0]}" data-volume="${mixer[sound][1]}" data-track-index="${{ page: 5, end: 5, tap: 6, alert: 7, enter: 7, look: 7, key: 8 + (index % 2) }[sound]}"></audio>`);

const [width, height] = draft ? fullSize.map((side) => side / 2) : fullSize;
const data = JSON.stringify({ outro, frames, leave, arrive, scenes: plan.map(({ id, start, end, kind, size, pointer, camera, moves, taps }) => ({ id, start, end, kind, size, pointer, camera, moves, taps })) });
writeFileSync(join(folder, "index.html"), `<!doctype html>
<html lang="${japanese ? "ja" : "en"}">
<head><meta charset="utf-8"><title>${product.name}</title><link rel="stylesheet" href="style.css">${draft ? "<style>:root { --canvas-scale: .5; } main#film { width: ${width}px; height: ${height}px; }</style>" : ""}</head>
<body>
<main id="film" class="${name}" data-composition-id="${product.id}-${name}" data-start="0" data-duration="${time(total)}" data-width="${width}" data-height="${height}" data-fps="${FPS}" data-plan='${data}'>
<div class="canvas">
<div class="steps" aria-hidden="true">${plan.map(() => "<i><b></b></i>").join("")}</div>
${captions.join("\n")}
<div class="desktop"><div class="screen">
${shots("desktop")}
</div></div>
<section id="outro" class="clip outro" data-start="${time(outro)}" data-duration="${time(OUTRO)}" data-track-index="4">
<img src="assets/${product.icon}" alt=""><div class="name">${product.name}</div>
<div class="line">${product.line}</div>
<div class="more">${product.more}<br><b>${product.link}</b></div>
</section>
${sounds.join("\n")}
</div>
</main>
<script src="assets/gsap.min.js"></script><script src="timeline.js"></script>
</body>
</html>
`);

mkdirSync(join(promo, "out"), { recursive: true });
const file = join(promo, "out", `${product.id}-${name}${japanese ? "-ja" : ""}${process.argv.some((word) => word.startsWith("--sound=")) ? `-${product.sound}` : ""}${draft ? "-draft" : ""}.mp4`);
console.log(`${total.toFixed(1)} seconds: ${plan.map(({ id, start }) => `${id} ${start.toFixed(1)}`).join(", ")}, outro ${outro.toFixed(1)}`);
// Fast capture is off because it leaves single empty frames where a scene should be.
const { status } = spawnSync(process.execPath, [join(promo, "node_modules/hyperframes/bin/hyperframes.mjs"), "render", folder, "-o", file, "--fps", String(FPS),
  "--quality", draft ? "draft" : "delivery", "--video-frame-format", "png", "--experimental-fast-capture=false", "--quiet"], { stdio: "inherit", env: { ...process.env, HYPERFRAMES_NO_TELEMETRY: "1" } });
if (status) process.exit(status);
console.log(file);
