import { execFileSync } from 'node:child_process';
import { mkdir, readFile, readdir, stat } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import sharp from 'sharp';

// Turns the recorded clips into the README and website files: MP4, poster PNG and a small animated WebP.
// node promo-hyperframes/extract-media-v3.mjs [clips folder] [output folder] [name,name]

const project = fileURLToPath(new URL('./', import.meta.url));
const clipsDir = process.argv[2] ? resolve(process.argv[2]) : join(project, '../promo/clips');
const outDir = process.argv[3] ? resolve(process.argv[3]) : join(project, '../docs/media');

const only = (process.argv[4] ?? '').split(',').filter(Boolean);

const items = [
  { name: 'dock', src: 'promo-hover.mp4', h: 184, s: 0.9, d: 4.9 },
  { name: 'japanese-lyrics', src: 'promo-compact-lyrics.mp4', h: 74, s: 0.5, d: 4.5, compact: true },
  { name: 'volume-mixer', src: 'promo-volume-mixer.mp4', h: 304, s: 0.5, d: 4.5 },
  { name: 'live-stats', src: 'promo-stats-tour.mp4', h: 356, s: 0.5, d: 16.0 },
  { name: 'network', src: 'promo-network.mp4', h: 356, s: 0.5, d: 4.5 },
  { name: 'power', src: 'promo-power.mp4', h: 356, s: 0.5, d: 4.5 },
  { name: 'gaming', src: 'promo-gaming.mp4', h: 0, s: 1.0, d: 5.0 },
  { name: 'weather', src: 'promo-weather.mp4', h: 285, s: 0.5, d: 4.5 },
  { name: 'prayer', src: 'promo-prayer.mp4', h: 283, s: 0.5, d: 4.5 },
  { name: 'fasting', src: 'promo-fasting.mp4', h: 356, s: 0.5, d: 4.5 },
  { name: 'fx-rates', src: 'promo-fx.mp4', h: 370, s: 0.5, d: 4.5 },
  { name: 'themes', src: 'promo-theme.mp4', h: 412, s: 0.8, d: 11.5 },
  { name: 'mascots', src: 'promo-mascot.mp4', h: 412, s: 0.8, d: 14.5 },
  { name: 'notifications', src: 'promo-notifications.mp4', h: 372, s: 0.9, d: 12 },
  { name: 'audio-switch', src: 'promo-audio-switch.mp4', h: 304, s: 0.5, d: 7.0 },
  { name: 'auto-hide', src: 'promo-auto-hide.mp4', h: 250, s: 0.3, d: 6.5 },
  { name: 'focus', src: 'promo-pomodoro.mp4', h: 260, s: 0.7, d: 9.5 },
  { name: 'today', src: 'promo-today-task.mp4', h: 372, s: 0.7, d: 8.5 },
  { name: 'controls', src: 'promo-controls.mp4', h: 372, s: 0.5, d: 8.0 },
  { name: 'command-box', src: 'promo-command-box.mp4', s: 0.7, d: 11.5, full: true },
  { name: 'paste-box', src: 'promo-paste-box.mp4', s: 0.7, d: 6.5, full: true },
  { name: 'privacy-screen', src: 'promo-privacy-screen.mp4', s: 1.6, d: 11, full: true },
  { name: 'countdowns', src: 'promo-countdowns-habit.mp4', h: 356, s: 0.5, d: 5.0 },
  { name: 'week', src: 'promo-week.mp4', h: 356, s: 0.5, d: 4.5 },
  { name: 'room', src: 'promo-room-pet.mp4', h: 356, s: 0.5, d: 5.0 },
  { name: 'games', src: 'promo-games-tab.mp4', h: 356, s: 0.5, d: 4.5 },
  { name: 'ai-usage', src: 'promo-ai-usage.mp4', h: 412, s: 0.5, d: 4.5 },
  { name: 'header-menu', src: 'promo-header-menu.mp4', h: 260, s: 0.5, d: 4.0 },
  { name: 'popup', src: 'promo-popup.mp4', s: 0.7, d: 5.0, full: true },
  { name: 'settings', src: 'promo-settings.mp4', s: 0.7, d: 7.5, full: true },
];

