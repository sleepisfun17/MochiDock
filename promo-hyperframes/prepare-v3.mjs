import { execFileSync } from 'node:child_process';
import { copyFile, mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const project = fileURLToPath(new URL('./', import.meta.url));
const template = join(project, 'mochidock-v3');
const publicAssets = join(project, '../promo/public');
const sharedAssets = join(project, 'assets');

const args = process.argv.slice(2);
function getArg(name, fallback) {
  const idx = args.indexOf(name);
  return idx >= 0 && idx + 1 < args.length ? args[idx + 1] : fallback;
}
const format = getArg('--format', 'short');
if (format !== 'short' && format !== 'tour') {
  throw new Error(`Unknown --format '${format}' (use 'short' or 'tour').`);
}
const isDraft = args.includes('--draft');
const clips = resolve(getArg('--clips', join(project, '../promo/clips')));
const output = resolve(getArg('--out', join(project, `.work/v3-${format}${isDraft ? '-draft' : ''}`)));
const assets = join(output, 'assets');
const fps = 30;
const outroFrames = 96;

const chapters = {
  hook: { title: 'The dock', glow: '#4b3b75', accent: '#c8b6ff' },
  music: { title: 'Music', glow: '#5a3860', accent: '#f3b8e8' },
  stats: { title: 'Live stats', glow: '#294c56', accent: '#7ee0d6' },
  day: { title: 'Your day', glow: '#344a63', accent: '#90c8ff' },
  new06: { title: 'Habits & room', glow: '#355240', accent: '#9be5a8' },
  look: { title: 'Make it yours', glow: '#4c3d68', accent: '#d3b8ff' },
};

// Scene options:
// id, chapter, label, heading, emphasis, detail, height, start, duration, opts
const shortScenes = [
  { id: 'hover', ch: 'hook', label: 'The dock', heading: 'A dynamic island', em: 'for Windows.', detail: 'Hover the top edge to expand.', h: 184, s: 0.9, d: 2.5, tr: 'zoom-out', cropMode: 'hook' },
  { id: 'compact-lyrics', ch: 'music', label: 'Music', heading: 'Follow lyrics', em: 'in the capsule.', detail: '', h: 74, s: 0.5, d: 2.0, tr: 'slide', compact: true },
  { id: 'media', ch: 'music', label: 'Music', heading: 'Album art &', em: 'synced lyrics.', detail: '', h: 184, s: 0.7, d: 2.2, tr: 'cut', zoomTo: 'media-art' },
  { id: 'volume-mixer', ch: 'music', label: 'Music', heading: 'Per-app', em: 'volume mixer.', detail: '', h: 304, s: 0.6, d: 2.2, tr: 'slide' },
  { id: 'cpu-ready', ch: 'stats', label: 'Live stats', heading: 'CPU', em: 'usage & temps.', detail: '', h: 356, s: 0.5, d: 0.9, tr: 'cut' },
  { id: 'gpu', ch: 'stats', label: 'Live stats', heading: 'GPU', em: 'load & VRAM.', detail: '', h: 356, s: 0.5, d: 0.8, tr: 'cut' },
  { id: 'memory', ch: 'stats', label: 'Live stats', heading: 'Memory', em: 'in use.', detail: '', h: 356, s: 0.5, d: 0.8, tr: 'cut' },
  { id: 'drives', ch: 'stats', label: 'Live stats', heading: 'Drive', em: 'read & write.', detail: '', h: 356, s: 0.5, d: 0.8, tr: 'cut' },
  { id: 'network', ch: 'stats', label: 'Live stats', heading: 'Network', em: 'up & down.', detail: '', h: 356, s: 0.5, d: 0.8, tr: 'cut' },
  { id: 'power', ch: 'stats', label: 'Live stats', heading: 'Power', em: 'draw in watts.', detail: '', h: 356, s: 0.5, d: 0.8, tr: 'cut' },
  { id: 'games', ch: 'stats', label: 'Live stats', heading: 'Game', em: 'FPS & telemetry.', detail: '', h: 356, s: 0.5, d: 1.4, tr: 'cut' },
  { id: 'games-tab', ch: 'stats', label: 'Games', heading: 'Game launcher', em: '& playtime.', detail: '', h: 356, s: 0.5, d: 1.8, tr: 'slide' },
  { id: 'gaming', ch: 'stats', label: 'Gaming mode', heading: 'FPS overlay', em: 'while you play.', detail: '', h: 0, s: 1.0, d: 2.4, tr: 'zoom-out' },
  { id: 'today', ch: 'day', label: 'Your day', heading: 'Calendar', em: 'at a glance.', detail: '', h: 372, s: 0.5, d: 1.4, tr: 'slide' },
  { id: 'weather', ch: 'day', label: 'Your day', heading: 'Hourly', em: 'weather.', detail: '', h: 285, s: 0.5, d: 1.4, tr: 'slide' },
  { id: 'prayer', ch: 'day', label: 'Your day', heading: 'Prayer times', em: '& moon phase.', detail: '', h: 283, s: 0.5, d: 1.4, tr: 'slide' },
  { id: 'fx', ch: 'day', label: 'Your day', heading: 'Live', em: 'FX rates.', detail: '', h: 370, s: 0.5, d: 1.4, tr: 'slide' },
  { id: 'pomodoro', ch: 'day', label: 'Your day', heading: 'Focus', em: 'timer.', detail: '', h: 184, s: 0.5, d: 1.3, tr: 'slide' },
  { id: 'countdowns', ch: 'new06', label: 'Countdowns', heading: 'Countdowns', em: '& daily habits.', detail: '', h: 356, s: 0.5, d: 2.2, tr: 'slide' },
  { id: 'week', ch: 'new06', label: 'Week', heading: 'Week in', em: 'review.', detail: '', h: 356, s: 0.5, d: 2.2, tr: 'slide' },
  { id: 'room', ch: 'new06', label: 'Room', heading: "Your mascot's", em: 'own room.', detail: 'Care streak, moods & accessories.', h: 356, s: 0.5, d: 2.5, tr: 'zoom-out', zoomTo: 'room-mascot' },
  { id: 'theme', ch: 'look', label: 'Themes', heading: 'Five themes,', em: 'crafted to match.', detail: '', h: 412, s: 1.0, d: 4.5, tr: 'slide', speed: 1.5, sound: 'pop' },
  { id: 'mascot', ch: 'look', label: 'Mascots', heading: 'Nine mascots', em: 'to choose from.', detail: '', h: 412, s: 1.0, d: 5.5, tr: 'slide', speed: 1.5, sound: 'pop' },
];

const tourScenes = [
  { id: 'hover', ch: 'hook', label: 'The dock', heading: 'Hover to', em: 'open the dock.', detail: 'Expand from the top edge of your screen.', h: 184, s: 0.9, d: 4.5, tr: 'zoom-out' },
  { id: 'compact-lyrics', ch: 'music', label: 'Compact lyrics', heading: 'Follow the song', em: 'in the capsule.', detail: '', h: 74, s: 0.5, d: 3.4, tr: 'slide', compact: true },
  { id: 'media', ch: 'music', label: 'Media', heading: 'Play music', em: 'and see lyrics.', detail: 'Album art, playback controls and synced lyrics.', h: 184, s: 0.7, d: 3.8, tr: 'cut' },
  { id: 'volume-mixer', ch: 'music', label: 'Volume mixer', heading: 'Adjust volume', em: 'for each app.', detail: '', h: 304, s: 0.6, d: 3.8, tr: 'slide' },
  { id: 'audio-switch', ch: 'music', label: 'Audio output', heading: 'Switch playback', em: 'devices fast.', detail: '', h: 304, s: 0.5, d: 5.5, tr: 'slide' },
  { id: 'notifications', ch: 'music', label: 'Notifications', heading: 'See alerts', em: 'in the dock.', detail: '', h: 410, s: 0.5, d: 6.0, tr: 'slide' },
  { id: 'tab-tour', ch: 'day', label: 'Navigation', heading: 'Switch tabs', em: 'at a glance.', detail: 'Smooth transitions between every card.', h: 356, s: 0.5, d: 10.5, tr: 'slide' },
  { id: 'stats-tour', ch: 'stats', label: 'Live stats', heading: 'All 7 hardware', em: '& game views.', detail: 'CPU, GPU, Memory, Drives, Network, Power and Games.', h: 356, s: 0.5, d: 13.0, tr: 'slide' },
  { id: 'games-tab', ch: 'stats', label: 'Games', heading: 'Game launcher', em: '& playtime.', detail: 'Launch games and track playtime and average FPS.', h: 356, s: 0.5, d: 3.8, tr: 'slide' },
  { id: 'taskbar', ch: 'stats', label: 'Taskbar readouts', heading: 'Keep live stats', em: 'on your taskbar.', detail: '', h: 0, s: 0.5, d: 3.6, tr: 'slide' },
  { id: 'gaming', ch: 'stats', label: 'Gaming mode', heading: 'See FPS and stats', em: 'while you play.', detail: '', h: 0, s: 1.0, d: 4.5, tr: 'zoom-out' },
  { id: 'today', ch: 'day', label: 'Today', heading: 'Your calendar', em: 'at a glance.', detail: '', h: 372, s: 0.5, d: 3.2, tr: 'slide' },
  { id: 'weather', ch: 'day', label: 'Weather', heading: 'Check the', em: 'hourly forecast.', detail: '', h: 285, s: 0.5, d: 3.2, tr: 'slide' },
  { id: 'prayer', ch: 'day', label: 'Prayer', heading: 'Prayer times', em: '& moon phase.', detail: '', h: 283, s: 0.5, d: 3.2, tr: 'slide' },
  { id: 'fasting', ch: 'day', label: 'Fasting', heading: 'Ramadan &', em: 'qadha tracker.', detail: 'Plan and log fasting days.', h: 356, s: 0.5, d: 3.6, tr: 'slide' },
  { id: 'fx', ch: 'day', label: 'FX rates', heading: 'Follow exchange', em: 'rate changes.', detail: '', h: 370, s: 0.5, d: 3.2, tr: 'slide' },
  { id: 'pomodoro', ch: 'day', label: 'Focus', heading: 'Time a', em: 'focus session.', detail: '', h: 184, s: 0.5, d: 3.0, tr: 'slide' },
  { id: 'ai-usage', ch: 'day', label: 'AI usage', heading: 'Check your', em: 'plan limits.', detail: '', h: 412, s: 0.5, d: 3.2, tr: 'slide' },
  { id: 'countdowns-habit', fallback: 'countdowns', ch: 'new06', label: 'Countdowns', heading: 'Countdowns', em: '& daily habits.', detail: 'Tick habits and track upcoming days.', h: 356, s: 0.5, d: 4.2, tr: 'slide' },
  { id: 'week', ch: 'new06', label: 'Week', heading: 'Week in', em: 'review.', detail: 'Focus minutes, tasks and playtime.', h: 356, s: 0.5, d: 4.0, tr: 'slide' },
  { id: 'room-pet', fallback: 'room', ch: 'new06', label: 'Room', heading: "Your mascot's", em: 'own room.', detail: 'Pet your mascot, build streaks and unlock accessories.', h: 356, s: 0.5, d: 4.5, tr: 'zoom-out' },
  { id: 'header-menu', ch: 'look', label: 'Quick actions', heading: 'Right-click', em: 'header menu.', detail: 'Jump to tabs, pin, or dock settings.', h: 260, s: 0.5, d: 3.5, tr: 'slide' },
  { id: 'popup', ch: 'look', label: 'Themed dialogs', heading: 'Mochi-themed', em: 'pop-ups.', detail: '', h: 0, s: 0.5, d: 4.0, tr: 'slide', sound: 'pop' },
  { id: 'settings', ch: 'look', label: 'Settings', heading: 'Organized', em: 'settings.', detail: 'Searchable preferences and system health.', h: 0, s: 0.5, d: 5.0, tr: 'slide' },
  { id: 'auto-hide', ch: 'look', label: 'Auto-hide', heading: 'Reveal the dock', em: 'at the top edge.', detail: '', h: 250, s: 0.3, d: 6.5, tr: 'slide' },
  { id: 'theme', ch: 'look', label: 'Themes', heading: 'Five themes,', em: 'crafted to match.', detail: '', h: 412, s: 1.0, d: 8.5, tr: 'slide', sound: 'pop' },
  { id: 'mascot', ch: 'look', label: 'Mascots', heading: 'Nine mascots', em: 'to choose from.', detail: '', h: 412, s: 1.0, d: 11.0, tr: 'slide', sound: 'pop' },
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

function cropFor(id, height, source, scale, compact) {
  if (id === 'taskbar' || id === 'settings' || id === 'popup') return [0, 0, source.width, source.height];
  if (id === 'gaming') {
    const width = Math.min(source.width, 740);
    return [Math.round((source.width - width) / 2), 0, width, Math.min(source.height, 300)];
  }
  const left = Math.round((compact ? 120 : 24) * scale - 10);
  const width = Math.min(source.width - left, Math.round((compact ? 440 : 632) * scale));
  return [left, 0, width, Math.min(source.height, Math.round(height * scale))];
}

function endCropFor(scene, baseCrop, source, scale) {
  if (scene.cropMode === 'hook') {
    return baseCrop;
  }
  if (scene.zoomTo === 'media-art') {
    const [bx, by, bw, bh] = baseCrop;
    return [bx + Math.round(14 * scale), by + Math.round(32 * scale), Math.round(bw * 0.72), Math.round(bh * 0.72)];
  }
  if (scene.zoomTo === 'room-mascot') {
    const [bx, by, bw, bh] = baseCrop;
    return [bx + Math.round(12 * scale), by + Math.round(38 * scale), Math.round(bw * 0.42), Math.round(bh * 0.72)];
  }
  return null;
}

function time(frames) {
  return (frames / fps).toFixed(6);
}

function replaceBlock(html, pattern, content) {
  if (!pattern.test(html)) throw new Error(`Composition template no longer matches ${pattern}`);
  return html.replace(pattern, (_, open, close) => `${open}\n${content.join('\n')}${close}`);
}

const available = new Set(await readdir(clips));
const layout = await readJson('promo-layout.json', null);
const legacyDesktop = ['hover', 'media', 'cpu-ready', 'stats']
  .map(id => `promo-${id}.mp4`).find(name => available.has(name));
const scale = layout?.scale ?? (legacyDesktop && probe(join(clips, legacyDesktop)).width >= 820 ? 1.25 : 1);
const trims = await readJson('promo-trims.json', {});
const taskbarNames = await readJson('promo-taskbar.json', []);

await mkdir(assets, { recursive: true });
const stagedClips = new Set();
const windows = [];
const captions = [];
const audioEls = [];
const chapterCues = [];
const missing = [];
let elapsed = 0;
let lastChapter = null;

let sfxIndex = 0;
let lastAudioEnd = -1;
function pushSound(kind, startSec, track = 3) {
  const spec = {
    tick: { file: 'tick.wav', dur: 0.05, vol: 0.28 },
    pop: { file: 'pop.wav', dur: 0.16, vol: 0.34 },
    love: { file: 'love.wav', dur: 0.35, vol: 0.40 },
  }[kind];
  if (!spec) return;
  if (track === 3 && startSec < lastAudioEnd + 0.02) return;
  if (track === 3) lastAudioEnd = startSec + spec.dur;
  sfxIndex += 1;
  audioEls.push(`        <audio id="sfx-${sfxIndex}" class="clip" src="assets/${spec.file}" data-start="${startSec.toFixed(6)}" data-duration="${spec.dur}" data-volume="${spec.vol}" data-track-index="${track}"></audio>`);
}

const list = format === 'short' ? shortScenes : tourScenes;
for (const scene of list) {
  let activeId = scene.id;
  let sourceName = `promo-${activeId}.mp4`;

  if (activeId === 'taskbar') {
    if (!taskbarNames.length || taskbarNames.some(n => !available.has(n))) {
      missing.push(activeId);
      continue;
    }
    if (!stagedClips.has(sourceName)) {
      await stageTaskbar(taskbarNames, join(assets, sourceName));
      stagedClips.add(sourceName);
    }
  } else {
    if (!available.has(sourceName) && scene.fallback && available.has(`promo-${scene.fallback}.mp4`)) {
      activeId = scene.fallback;
      sourceName = `promo-${activeId}.mp4`;
    }
    if (!available.has(sourceName)) {
      missing.push(scene.id);
      continue;
    }
    if (!stagedClips.has(sourceName)) {
      await copyFile(join(clips, sourceName), join(assets, sourceName));
      stagedClips.add(sourceName);
    }
  }

  const target = join(assets, sourceName);
  const source = probe(target);
  const trim = trims[activeId] ?? {};
  const speed = scene.speed ?? 1;
  const start = trim.start ?? scene.s;
  const desiredDuration = trim.duration ?? scene.d;
  const inPoint = Math.round(start * fps);
  const maxOutFrames = Math.floor(((source.duration - start) / speed) * fps);
  const duration = Math.min(maxOutFrames, Math.round(desiredDuration * fps));
  if (duration <= 0) continue;

  const baseCrop = cropFor(activeId, scene.h, source, scale, scene.compact);
  let startCrop = baseCrop;
  let endCrop = endCropFor(scene, baseCrop, source, scale);
  if (scene.cropMode === 'hook') {
    startCrop = [baseCrop[0] + Math.round(140 * scale), 0, Math.round(baseCrop[2] * 0.55), Math.round(80 * scale)];
    endCrop = baseCrop;
  }

  const chapter = chapters[scene.ch];
  let chapterPopped = false;
  if (scene.ch !== lastChapter) {
    chapterCues.push({ start: Number(time(elapsed)), title: chapter.title, glow: chapter.glow, accent: chapter.accent });
    if (elapsed > 0 && (scene.ch === 'new06' || scene.ch === 'look')) {
      pushSound('pop', elapsed / fps);
      chapterPopped = true;
    }
    lastChapter = scene.ch;
  }

  const cropEndAttr = endCrop ? ` data-crop-end="${endCrop.join(' ')}"` : '';
  const speedAttr = speed !== 1 ? ` data-playback-rate="${speed}"` : '';
  windows.push(`          <div class="window" data-crop="${startCrop.join(' ')}"${cropEndAttr} data-source="${source.width} ${source.height}" data-transition="${scene.tr || 'cut'}">
            <video id="${scene.id}" class="clip" src="assets/${sourceName}" data-start="${time(elapsed)}" data-duration="${time(duration)}" data-track-index="1" data-media-start="${time(inPoint)}"${speedAttr} muted playsinline></video>
          </div>`);

  const detailHtml = scene.detail ? `\n          <span class="detail">${scene.detail}</span>` : '';
  captions.push(`          <section id="caption-${scene.id}" class="clip caption" data-start="${time(elapsed)}" data-duration="${time(duration)}" data-track-index="2">
            <span class="label">${scene.label}</span><span class="heading">${scene.heading}<br><em>${scene.em}</em></span>${detailHtml}
          </section>`);

  // Audio events from .events.json, or fallback cues
  const events = await readJson(`promo-${activeId}.events.json`, null);
  let placedFromEvents = false;
  if (Array.isArray(events) && events.length > 0) {
    for (const ev of events) {
      const rel = (ev.t - start) / speed;
      if (rel >= 0 && rel < duration / fps) {
        const kind = ev.kind === 'pet' ? 'love' : (ev.kind === 'theme' || ev.kind === 'mascot' || ev.kind === 'hover' ? 'pop' : 'tick');
        pushSound(kind, elapsed / fps + rel);
        placedFromEvents = true;
      }
    }
  }
  if (!placedFromEvents && !chapterPopped) {
    if (scene.sound) pushSound(scene.sound, elapsed / fps + 0.15);
    else if (activeId === 'room') pushSound('love', elapsed / fps + 0.35);
    else if (elapsed > 0) pushSound('tick', elapsed / fps);
  }

  elapsed += duration;
}

if (!elapsed) throw new Error(`No promo footage found in ${clips}.`);

const width = format === 'short' ? (isDraft ? 540 : 1080) : (isDraft ? 960 : 1920);
const height = format === 'short' ? (isDraft ? 960 : 1920) : (isDraft ? 540 : 1080);
const frameWidth = format === 'short' ? 940 : 1096;

let html = await readFile(join(template, 'index.html'), 'utf8');
html = replaceBlock(html, /(<div class="mat">)[\s\S]*?(\r?\n {8}<\/div>)/, windows);
html = replaceBlock(html, /(<div class="captions">)[\s\S]*?(\r?\n {8}<\/div>)/, captions);
html = replaceBlock(html, /(<div class="audio-layer"[^>]*>)[\s\S]*?(\r?\n {6}<\/div>)/, audioEls);
html = html
  .replace(/class="format-short"/, `class="format-${format}"`)
  .replace(/data-composition-id="[^"]+" data-start="0" data-duration="[^"]+" data-width="[^"]+" data-height="[^"]+" data-fps="30" data-frame-width="[^"]+"/,
    `data-composition-id="mochidock-v3-${format}" data-start="0" data-duration="${time(elapsed + outroFrames)}" data-width="${width}" data-height="${height}" data-fps="30" data-frame-width="${frameWidth}"`)
  .replace('<main ', `<main data-chapters='${JSON.stringify(chapterCues)}' `)
  .replace(/(id="end-card"[^>]*?data-start=")[^"]+(" data-duration=")[^"]+"/,
    (_m, before, between) => `${before}${time(elapsed)}${between}${time(outroFrames)}"`);

let css = await readFile(join(template, 'style.css'), 'utf8');
if (isDraft) {
  css = `:root { --canvas-scale: 0.5; }\n${css}`;
}

await Promise.all([
  writeFile(join(output, 'style.css'), css),
  copyFile(join(template, 'timeline.js'), join(output, 'timeline.js')),
  copyFile(join(publicAssets, 'mochi-icon.png'), join(assets, 'mochi-icon.png')),
  copyFile(join(publicAssets, 'fonts/Quicksand-Bold.ttf'), join(assets, 'Quicksand-Bold.ttf')),
  copyFile(join(publicAssets, 'fonts/Quicksand-SemiBold.ttf'), join(assets, 'Quicksand-SemiBold.ttf')),
  copyFile(join(sharedAssets, 'tick.wav'), join(assets, 'tick.wav')),
  copyFile(join(sharedAssets, 'pop.wav'), join(assets, 'pop.wav')),
  copyFile(join(sharedAssets, 'love.wav'), join(assets, 'love.wav')),
  copyFile(join(project, 'node_modules/gsap/dist/gsap.min.js'), join(assets, 'gsap.min.js')),
]);
await writeFile(join(output, 'index.html'), html);
if (missing.length) console.warn(`Missing footage (omitted): ${missing.join(', ')}`);
console.log(`Prepared v3-${format}${isDraft ? ' (draft)' : ''}: ${windows.length} scenes, ${(elapsed / fps + outroFrames / fps).toFixed(1)}s at ${output}`);
