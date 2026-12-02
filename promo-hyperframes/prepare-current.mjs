import { execFileSync } from 'node:child_process';
import { copyFile, mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const project = fileURLToPath(new URL('./', import.meta.url));
const template = join(project, 'mochidock-v1-retake');
const publicAssets = join(project, '../promo/public');
const clips = process.argv[2] ? resolve(process.argv[2]) : join(project, '../promo/clips');
const output = process.argv[3] ? resolve(process.argv[3]) : join(project, '.work/current');
const assets = join(output, 'assets');
const fps = 30;
const outroFrames = 99;

// Desktop crop heights are in pixels at 100%. The capture script records the actual dock scale.
// Each scene gives its source, caption, crop height, and default in-point and duration in seconds.
const scenes = [
  ['hover', 'The dock', 'Hover to', 'open the dock.', 184, 0.9, 4.9],
  ['compact-lyrics', 'Compact lyrics', 'Follow the song', 'in the capsule.', 74, 0.5, 3.8],
  ['media', 'Media', 'Play music', 'and see lyrics.', 184, 0.7, 4.2],
  ['volume-mixer', 'Volume mixer', 'Adjust volume', 'for each app.', 304, 0.6, 4.2],
  ['audio-switch', 'Audio output', 'Switch between', 'playback devices.', 304, 0.5, 6.5],
  ['notifications', 'Notifications', 'See alerts', 'in the dock.', 410, 0.5, 7],
  ['cpu-ready', 'Live stats', 'Check CPU', 'activity.', 356, 0.5, 2.7],
  ['gpu', 'Live stats', 'Check GPU', 'activity.', 356, 0.5, 2.7],
  ['memory', 'Live stats', 'See what uses', 'your memory.', 356, 0.5, 2.7],
  ['drives', 'Live stats', 'Check disk', 'activity.', 356, 0.5, 2.7],
  ['network', 'Network', 'Track upload and', 'download speeds.', 356, 0.5, 3.8],
  ['power', 'Power', 'See estimated', 'power use.', 356, 0.5, 3.8],
  ['taskbar', 'Taskbar readouts', 'Keep live stats', 'on your taskbar.', 0, 0.5, 3.6],
  ['gaming', 'Gaming mode', 'See FPS and stats', 'while you play.', 0, 1, 4.5],
  ['today', 'Today', 'See your calendar', 'at a glance.', 372, 0.5, 3.6],
  ['pomodoro', 'Pomodoro', 'Time a', 'focus session.', 184, 0.5, 3.2],
  ['ai-usage', 'AI Usage', 'Check your', 'plan limits.', 412, 0.5, 3.6],
  ['weather', 'Weather', 'Check the', 'hourly forecast.', 285, 0.5, 3.8],
  ['prayer', 'Prayer', 'See prayer times', 'and the moon phase.', 283, 0.5, 3.8],
  ['fx', 'FX rates', 'Follow exchange', 'rate changes.', 370, 0.5, 3.8],
  ['auto-hide', 'Auto-hide', 'Reveal the dock', 'at the top edge.', 250, 0.3, 7.3],
  ['theme', 'Themes', 'Change the', 'dock theme.', 412, 1.2, 6.7],
  ['mascot', 'Mascots', 'Choose your', 'dock mascot.', 412, 1.2, 7.5],
];

async function readJson(name, fallback) {
  try {
    return JSON.parse(await readFile(join(clips, name), 'utf8'));
  } catch (error) {
    if (error.code === 'ENOENT') return fallback;
    throw error;
  }
}

function probe(path) {
  const info = JSON.parse(execFileSync('ffprobe', [
    '-v', 'error', '-select_streams', 'v:0', '-show_entries', 'stream=width,height:format=duration',
    '-of', 'json', path,
  ], { encoding: 'utf8' }));
  const video = info.streams[0];
  const duration = Number(info.format.duration);
  if (!video?.width || !video.height || !Number.isFinite(duration) || duration <= 0) {
    throw new Error(`No playable video in ${path}`);
  }
  return { width: video.width, height: video.height, duration };
}

async function stageTaskbar(names, destination) {
  const paths = names.map(name => join(clips, name));
  const sizes = paths.map(probe);
  const heights = sizes.map(size => size.height + 16);
  const totalHeight = heights.reduce((sum, height) => sum + height, 0);
  const width = 2 * Math.ceil(Math.max(totalHeight * 1.46, ...sizes.map(size => size.width + 24)) / 2);
  const filters = heights.map((height, index) =>
    `[${index}:v]pad=${width}:${height}:(ow-iw)/2:(oh-ih)/2:0x231b34${names.length === 1 ? '[video]' : `[strip${index}]`}`);
  if (names.length > 1) {
    filters.push(`${names.map((_, index) => `[strip${index}]`).join('')}vstack=inputs=${names.length}:shortest=1[video]`);
  }
  execFileSync('ffmpeg', [
    '-hide_banner', '-loglevel', 'error', '-y', ...paths.flatMap(path => ['-i', path]),
    '-filter_complex', filters.join(';'), '-map', '[video]', '-an', '-c:v', 'libx264',
    '-pix_fmt', 'yuv420p', '-crf', '14', '-movflags', '+faststart', destination,
  ], { stdio: 'inherit' });
}

function cropFor(id, height, source, scale) {
  if (id === 'taskbar') return [0, 0, source.width, source.height];
  if (id === 'gaming') {
    const width = Math.min(source.width, 740);
    return [Math.round((source.width - width) / 2), 0, width, Math.min(source.height, 300)];
  }
  const compact = id === 'compact-lyrics';
  const left = Math.round((compact ? 120 : 24) * scale - 10);
  const width = Math.min(source.width - left, Math.round((compact ? 440 : 632) * scale));
  return [left, 0, width, Math.min(source.height, Math.round(height * scale))];
}

function time(frames) {
  return (frames / fps).toFixed(6);
}

// The template supplies the shared framing, animation and version-free end card.
function replaceBlock(html, pattern, content) {
  if (!pattern.test(html)) throw new Error(`Composition template no longer matches ${pattern}`);
  return html.replace(pattern, (_, open, close) => `${open}\n${content.join('\n')}${close}`);
}

const available = new Set(await readdir(clips));
const layout = await readJson('promo-layout.json', null);
const legacyDesktop = ['hover', 'media', 'cpu-ready', 'stats']
  .map(id => `promo-${id}.mp4`).find(name => available.has(name));
const scale = layout?.scale ?? (legacyDesktop && probe(join(clips, legacyDesktop)).width >= 820 ? 1.25 : 1);
if (!Number.isFinite(scale) || scale < 0.5 || scale > 5) {
  throw new Error('Invalid dock scale in promo-layout.json.');
}
const trims = await readJson('promo-trims.json', {});
const taskbarNames = await readJson('promo-taskbar.json', []);
if (!Array.isArray(taskbarNames) || taskbarNames.some(name => !/^promo-taskbar-\d+\.mp4$/.test(name) || !available.has(name))) {
  throw new Error('promo-taskbar.json must list the taskbar clips from a completed recording.');
}

await mkdir(assets, { recursive: true });
const windows = [];
const captions = [];
const missing = [];
let elapsed = 0;
for (const [id, label, heading, emphasis, cropHeight, defaultStart, defaultDuration] of scenes) {
  const name = `promo-${id}.mp4`;
  const sourceName = id === 'cpu-ready' && !available.has(name) ? 'promo-stats.mp4' : name;
  const combineTaskbar = id === 'taskbar' && taskbarNames.length;
  if (!available.has(sourceName) && !combineTaskbar) {
    missing.push(name);
    continue;
  }
  const target = join(assets, name);
  if (combineTaskbar) {
    await stageTaskbar(taskbarNames, target);
  } else {
    await copyFile(join(clips, sourceName), target);
  }
  const source = probe(target);
  const trim = trims[id] ?? {};
  const start = trim.start ?? defaultStart;
  const desiredDuration = trim.duration ?? defaultDuration;
  if (!Number.isFinite(start) || start < 0 || !Number.isFinite(desiredDuration) || desiredDuration <= 0) {
    throw new Error(`Invalid trim for ${id} in promo-trims.json.`);
  }
  const inPoint = Math.round(start * fps);
  const duration = Math.min(Math.floor(source.duration * fps) - inPoint, Math.round(desiredDuration * fps));
  if (duration <= 0) throw new Error(`${name} is shorter than its trim. Adjust promo-trims.json.`);
  const crop = cropFor(id, cropHeight, source, scale);
  if (crop.some(value => !Number.isFinite(value)) || crop[2] <= 0 || crop[3] <= 0) {
    throw new Error(`The configured dock crop does not fit ${name}.`);
  }
  windows.push(`          <div class="window" data-crop="${crop.join(' ')}" data-source="${source.width} ${source.height}">
            <video id="${id}" class="clip" src="assets/${name}" data-start="${time(elapsed)}" data-duration="${time(duration)}" data-track-index="1" data-media-start="${time(inPoint)}" muted playsinline></video>
          </div>`);
  captions.push(`        <section id="caption-${id}" class="clip caption" data-start="${time(elapsed)}" data-duration="${time(duration)}" data-track-index="2">
          <span class="label">${label}</span><span class="heading">${heading}<br><em>${emphasis}</em></span>
        </section>`);
  elapsed += duration;
}
if (!elapsed) throw new Error(`No promo footage found in ${clips}.`);

let html = await readFile(join(template, 'index.html'), 'utf8');
html = replaceBlock(html, /(<div class="mat">)[\s\S]*?(\r?\n {8}<\/div>)/, windows);
html = replaceBlock(html, /(<div class="captions">)[\s\S]*?(\r?\n {6}<\/div>)/, captions);
html = html
  .replace(/data-composition-id="[^"]+" data-start="0" data-duration="[^"]+"/,
    `data-composition-id="mochidock-current" data-start="0" data-duration="${time(elapsed + outroFrames)}"`)
  .replace(/(id="end-card"[^>]*?data-start=")[^"]+(" data-duration=")[^"]+"/,
    (_match, before, between) => `${before}${time(elapsed)}${between}${time(outroFrames)}"`);

await Promise.all([
  copyFile(join(template, 'style.css'), join(output, 'style.css')),
  copyFile(join(template, 'timeline.js'), join(output, 'timeline.js')),
  copyFile(join(publicAssets, 'mochi-icon.png'), join(assets, 'mochi-icon.png')),
  copyFile(join(publicAssets, 'fonts/Quicksand-Bold.ttf'), join(assets, 'Quicksand-Bold.ttf')),
  copyFile(join(publicAssets, 'fonts/Quicksand-SemiBold.ttf'), join(assets, 'Quicksand-SemiBold.ttf')),
  copyFile(join(project, 'node_modules/gsap/dist/gsap.min.js'), join(assets, 'gsap.min.js')),
]);
await writeFile(join(output, 'index.html'), html);
if (missing.length) console.warn(`Missing footage (omitted): ${missing.join(', ')}`);
console.log(`Prepared ${windows.length} scenes at ${output}`);
