/**
 * ux-scrollcheck.mjs — assert the browser window itself does not scroll.
 *
 * House rule: the window scrollbar is a last resort. Long content scrolls
 * inside its own container so the app shell stays put. This measures
 * document scroll height against the viewport on every page at a laptop
 * viewport and fails on any page that overflows the window.
 *
 *   node scripts/ux-scrollcheck.mjs [port] [width] [height]
 */
import { spawn } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const PORT = process.argv[2] || "5099";
const W = Number(process.argv[3] || 1280);
const H = Number(process.argv[4] || 800);
const BASE = `http://localhost:${PORT}`;
const CDP = 9337;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const profile = mkdtempSync(join(tmpdir(), "nn-scroll-"));

const chrome = spawn("chromium", [
  "--headless=new", "--disable-gpu", "--no-sandbox", "--no-first-run",
  `--remote-debugging-port=${CDP}`, `--user-data-dir=${profile}`,
  `--window-size=${W},${H}`, "about:blank",
], { stdio: "ignore" });

let targets;
for (let i = 0; i < 60; i++) {
  try { targets = await (await fetch(`http://127.0.0.1:${CDP}/json/list`)).json(); if (targets?.length) break; } catch {}
  await sleep(250);
}
const page = targets.find((t) => t.type === "page");
const ws = new WebSocket(page.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener("open", r, { once: true }));

let id = 0; const pending = new Map();
ws.addEventListener("message", (e) => {
  const m = JSON.parse(e.data);
  if (m.id && pending.has(m.id)) {
    const p = pending.get(m.id); pending.delete(m.id);
    m.error ? p.reject(new Error(JSON.stringify(m.error))) : p.resolve(m.result);
  }
});
const send = (method, params = {}) => {
  const i = ++id;
  return new Promise((res, rej) => { pending.set(i, { resolve: res, reject: rej });
    ws.send(JSON.stringify({ id: i, method, params })); });
};
// CDP Runtime.evaluate over string literals authored in this file only.
const js = async (expression) =>
  (await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })).result?.value;

await send("Page.enable"); await send("Runtime.enable");

await send("Page.navigate", { url: `${BASE}/mock/signin-as?displayName=carey&returnUrl=/games` });
await sleep(3500);

const gid = await js(`(()=>{const a=[...document.querySelectorAll('a[href*="/play"]')]
  .map(x=>x.getAttribute('href')).find(h=>/\\/games\\/[0-9a-f-]{36}\\/play/.test(h));
  return a?a.match(/[0-9a-f-]{36}/)[0]:null})()`);

const pages = [
  ["/", "Home"],
  ["/play", "Play"],
  ["/games", "History"],
  ["/stats/me", "My stats"],
  ["/stats", "Leaderboard"],
  ["/players/me", "Profile"],
  ["/communities", "Communities"],
  ["/friends", "Friends"],
  ["/venues", "Venues"],
];
if (gid) pages.push([`/games/${gid}/play`, "Scoring"]);

console.log(`\nWindow-scroll check @ ${W}x${H}\n${"=".repeat(52)}`);
let bad = 0;
for (const [path, label] of pages) {
  await send("Page.navigate", { url: `${BASE}${path}` });
  await sleep(1800);
  const m = await js(`({
    doc: document.documentElement.scrollHeight,
    vh: window.innerHeight,
    bodyOverflowY: getComputedStyle(document.body).overflowY
  })`);
  const over = m.doc - m.vh;
  const ok = over <= 2;   // sub-pixel rounding tolerance
  if (!ok) bad++;
  console.log(`  ${ok ? "PASS" : "FAIL"}  ${label.padEnd(13)} doc ${String(m.doc).padStart(5)}px  vh ${m.vh}px  ${ok ? "" : `overflow +${over}px`}`);
}

ws.close(); chrome.kill("SIGKILL");
try { rmSync(profile, { recursive: true, force: true }); } catch {}
console.log("=".repeat(52));
console.log(bad === 0 ? "no page scrolls the window" : `${bad} page(s) scroll the window`);
process.exit(bad === 0 ? 0 : 1);