function probe(path) {
  const info = JSON.parse(execFileSync('ffprobe', [
    '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height:format=duration',
    '-of', 'json', path,
  ], { encoding: 'utf8' }));
  return { width: info.streams[0].width, height: info.streams[0].height, duration: Number(info.format.duration) };
}

function cropFor(item, source, scale) {
  if (item.full) return [0, 0, source.width, source.height];
  if (item.name === 'gaming') {
    const w = Math.min(source.width, 740);
    return [Math.round((source.width - w) / 2), 0, w, Math.min(source.height, 300)];
  }
  const left = Math.round((item.compact ? 120 : 24) * scale - 10);
  const w = Math.min(source.width - left, Math.round((item.compact ? 440 : 632) * scale));
  return [left, 0, w, Math.min(source.height, Math.round(item.h * scale))];
}

// An animated WebP with every run of equal frames kept as one longer frame; without that a nearly still card is several MB.
async function animate(mp4, webp, width, fps, quality) {
  const source = probe(mp4);
  const w = Math.min(width, source.width);
  const h = Math.round((w * source.height) / source.width / 2) * 2;
  const raw = execFileSync('ffmpeg', ['-v', 'error', '-i', mp4, '-vf', `fps=${fps},scale=${w}:${h}:flags=lanczos`, '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-'], { maxBuffer: 4e9 });
  const size = w * h * 3;
  const frames = [];
  const delay = [];
  for (let at = 0; at + size <= raw.length; at += size) {
    const frame = raw.subarray(at, at + size);
    const last = frames.at(-1);
    if (last && frame.every((value, i) => Math.abs(value - last[i]) <= 6)) delay[delay.length - 1] += 1000 / fps;
    else { frames.push(frame); delay.push(1000 / fps); }
  }
  await sharp(Buffer.concat(frames), { raw: { width: w, height: h * frames.length, channels: 3, pageHeight: h }, limitInputPixels: false })
    .webp({ quality, effort: 4, loop: 0, delay: delay.map(Math.round) }).toFile(webp);
}

const available = new Set(await readdir(clipsDir));
let scale = 1;
if (available.has('promo-layout.json')) {
  scale = JSON.parse(await readFile(join(clipsDir, 'promo-layout.json'), 'utf8')).scale ?? 1;
}
await mkdir(outDir, { recursive: true });

for (const item of items) {
  if (only.length && !only.includes(item.name)) continue;
  if (!available.has(item.src)) {
    console.warn(`Skipping ${item.name} (missing ${item.src})`);
    continue;
  }
  const srcPath = join(clipsDir, item.src);
  const source = probe(srcPath);
  const start = Math.min(item.s, Math.max(0, source.duration - 1));
  const dur = Math.min(item.d, source.duration - start);
  const [cx, cy, cw, ch] = cropFor(item, source, scale);
  const targetW = item.compact ? 880 : 1320;
  const vfBase = `crop=${cw}:${ch}:${cx}:${cy},scale=${targetW}:-2:flags=lanczos`;

  const mp4 = join(outDir, `mochidock-${item.name}.mp4`);
  const webp = join(outDir, `mochidock-${item.name}.webp`);
  const png = join(outDir, `mochidock-${item.name}.png`);

  execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-ss', String(start), '-t', String(dur), '-i', srcPath, '-vf', vfBase, '-r', '30', '-an', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-crf', '16', '-movflags', '+faststart', mp4]);
  await animate(mp4, webp, item.name === 'gaming' ? 990 : item.name === 'settings' ? 1320 : 1100, 15, 60);
  execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-ss', String(Math.min(1.0, dur / 2)), '-i', mp4, '-frames:v', '1', png]);

  const webpSize = ((await stat(webp)).size / 1024).toFixed(0);
  console.log(`mochidock-${item.name}: webp ${webpSize} KB`);
}
