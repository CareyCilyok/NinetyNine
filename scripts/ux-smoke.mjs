/**
 * ux-smoke.mjs — drive the real UI in a real browser and assert it BEHAVES.
 *
 * Screenshots prove a screen renders. They prove nothing about whether
 * tapping a ball scores a point. This drives Chromium over the DevTools
 * Protocol using only Node built-ins (global WebSocket, Node 21+), boots the
 * Blazor circuit for real, clicks real controls, and reads the DOM back.
 *
 *   node scripts/ux-smoke.mjs [port]
 *
 * Requires the app running in Development (uses /mock/signin-as) and a
 * chromium/chrome on PATH. Exits non-zero on the first failed assertion.
 */

import { spawn } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const PORT = process.argv[2] || "5099";
const BASE = `http://localhost:${PORT}`;
const PLAYER = process.env.UX_SMOKE_PLAYER || "carey";
const CDP_PORT = 9333;

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

let passed = 0;
const failures = [];

function check(label, ok, detail = "") {
  if (ok) {
    passed++;
    console.log(`  PASS  ${label}`);
  } else {
    failures.push(`${label}${detail ? ` — ${detail}` : ""}`);
    console.log(`  FAIL  ${label}${detail ? ` — ${detail}` : ""}`);
  }
}

// ── CDP plumbing ───────────────────────────────────────────────────────────

class Cdp {
  constructor(ws) {
    this.ws = ws;
    this.id = 0;
    this.pending = new Map();
    ws.addEventListener("message", (e) => {
      const msg = JSON.parse(e.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        msg.error ? reject(new Error(JSON.stringify(msg.error))) : resolve(msg.result);
      }
    });
  }

  send(method, params = {}) {
    const id = ++this.id;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify({ id, method, params }));
      setTimeout(() => {
        if (this.pending.has(id)) {
          this.pending.delete(id);
          reject(new Error(`CDP timeout: ${method}`));
        }
      }, 30000);
    });
  }

  /** Evaluate an expression in the page and return its JSON value. */
  async eval(expression) {
    const r = await this.send("Runtime.evaluate", {
      expression,
      returnByValue: true,
      awaitPromise: true,
    });
    if (r.exceptionDetails) {
      throw new Error(r.exceptionDetails.exception?.description || "eval threw");
    }
    return r.result.value;
  }

  async goto(url) {
    await this.send("Page.navigate", { url });
    await this.waitFor(() => this.eval("document.readyState === 'complete'"), 20000);
  }

  async waitFor(fn, timeoutMs = 15000, everyMs = 150) {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      try {
        if (await fn()) return true;
      } catch { /* page mid-navigation */ }
      await sleep(everyMs);
    }
    return false;
  }
}

async function cdpTargets() {
  const res = await fetch(`http://127.0.0.1:${CDP_PORT}/json/list`);
  return res.json();
}

// ── Run ────────────────────────────────────────────────────────────────────

const profile = mkdtempSync(join(tmpdir(), "nn-smoke-"));
let chrome;

function launchChromium() {
  const bin = ["chromium", "chromium-browser", "google-chrome", "google-chrome-stable"];
  for (const b of bin) {
    try {
      const p = spawn(b, [
        "--headless=new",
        "--disable-gpu",
        "--no-sandbox",
        "--no-first-run",
        `--remote-debugging-port=${CDP_PORT}`,
        `--user-data-dir=${profile}`,
        "--window-size=390,844",
        "about:blank",
      ], { stdio: "ignore" });
      return p;
    } catch { /* try next */ }
  }
  throw new Error("no chromium on PATH");
}

