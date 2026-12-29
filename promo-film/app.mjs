// What the videos say about MochiDock.
import { mkdirSync, mkdtempSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

export const promo = fileURLToPath(new URL("./", import.meta.url));
export const sound = process.argv.find((word) => word.startsWith("--sound="))?.slice(8) ?? "mochi";
export const product = {
  id: "mochidock", name: "MochiDock", icon: "mochi.png", sound, // one of the sets in sounds.mjs
  line: "A little dock at the top<br>of your Windows screen.", more: "Free and open source.", link: "github.com/sleepisfun17/MochiDock",
};
export function newRun() {
  mkdirSync(join(promo, ".work"), { recursive: true });
  return mkdtempSync(join(promo, ".work/run-"));
}
