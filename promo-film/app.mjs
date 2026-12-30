// What the videos say about MochiDock.
import { mkdirSync, mkdtempSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

export const promo = fileURLToPath(new URL("./", import.meta.url));
export const sound = process.argv.find((word) => word.startsWith("--sound="))?.slice(8) ?? "mochi";
/** With --ja the captions and the end card are Japanese. The app itself is only in English, so the scenes are the same. */
export const japanese = process.argv.includes("--ja");
export const product = {
  id: "mochidock", name: "MochiDock", icon: "mochi.png", sound, // one of the sets in sounds.mjs
  line: "A little dock at the top<br>of your Windows screen.", more: "Free and open source.", link: "github.com/sleepisfun17/MochiDock",
};
if (japanese) Object.assign(product, { line: "Windowsの画面上部に置く<br>小さなドック。", more: "無料・オープンソース。<br>アプリの表示は英語です。" });
export function newRun() {
  mkdirSync(join(promo, ".work"), { recursive: true });
  return mkdtempSync(join(promo, ".work/run-"));
}
