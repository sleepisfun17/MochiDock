// Makes MochiDock's own sounds from sine waves and filtered noise: three sets to choose from. Usage: node sounds.mjs
import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { promo } from "./app.mjs";

const RATE = 44_100;
const PEAK = 0.9;
/** The last part fades out, so no sound ends in a click. */
const FADE = 0.012;

let seed = 7;
const noise = () => {
  seed = (seed * 1_664_525 + 1_013_904_223) % 4_294_967_296;
  return seed / 2_147_483_648 - 1;
};
/** Noise through a band-pass filter. `hz` and `level` get how far along the sound is (0 to 1) and the seconds so far. */
function rustle(seconds, hz, width, level) {
  let low = 0, band = 0;
  return Float32Array.from({ length: Math.round(RATE * seconds) }, (_, i) => {
    const t = i / RATE;
    const f = 2 * Math.sin((Math.PI * hz(t / seconds)) / RATE);
    band += f * (noise() - low - band / width);
    low += f * band;
    return band * level(t / seconds, t);
  });
}
const swell = (part) => Math.sin(Math.PI * part ** 0.6) ** 2;
const tap = (length) => (_, t) => Math.exp(-t / length);
/** parts: [seconds from the start, volume, sound][] */
function mix(seconds, parts) {
  const out = new Float32Array(Math.round(RATE * seconds));
  for (const [at, volume, sound] of parts) sound.forEach((value, i) => { const k = Math.round(at * RATE) + i; if (k < out.length) out[k] += value * volume; });
  return out;
}
function save(name, sound) {
  const peak = sound.reduce((most, value) => Math.max(most, Math.abs(value)), 0);
  const data = Buffer.alloc(44 + sound.length * 2);
  data.write("RIFF", 0); data.writeUInt32LE(36 + sound.length * 2, 4); data.write("WAVEfmt ", 8);
  data.writeUInt32LE(16, 16); data.writeUInt16LE(1, 20); data.writeUInt16LE(1, 22);
  data.writeUInt32LE(RATE, 24); data.writeUInt32LE(RATE * 2, 28); data.writeUInt16LE(2, 32); data.writeUInt16LE(16, 34);
  data.write("data", 36); data.writeUInt32LE(sound.length * 2, 40);
  sound.forEach((value, i) => data.writeInt16LE(Math.round((value / peak) * PEAK * Math.min(1, (sound.length - 1 - i) / (FADE * RATE)) * 32_767), 44 + i * 2));
  mkdirSync(join(promo, "video/assets", name, ".."), { recursive: true });
  writeFileSync(join(promo, "video/assets", `${name}.wav`), data);
  console.log(`${name}: ${(sound.length / RATE).toFixed(2)}s`);
}

/** A tone that starts softly and rings out. `hz` gets the seconds so far; `ring` is how long it rings; `over` adds overtones. */
function tone(seconds, hz, ring, over = [], attack = 0.004) {
  let phase = 0;
  return Float32Array.from({ length: Math.round(RATE * seconds) }, (_, i) => {
    const t = i / RATE;
    phase += (2 * Math.PI * (typeof hz === "number" ? hz : hz(t))) / RATE;
    const wave = Math.sin(phase) + over.reduce((sum, [times, level]) => sum + level * Math.sin(phase * times) * Math.exp(-t * times / ring), 0);
    return wave * Math.min(1, t / attack, (seconds - t) / Math.min(0.12, seconds / 3)) * Math.exp(-t / ring);
  });
}

/** A note that drops from `times` its pitch in the first moments, like something soft being pressed. */
const press = (seconds, hz, times, drop, ring, over = [], attack = 0.004) => tone(seconds, (t) => hz * (1 + (times - 1) * Math.exp(-t / drop)), ring, over, attack);

// "mochi": soft, round and a little squishy.
save("mochi/tap", press(0.12, 420, 1.7, 0.014, 0.03));
save("mochi/key", press(0.06, 610, 1.4, 0.008, 0.012));
save("mochi/enter", mix(0.3, [[0, 0.8, press(0.14, 440, 0.7, 0.02, 0.04)], [0.08, 1, press(0.2, 660, 0.75, 0.02, 0.05)]]));
save("mochi/look", press(0.3, 520, 0.62, 0.035, 0.07));
save("mochi/page", press(0.4, 300, 0.7, 0.06, 0.08, [], 0.02));
save("mochi/alert", mix(0.9, [[0, 1, press(0.3, 587, 0.72, 0.022, 0.09, [[2, 0.1]])], [0.17, 0.95, press(0.6, 784, 0.75, 0.022, 0.14, [[2, 0.1]])]]));
save("mochi/end", mix(1.6, [[0, 0.8, press(0.5, 392, 0.75, 0.025, 0.12)], [0.13, 0.85, press(0.6, 523, 0.75, 0.025, 0.14)], [0.26, 0.9, press(1.2, 659, 0.78, 0.025, 0.28, [[2, 0.08]])]]));

// "kalimba": small plucked metal tines, warm and ringing.
const tine = (seconds, hz, ring) => tone(seconds, hz, ring, [[2, 0.14], [5.4, 0.22]], 0.002);
save("kalimba/tap", tine(0.12, 784, 0.035));
save("kalimba/key", tine(0.06, 1175, 0.012));
save("kalimba/enter", mix(0.3, [[0, 0.8, tine(0.25, 587, 0.07)], [0.07, 1, tine(0.22, 880, 0.08)]]));
save("kalimba/look", tine(0.3, 698, 0.09));
save("kalimba/page", mix(0.4, [[0, 1, tine(0.4, 392, 0.1)]]));
save("kalimba/alert", mix(0.9, [[0, 1, tine(0.6, 659, 0.17)], [0.15, 0.85, tine(0.7, 988, 0.2)]]));
save("kalimba/end", mix(1.6, [[0, 0.8, tine(1.2, 392, 0.3)], [0.11, 0.75, tine(1.2, 494, 0.3)], [0.22, 0.75, tine(1.2, 587, 0.32)], [0.33, 0.85, tine(1.25, 784, 0.36)]]));

// "wood": dry little knocks on hollow wood.
const knock = (hz, ring = 0.022) => mix(0.2, [[0, 1, press(0.2, hz, 1.25, 0.006, ring, [[2.6, 0.3]], 0.001)], [0, 0.35, rustle(0.03, () => hz * 2.4, 2, tap(0.004))]]);
save("wood/tap", knock(620).slice(0, RATE * 0.12));
save("wood/key", knock(980, 0.009).slice(0, RATE * 0.06));
save("wood/enter", mix(0.3, [[0, 0.75, knock(520)], [0.085, 1, knock(740)]]));
save("wood/look", mix(0.3, [[0, 1, knock(560, 0.035)]]));
save("wood/page", mix(0.4, [[0, 1, knock(330, 0.045)]]));
save("wood/alert", mix(0.9, [[0, 1, knock(660, 0.04)], [0.13, 0.7, knock(660, 0.03)], [0.3, 1, knock(880, 0.05)]]));
save("wood/end", mix(1.6, [[0, 0.8, knock(440, 0.045)], [0.14, 0.8, knock(554, 0.045)], [0.28, 1, knock(660, 0.07)], [0.3, 0.25, tone(1.2, 330, 0.25, [], 0.05)]]));