async function main() {
  const health = await fetch(`${BASE}/healthz`).catch(() => null);
  if (!health || !health.ok) {
    console.error(`error: nothing healthy on ${BASE} — start the app first`);
    process.exit(1);
  }

  chrome = launchChromium();

  let targets;
  for (let i = 0; i < 60; i++) {
    try { targets = await cdpTargets(); if (targets?.length) break; } catch { /* not up */ }
    await sleep(250);
  }
  if (!targets?.length) throw new Error("chromium devtools never came up");

  const page = targets.find((t) => t.type === "page");
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => {
    ws.addEventListener("open", res, { once: true });
    ws.addEventListener("error", rej, { once: true });
  });

  const cdp = new Cdp(ws);
  await cdp.send("Page.enable");
  await cdp.send("Runtime.enable");

  console.log(`\nNinetyNine UX smoke — real browser, real circuit\n${"=".repeat(48)}`);

  // ── Sign in ──────────────────────────────────────────────────────────────
  await cdp.goto(`${BASE}/mock/signin-as?displayName=${PLAYER}&returnUrl=/games`);
  const signedIn = await cdp.waitFor(
    () => cdp.eval(`!!document.querySelector('.nn-nav')`), 15000);
  check("signs in and reaches an authenticated page", signedIn);

  // ── Find an in-progress game ─────────────────────────────────────────────
  const gid = await cdp.eval(`
    (() => {
      const a = [...document.querySelectorAll('a[href*="/play"]')]
        .map(x => x.getAttribute('href'))
        .find(h => /\\/games\\/[0-9a-f-]{36}\\/play/.test(h));
      return a ? a.match(/[0-9a-f-]{36}/)[0] : null;
    })()`);
  check("finds an in-progress game to score", !!gid, gid ? `game ${gid}` : "none found");
  if (!gid) throw new Error("no in-progress game");

  // ── Scoring page: wait for the Blazor circuit ────────────────────────────
  await cdp.goto(`${BASE}/games/${gid}/play`);

  const rackUp = await cdp.waitFor(
    () => cdp.eval(`document.querySelectorAll('.nn-rack__ball').length === 9`), 20000);
  check("portrait rack renders all nine balls", rackUp);

  // Blazor needs the circuit connected before @onclick does anything. The
  // reconnect modal is hidden and blazor-error-ui empty when healthy.
  const circuit = await cdp.waitFor(async () => {
    return await cdp.eval(`
      (() => {
        const b = document.querySelector('#components-reconnect-modal');
        const shown = b && getComputedStyle(b).display !== 'none';
        return !shown && !!window.Blazor;
      })()`);
  }, 25000);
  check("Blazor circuit is connected", circuit);

  const readPending = () => cdp.eval(`
    (document.querySelector('.nn-turn-callout__finish')?.textContent || '')
      .replace(/\\s+/g, ' ').trim()`);

  const before = await readPending();
  check("Finish button starts at 'no score'", /no score/i.test(before), before);

  // ── Click ball 3 ─────────────────────────────────────────────────────────
  await cdp.eval(`document.querySelectorAll('.nn-rack__ball')[2].click()`);
  const after3 = await cdp.waitFor(
    async () => /\+1/.test(await readPending()), 12000) ? await readPending() : await readPending();
  check("tapping ball 3 scores +1", /\+1/.test(after3), after3);

  const pressed3 = await cdp.eval(
    `document.querySelectorAll('.nn-rack__ball')[2].getAttribute('aria-pressed')`);
  check("ball 3 reports aria-pressed=true", pressed3 === "true", `got ${pressed3}`);

  // ── Click the 9 — must score 2, not 1 ────────────────────────────────────
  await cdp.eval(`document.querySelectorAll('.nn-rack__ball')[8].click()`);
  const after9 = await cdp.waitFor(
    async () => /\+3/.test(await readPending()), 12000) ? await readPending() : await readPending();
  check("the 9-ball scores 2, not 1 (total now +3)", /\+3/.test(after9), after9);

  // ── Break bonus ──────────────────────────────────────────────────────────
  await cdp.eval(`document.querySelector('.nn-rack__break').click()`);
  const afterBreak = await cdp.waitFor(
    async () => /\+4/.test(await readPending()), 12000) ? await readPending() : await readPending();
  check("break bonus adds 1 (total now +4)", /\+4/.test(afterBreak), afterBreak);

  // ── Clear ────────────────────────────────────────────────────────────────
  await cdp.eval(`document.querySelectorAll('.nn-rack__action')[0].click()`);
  const afterClear = await cdp.waitFor(
    async () => /no score/i.test(await readPending()), 12000) ? await readPending() : await readPending();
  check("Clear resets the buffer to no score", /no score/i.test(afterClear), afterClear);

  // ── Commit a frame and confirm the game advanced ─────────────────────────
  const frameBefore = await cdp.eval(
    `(document.querySelector('.nn-turn-callout__headline')?.textContent || '').trim()`);
  await cdp.eval(`document.querySelectorAll('.nn-rack__ball')[0].click()`);
  await sleep(400);
  await cdp.eval(`document.querySelector('.nn-turn-callout__finish').click()`);

  const advanced = await cdp.waitFor(async () => {
    const now = await cdp.eval(
      `(document.querySelector('.nn-turn-callout__headline')?.textContent || '').trim()`);
    return now && now !== frameBefore;
  }, 15000);
  const frameAfter = await cdp.eval(
    `(document.querySelector('.nn-turn-callout__headline')?.textContent || '').trim()`);
  check("Finish commits and advances the frame", advanced,
        `${frameBefore} -> ${frameAfter}`);

  // ── Undo ─────────────────────────────────────────────────────────────────
  const undoLabel = await cdp.eval(`
    ([...document.querySelectorAll('.nn-turn-callout__scratch')]
      .map(b => b.textContent.replace(/\\s+/g,' ').trim())
      .find(t => /^Undo/.test(t)) || '')`);
  check("Undo control is present", /^Undo frame \d+$/.test(undoLabel), undoLabel);

  if (/^Undo frame \d+$/.test(undoLabel)) {
    await cdp.eval(`
      [...document.querySelectorAll('.nn-turn-callout__scratch')]
        .find(b => /^Undo/.test(b.textContent.trim())).click()`);
    const rewound = await cdp.waitFor(async () => {
      const now = await cdp.eval(
        `(document.querySelector('.nn-turn-callout__headline')?.textContent || '').trim()`);
      return now === frameBefore;
    }, 15000);
    const nowLabel = await cdp.eval(
      `(document.querySelector('.nn-turn-callout__headline')?.textContent || '').trim()`);
    check("Undo rewinds to the previous frame", rewound,
          `${frameAfter} -> ${nowLabel} (wanted ${frameBefore})`);
  }

  ws.close();
}

try {
  await main();
} catch (err) {
  failures.push(`fatal: ${err.message}`);
  console.log(`  FAIL  fatal — ${err.message}`);
} finally {
  if (chrome) chrome.kill("SIGKILL");
  try { rmSync(profile, { recursive: true, force: true }); } catch { /* best effort */ }
}

console.log("=".repeat(48));
console.log(`${passed} passed, ${failures.length} failed`);
if (failures.length) {
  console.log("\nFailures:");
  for (const f of failures) console.log(`  - ${f}`);
  process.exit(1);
}
