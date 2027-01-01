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
// A port, or a whole address such as https://localhost:8443.
const BASE = PORT.startsWith("http") ? PORT : `http://localhost:${PORT}`;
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
        "--headless=new", ...(BASE.startsWith("https://localhost") ? ["--ignore-certificate-errors"] : []),
        "--disable-gpu",
        "--no-sandbox",
        "--no-first-run",
        // A made-up camera, allowed without asking, for the camera checks.
        // Muted at the speakers only: the made-up microphone beeps, and the sound checks turn it on.
        "--mute-audio",
        "--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", "--autoplay-policy=no-user-gesture-required",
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

  // ── Start a fresh standard practice game ────────────────────────────────
  // The run owns its game: picking "whatever is in progress" breaks as soon
  // as that game is an Efren one (where Scratch ends the frame) or sits on
  // frame 9. The game is abandoned again at the end.
  await cdp.goto(`${BASE}/play`);
  const startReady = await cdp.waitFor(
    () => cdp.eval(`!!document.querySelector('.nn-start__go') && !!window.Blazor`), 20000);
  check("start page offers one-tap practice", startReady);
  await sleep(1500); // let the circuit attach before clicking
  await cdp.eval(`(() => { const c = document.querySelector('.nn-start__check input'); if (c.checked) c.click(); })()`);
  await sleep(500);
  await cdp.eval(`document.querySelector('.nn-start__go').click()`);
  await cdp.waitFor(
    () => cdp.eval(`/\\/games\\/[0-9a-f-]{36}\\/play/.test(location.pathname)`), 15000);
  const gid = await cdp.eval(`(location.pathname.match(/[0-9a-f-]{36}/) || [null])[0]`);
  check("Start practice opens a new game on the scoring screen", !!gid, gid ? `game ${gid}` : "none");
  if (!gid) throw new Error("could not start a game");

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

  const text = (sel) => cdp.eval(
    `(document.querySelector(${JSON.stringify(sel)})?.textContent || '').replace(/\\s+/g, ' ').trim()`);
  const readPending = () => text('.nn-play__finish');
  const readFrame = () => text('.nn-play__frame');
  // The page is drawn twice: once as HTML, then again when its circuit takes over.
  const click = async (expr) => {
    await cdp.waitFor(() => cdp.eval(`!!(${expr})`), 5000);
    return cdp.eval(`(${expr}).click()`);
  };
  const until = async (re, read = readPending) => {
    await cdp.waitFor(async () => re.test(await read()), 12000);
    return read();
  };
  const ball = (n) => `document.querySelector('.nn-rack__ball[data-nn-key="${n}"]')`;
  const pressed = (expr) => cdp.eval(`(${expr}).getAttribute('aria-pressed')`);

  // The whole screen must fit: on a phone the commit button is the thing
  // that used to be off-screen.
  const fits = () => cdp.eval(`
    (() => {
      const r = document.querySelector('.nn-play__finish').getBoundingClientRect();
      const b9 = ${ball(9)}.getBoundingClientRect();
      return r.top >= 0 && r.bottom <= innerHeight && b9.bottom <= r.top && b9.height >= 44;
    })()`);
  check("phone: rack and Finish fit the viewport without scrolling", await fits());

  // ── Before the break (feedback 003): the balls tapped are the balls made
  //    on the break, and the bottom bar is Scratch and Break. ─────────────
  const before = await readPending();
  check("before the break, the button is Break, and an untouched break is dry", /^Break dry$/.test(before), before);
  check("before the break, there is no break row", !(await cdp.eval(`!!document.querySelector('.nn-rack__break')`)));

  await click(ball(3));
  const after3 = await until(/1 down/);
  check("a ball tapped before the break is made on it (1 down, +1)", /1 down · \+1/.test(after3), after3);
  check("ball 3 reports aria-pressed=true", (await pressed(ball(3))) === "true");
  await click(ball(9));
  check("a second ball is a second on the break, for the same point", /2 down · \+1/.test(await until(/2 down/)));

  const frameBefore = await readFrame();
  await click(`document.querySelector('.nn-play__scratch')`);
  const afterScratch = await until(/scratch/);
  check("calling a scratch forfeits the bonus", /2 down, scratch · no bonus/.test(afterScratch), afterScratch);
  check("calling a scratch does not end the frame", (await readFrame()) === frameBefore, await readFrame());
  await click(`document.querySelector('.nn-play__scratch')`);
  check("taking the scratch back restores the bonus", /2 down · \+1/.test(await until(/2 down · /)));

  // ── Keyboard: "5" toggles ball 5 ─────────────────────────────────────────
  await cdp.eval(`document.dispatchEvent(new KeyboardEvent('keydown', { key: '5', bubbles: true }))`);
  const afterKey = await until(/3 down/);
  check("keyboard: pressing 5 taps ball 5 (3 down)", /3 down/.test(afterKey), afterKey);

  // ── A half-entered frame survives a reload (a locked phone), before the break ─
  await cdp.goto(`${BASE}/games/${gid}/play`);
  await cdp.waitFor(() => cdp.eval(`document.querySelectorAll('.nn-rack__ball').length === 9`), 20000);
  const restored = await until(/3 down/);
  check("a frame half-entered before the break comes back before the break", /^Break 3 down · \+1$/.test(restored), restored);

  // ── Break: the same button then finishes the frame ───────────────────────
  await cdp.eval(`document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }))`);
  const afterBreak = await until(/^Finish/);
  check("Enter takes the break: 3, 5 and the 9 with the bonus (+5)", /\+5/.test(afterBreak), afterBreak);
  check("after the break the balls stay tapped, and Clear and All nine are back",
        (await pressed(ball(9))) === "true" && await cdp.eval(`!!document.querySelector('.nn-rack__action[data-nn-key="c"]')`));
  await cdp.goto(`${BASE}/games/${gid}/play`);
  await cdp.waitFor(() => cdp.eval(`document.querySelectorAll('.nn-rack__ball').length === 9`), 20000);
  check("a frame half-entered after the break comes back after it", /^Finish.*\+5/.test(await until(/\+5/)));

  // ── Flag a problem: one tap, from the scoring screen, without leaving it ──
  // The dialog is static markup driven by feedback-capture.js (no circuit).
  await click(`document.querySelector('.nn-play__flag')`);
  const dialogOpen = await cdp.waitFor(
    () => cdp.eval(`document.getElementById('nn-feedback')?.open === true`), 5000);
  check("feedback: 'Flag a problem' opens the dialog on the scoring screen", dialogOpen);

  await cdp.eval(`document.dispatchEvent(new KeyboardEvent('keydown', { key: '6', bubbles: true }))`);
  await sleep(500);
  check("feedback: number keys do not pocket balls while the dialog is open",
        /\+5/.test(await readPending()), await readPending());

  await click(`[...document.querySelectorAll('.nn-feedback__choice')].find(b => /Score is wrong/.test(b.textContent))`);
  const savedShown = await cdp.waitFor(
    () => cdp.eval(`document.querySelector('[data-nn-feedback-saved]')?.hidden === false`), 8000);
  const flagName = await text('[data-nn-feedback-name]');
  check("feedback: one tap saves the flag and shows its number", savedShown && /^Feedback \d{3,}$/.test(flagName), flagName);

  const words = `smoke ${Date.now()} <b>not markup</b>`;
  await cdp.eval(`document.getElementById('nn-feedback-body').value = ${JSON.stringify(words)}`);
  await cdp.eval(`document.querySelector('[data-nn-feedback-words]').requestSubmit()`);
  const dialogClosed = await cdp.waitFor(
    () => cdp.eval(`document.getElementById('nn-feedback')?.open === false`), 8000);
  check("feedback: adding words closes the dialog", dialogClosed);
  check("feedback: the half-entered frame is untouched and the page did not change",
        /\+5/.test(await readPending()) && (await cdp.eval(`location.pathname`)) === `/games/${gid}/play`,
        await readPending());

  const flagNumber = Number(flagName.replace(/\D/g, ""));
  const flagPage = await cdp.eval(`fetch('/feedback/${flagNumber}').then(r => r.text())`);
  check("feedback: the item records the words as text, and the game it came from",
        flagPage.includes("smoke") && flagPage.includes("&lt;b&gt;not markup&lt;/b&gt;")
          && flagPage.includes(`/games/${gid}`) && flagPage.includes("Score is wrong"));
  // The snapshot of the moment: the unsaved entry (balls 3, 5 and 9) and the
  // frame being scored, shown to the triager only.
  const entryShown = /data-testid="feedback-entry"[^>]*>\s*balls 3, 5, 9/.test(flagPage);
  check("feedback: the unsaved frame entry is captured for the triager", entryShown,
        (flagPage.match(/data-testid="feedback-entry"[^>]*>([^<]*)/) || [])[1]?.trim() || "no snapshot");
  check("feedback: the snapshot names the frame being scored", /scoring frame \d/.test(flagPage));

  // ── Clear ────────────────────────────────────────────────────────────────
  await click(`document.querySelector('.nn-rack__action[data-nn-key="c"]')`);
  const afterClear = await until(/^Break dry$/);
  check("Clear goes back to before the break", /^Break dry$/.test(afterClear), afterClear);

  // ── Commit a frame and confirm the game advanced ─────────────────────────
  await click(`document.querySelector('.nn-play__finish')`);   // a dry break
  await until(/no score/i);
  await sleep(900); // past the double-tap guard
  await click(ball(1));
  await until(/\+1/);
  await click(ball(2));
  await until(/\+2/);
  await click(`document.querySelector('.nn-play__finish')`);

  const advanced = await cdp.waitFor(async () => {
    const now = await readFrame();
    return now && now !== frameBefore;
  }, 15000);
  const frameAfter = await readFrame();
  check("Finish commits and advances the frame", advanced, `${frameBefore} -> ${frameAfter}`);

  const saved = await text('.nn-play__msg--saved');
  check("a 'saved' message confirms the commit", /saved: \+2/.test(saved), saved);

  // ── Edit the frame just finished, from the score strip ───────────────────
  await click(`[...document.querySelectorAll('.nn-strip__cell--done')].pop()`);
  const editing = await until(/^Save frame \d+ · 2$/);
  check("tapping a finished frame opens it for editing with its balls",
        /^Save frame \d+ · 2$/.test(editing) && (await pressed(ball(2))) === "true", editing);
  await click(ball(3));
  await until(/· 3$/);
  await click(`document.querySelector('.nn-play__finish')`);
  const changed = await until(/changed to 3/, () => text('.nn-play__msg--saved'));
  check("saving the edit rewrites the frame", /changed to 3/.test(changed), changed);

  // ── Undo: reopens the previous frame with what was entered ───────────────
  const undoLabel = await text('.nn-play__secondary');
  check("Undo control is present", /^Undo \d+$/.test(undoLabel), undoLabel);

  if (/^Undo \d+$/.test(undoLabel)) {
    await click(`document.querySelector('.nn-play__secondary')`);
    const rewound = await cdp.waitFor(async () => (await readFrame()) === frameBefore, 15000);
    check("Undo rewinds to the previous frame", rewound,
          `${frameAfter} -> ${await readFrame()} (wanted ${frameBefore})`);
    const reopened = await until(/\+3/);
    check("Undo brings back the balls that were entered (+3)", /\+3/.test(reopened), reopened);

    // Leave the game as it was found.
    await click(`document.querySelector('.nn-rack__action[data-nn-key="c"]')`);
    await until(/^Break dry$/);
  }

  // ── Laptop: the same page at 1280x900 ────────────────────────────────────
  await cdp.send("Emulation.setDeviceMetricsOverride",
    { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
  await sleep(600);
  const laptop = await cdp.eval(`
    (() => {
      const hit = (el) => {
        const r = el.getBoundingClientRect();
        const top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
        return !!top && (top === el || el.contains(top));
      };
      const balls = [...document.querySelectorAll('.nn-rack__ball')];
      return balls.length === 9 && balls.every(hit) && hit(document.querySelector('.nn-play__finish'));
    })()`);
  check("laptop: all nine balls and Finish are on screen and clickable", laptop);
  // Times show on the player's own clock, not the server's UTC.
  const started = await cdp.eval(`[...document.querySelectorAll('.nn-play__facts div')].find(d => /Started/.test(d.innerText))?.querySelector('dd')?.innerText.trim() ?? ''`);
  const hours = await cdp.eval(`[0, 3600e3].map(ago => new Date(Date.now() - ago).toLocaleTimeString('en-US', { hour: 'numeric', hour12: true }))`);
  check("laptop: the game's start time is the player's own clock",
        hours.some(h => { const [hour, half] = h.split(' '); return new RegExp(`\\b${hour}:\\d\\d ${half}$`).test(started); }),
        `${started} vs ${hours.join(' / ')}`);

  // ── Clean up: abandon the game this run started ──────────────────────────
  await cdp.send("Emulation.clearDeviceMetricsOverride");
  await sleep(400);
  await cdp.eval(`document.querySelector('.nn-play__more').open = true`);
  await sleep(300);
  await cdp.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => /Abandon/.test(b.textContent)).click()`);
  await sleep(600);
  await cdp.eval(`document.querySelector('.nn-play__menu-danger').click()`);
  const abandoned = await cdp.waitFor(() => cdp.eval(`location.pathname === '/play'`), 10000);
  check("Abandon deletes the game and returns to the start page", abandoned);

  // ── Match play: two players alternating innings on one device ────────────
  // Same rack and commit bar as the solo screen, with a match board. Needs a
  // seeded friend to play against (the dev roster has them).
  await cdp.waitFor(
    () => cdp.eval(`!!document.querySelector('.nn-start__others') && !!window.Blazor`), 20000);
  await sleep(1500);
  await cdp.eval(`document.querySelector('.nn-start__others').open = true`);
  const opponent = await cdp.eval(`
    (() => {
      const s = document.querySelector('.nn-new-match-page__roster-select');
      if (!s || s.options.length < 2) return null;
      s.value = s.options[1].value;
      s.dispatchEvent(new Event('change', { bubbles: true }));
      return s.options[1].textContent.trim();
    })()`);
  check("match: a friend can be picked as an opponent", !!opponent, opponent || "no friends seeded");

  if (opponent) {
    await sleep(700);
    await click(`document.querySelector('.nn-new-match-page__actions button[type=submit]')`);
    await cdp.waitFor(
      () => cdp.eval(`/\\/matches\\/[0-9a-f-]{36}\\/play/.test(location.pathname)`), 15000);
    await cdp.waitFor(() => cdp.eval(`document.querySelectorAll('.nn-rack__ball').length === 9`), 20000);
    await sleep(1500);
    const matchPath = await cdp.eval(`location.pathname`);
    const me = await readFrame();

    check("match: the board shows a row for each player",
          (await cdp.eval(`document.querySelectorAll('.nn-board__row').length`)) === 2);
    check("match: rack and Finish fit the phone viewport", await fits());
    check("match: the turn starts with the break", /breaks dry$/.test(await readPending()), await readPending());

    await click(`document.querySelector('.nn-play__finish')`);   // a dry break
    await until(/no score/i);
    await sleep(900);
    await click(ball(1));
    await until(/\+1/);
    await click(ball(2));
    await until(/\+2/);
    await click(`document.querySelector('.nn-play__finish')`);
    const handedOff = await cdp.waitFor(async () => (await readFrame()) === opponent, 12000);
    check("match: Finish hands the rack to the next player", handedOff,
          `${me} -> ${await readFrame()} (wanted ${opponent})`);
    const savedFor = await text('.nn-play__msg--saved');
    check("match: the saved line names who scored", savedFor.startsWith(`${me}: +2`), savedFor);

    // A half-entered inning survives a reload and comes back for the same player.
    await sleep(900);
    await click(`document.querySelector('.nn-play__finish')`);   // the next player's dry break
    await until(/no score/i);
    await click(ball(9));
    await until(/\+2/);
    await cdp.goto(`${BASE}${matchPath}`);
    await cdp.waitFor(() => cdp.eval(`document.querySelectorAll('.nn-rack__ball').length === 9`), 20000);
    const matchRestored = await until(/\+2/);
    check("match: a half-entered inning is restored for the right player",
          /\+2/.test(matchRestored) && (await readFrame()) === opponent, `${await readFrame()} | ${matchRestored}`);

    // Undo reopens the previous player's inning with what was entered.
    await click(`document.querySelector('.nn-play__secondary')`);
    const undone = await cdp.waitFor(async () => (await readFrame()) === me, 12000);
    check("match: Undo reopens the previous player's inning", undone, await readFrame());
    const undoneEntry = await until(/\+2/);
    check("match: ...with the balls that were entered",
          /\+2/.test(undoneEntry) && (await pressed(ball(2))) === "true", undoneEntry);

    // Correct the first player's frame while it is the second player's turn.
    await sleep(900);
    await click(`document.querySelector('.nn-play__finish')`);
    await cdp.waitFor(async () => (await readFrame()) === opponent, 12000);
    await sleep(900);
    await click(`document.querySelectorAll('.nn-board__head')[0]`);
    await sleep(600);
    await click(`document.querySelector('.nn-board__row--expanded .nn-strip__cell--done')`);
    const matchEditing = await until(/^Save .* · frame 1 · 2$/);
    check("match: another player's finished frame can be opened for editing",
          /^Save .* · frame 1 · 2$/.test(matchEditing), matchEditing);
    await click(ball(3));
    await until(/· 3$/);
    await click(`document.querySelector('.nn-play__finish')`);
    const matchChanged = await until(/changed to 3/, () => text('.nn-play__msg--saved'));
    check("match: the edit is saved and the turn does not move",
          /changed to 3/.test(matchChanged) && (await readFrame()) === opponent,
          `${matchChanged} | ${await readFrame()}`);

    // Clean up: abandon the match this run started.
    await cdp.eval(`document.querySelector('.nn-play__more').open = true`);
    await sleep(300);
    await cdp.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => /Abandon/.test(b.textContent)).click()`);
    await sleep(600);
    await cdp.eval(`document.querySelector('.nn-play__menu-danger').click()`);
    const matchAbandoned = await cdp.waitFor(() => cdp.eval(`location.pathname === '/play'`), 10000);
    check("match: Abandon ends the match and returns to the start page", matchAbandoned);
  }

  await sweatChecks(cdp);
  await formChecks(cdp);
  await boardChecks(cdp);
  await notificationChecks(cdp);
  await communityChecks(cdp);
  await signedOutChecks(cdp);
  await adminChecks(cdp);
  await overlayChecks(cdp);
  await emailChecks(cdp);
  await raceChecks(cdp);
  await countChecks(cdp);
  await aheadChecks(cdp);
  await rotationChecks(cdp);
  await sixtyOneChecks(cdp);
  await breakChecks(cdp);
  await straightPoolChecks(cdp);
  await drillChecks(cdp);
  await runoutChecks(cdp);
  await switchChecks(cdp);
  await tallyChecks(cdp);
  await examChecks(cdp);
  await avatarChecks(cdp);
  await raceSweatChecks(cdp);
  ws.close();
}

/** A page in a browser of its own, so a second player can be signed in. */
async function secondBrowser() {
  const { webSocketDebuggerUrl } = await (await fetch(`http://127.0.0.1:${CDP_PORT}/json/version`)).json();
  const open = async (url) => {
    const s = new WebSocket(url);
    await new Promise((res, rej) => {
      s.addEventListener("open", res, { once: true });
      s.addEventListener("error", rej, { once: true });
    });
    return new Cdp(s);
  };
  const browser = await open(webSocketDebuggerUrl);
  const { browserContextId } = await browser.send("Target.createBrowserContext");
  const { targetId } = await browser.send("Target.createTarget", { url: "about:blank", browserContextId });
  const page = await open(`ws://127.0.0.1:${CDP_PORT}/devtools/page/${targetId}`);
  await page.send("Page.enable");
  await page.send("Runtime.enable");
  return page;
}

/** 9-ball against the ghost, then against a friend. */
async function raceChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const text = (sel) => page.eval(`document.querySelector('${sel}')?.innerText ?? ''`);
  const until = (pattern, sel, ms = 8000) => page.waitFor(async () => pattern.test(await text(sel)), ms);
  const press = async (label) => {
    await sleep(800); // past the double-tap guard
    return page.eval(`(() => {
      const b = [...document.querySelectorAll('.nn-race button')].find(x => x.innerText.replace(/\\s+/g, ' ').trim() === ${JSON.stringify(label)});
      if (!b) return false;
      b.click();
      return true;
    })()`);
  };
  const tapBall = (n) => page.eval(`document.querySelectorAll('.nn-race__ball')[${n - 1}].click()`);
  const score = () => page.eval(`[...document.querySelectorAll('.nn-race__racks')].map(x => x.textContent).join('-')`);
  const scoreIs = (want, ms = 8000) => page.waitFor(async () => (await score()) === want, ms);

  const start = async (pick) => {
    await page.goto(`${BASE}/play`);
    await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
    await sleep(1500);
    if (pick) {
      await page.eval(`(() => {
        const s = document.querySelector('#race-opponent');
        s.value = [...s.options].find(o => o.text === ${JSON.stringify(pick)}).value;
        s.dispatchEvent(new Event('change', { bubbles: true }));
      })()`);
      await sleep(600);
    }
    await page.eval(`document.querySelector('.nn-start-race__go').click()`);
    const open = await until(/Game 1/, ".nn-play__frame", 15000);
    await sleep(1200);
    return open;
  };

  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  check("race: a ghost race starts from the Play page", await start());
  check("race: balls and buttons fit the phone without scrolling",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const t = document.querySelector('.nn-race__entry'); return r.bottom <= innerHeight + 1 && t.scrollHeight <= t.clientHeight + 1; })()`));

  await press("Ran out");
  check("race: one tap wins a rack from the ghost, and the next is racked",
        (await scoreIs("1-0")) && await until(/Game 2/, ".nn-play__frame"), await score());
  await page.eval(`[...document.querySelectorAll('.nn-race button')].find(x => x.innerText.trim() === 'Ran out').click()`);
  await sleep(700);
  check("race: a bounced tap does not win the next one too", /Game 2/.test(await text(".nn-play__frame")) && (await score()) === "1-0", await score());

  await press("Undo"); await press("Undo");
  await sleep(600);
  await press("Missed");
  check("race: a miss gives the rack to the ghost", await page.waitFor(async () => /-[1-9]/.test(await score()), 8000), await score());
  await page.eval("location.reload()");
  await sleep(2500);
  check("race: it is all still there after a reload", /-[1-9]/.test(await score()), await score());

  const menu = async (pattern) => {
    await page.eval(`document.querySelector('.nn-play__more').open = true`);
    await sleep(300);
    await page.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => ${pattern}.test(b.textContent)).click()`);
    await sleep(600);
  };
  const remove = async () => { await menu(/Delete set/); await menu(/Yes, delete/); await page.waitFor(() => page.eval(`location.pathname === '/play'`), 10000); };
  await remove();

  // A person: the table changes hands, and the 9 wins.
  check("race: a friend can be picked", await start(FRIEND));
  check("race: the break is Undo, Scratch and Break, as in 99",
        await page.eval(`!!document.querySelector('.nn-play__commit .nn-play__scratch') && /^Break\\s+dry$/.test(document.querySelector('.nn-play__finish').innerText.trim())`));
  await tapBall(4);
  await page.eval(`document.querySelector('.nn-play__scratch').click()`);
  check("race: calling a scratch makes Break record one",
        await until(/^Break\s+4 down, scratch$/, ".nn-play__finish") && !(await page.eval(`document.querySelectorAll('.nn-race__row button').length`)));
  await page.eval(`document.querySelector('.nn-play__scratch').click()`);
  await tapBall(4);
  await press("Break dry");
  check("race: a dry break hands the table over", await until(new RegExp(`${FRIEND} at the table`), ".nn-play__notice"), await text(".nn-play__notice"));
  await press("Pushed out");
  check("race: a push-out lets the other player decide", await until(/decides/, ".nn-play__notice"), await text(".nn-play__notice"));
  await press(`Make ${FRIEND} shoot`);
  await until(new RegExp(`${FRIEND} at the table`), ".nn-play__notice");
  await sleep(800);
  await tapBall(1); await sleep(250); await tapBall(9);
  await until(/Made 1, 9/, ".nn-play__finish");
  await press("Made 1, 9");
  check("race: the 9 off a combination wins the rack for the shooter", await scoreIs("0-1"), await score());
  await remove();

  // Just the score: who won each rack, and nothing else.
  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await page.eval(`(() => { const s = document.querySelector('#race-opponent'); s.value = [...s.options].find(o => o.text === ${JSON.stringify(FRIEND)}).value; s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await sleep(600);
  await page.eval(`document.querySelector('#race-just-score').click()`);
  await sleep(600);
  await page.eval(`document.querySelector('.nn-start-race__go').click()`);
  await until(/Game 1/, ".nn-play__frame", 15000);
  await sleep(1200);
  check("just the score: the screen asks only who won",
        await page.eval(`document.querySelectorAll('.nn-race__winner').length === 2 && !document.querySelector('.nn-race__ball')`));
  await page.eval(`[...document.querySelectorAll('.nn-race__winner')].find(b => b.innerText.trim() === ${JSON.stringify(FRIEND)}).click()`);
  check("just the score: one tap gives the rack to that player, and the next is racked",
        (await scoreIs("0-1")) && await until(/Game 2/, ".nn-play__frame"), await score());
  check("just the score: the winner breaks the next", await until(new RegExp(`${FRIEND} to break`), ".nn-play__notice"), await text(".nn-play__notice"));
  await press("Undo");
  check("just the score: Undo takes it back", await scoreIs("0-0"), await score());
  await remove();

  // 10-ball by the CSI rule: a called 10 wins early, and one that only fell along does not.
  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  const choose = async (selector, text) => {
    await page.eval(`(() => {
      const s = document.querySelector('${selector}');
      s.value = [...s.options].find(o => o.text === ${JSON.stringify(text)}).value;
      s.dispatchEvent(new Event('change', { bubbles: true }));
    })()`);
    await sleep(600);
  };
  await choose("#race-game", "10-ball");
  await choose("#race-opponent", FRIEND);
  check("10-ball: the early 10 rule is offered, and off", await page.eval(`document.querySelector('#race-early-ten')?.checked === false`));
  await page.eval(`document.querySelector('#race-early-ten').click()`);
  await sleep(600);
  await page.eval(`document.querySelector('.nn-start-race__go').click()`);
  await until(/Game 1/, ".nn-play__frame", 15000);
  await sleep(1200);
  check("10-ball: the rule in play is named", /A called 10 wins any time/.test(await text(".nn-play")));
  await tapBall(2); await until(/2 down/, ".nn-play__finish");
  await press("Break 2 down");
  await until(/at the table/, ".nn-play__notice");
  await sleep(800);
  await tapBall(10); await sleep(250); await tapBall(1);
  await until(/and the game/, ".nn-play__finish");
  check("10-ball: nothing is offered after a 10 that wins", !/then missed|then safe/.test(await text(".nn-race")));
  await press("The 10 wasn't called");
  await sleep(900);
  check("10-ball: one that was not called is spotted", (await score()) === "0-0"
        && await page.eval(`[...document.querySelectorAll('.nn-race__ball')].length > 0 && !document.querySelectorAll('.nn-race__ball')[9]?.disabled`), await score());
  await tapBall(10); await until(/Made 10, and the game/, ".nn-play__finish");
  await press("Made 10, and the game");
  check("10-ball: one that was called wins the rack", await scoreIs("1-0"), await score());
  await remove();
}

/** One Pocket, under each way of playing owed balls, and 9-Ball Banks. */
async function countChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = () => page.eval(`document.querySelector('.nn-race')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await body()), ms);
  const press = async (label) => {
    await sleep(800);
    return page.eval(`(() => {
      const b = [...document.querySelectorAll('.nn-race button')].find(x => x.innerText.replace(/\\s+/g, ' ').trim() === ${JSON.stringify(label)});
      b?.click();
      return !!b;
    })()`);
  };
  const choose = async (selector, text) => {
    await page.eval(`(() => {
      const s = document.querySelector('${selector}');
      s.value = [...s.options].find(o => o.text === ${JSON.stringify(text)}).value;
      s.dispatchEvent(new Event('change', { bubbles: true }));
    })()`);
    await sleep(500);
  };
  const start = async (game, owed) => {
    await page.goto(`${BASE}/play`);
    await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
    await sleep(1500);
    await choose("#race-game", game);
    await choose("#race-opponent", FRIEND);
    if (owed) await choose("#race-owed", owed);
    await page.eval(`document.querySelector('.nn-start-race__go').click()`);
    await sees(/Game 1/i, 15000);
    await sleep(1000);
  };
  const plus = async (n, times = 1) => {
    for (let i = 0; i < times; i++) {
      await page.eval(`document.querySelectorAll('.nn-count__stepper')[${n}].querySelectorAll('button')[1].click()`);
      await sleep(250);
    }
  };
  const remove = async () => {
    await page.eval(`document.querySelector('.nn-play__more').open = true`);
    await sleep(300);
    for (const label of [/Delete set/, /Yes, delete/]) {
      await page.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => ${label}.test(b.textContent)).click()`);
      await sleep(600);
    }
    await page.waitFor(() => page.eval(`location.pathname === '/play'`), 10000);
  };

  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });

  await start("One Pocket");
  check("one pocket: the controls fit the phone without scrolling",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const t = document.querySelector('.nn-count'); return r.bottom <= innerHeight + 1 && t.scrollHeight <= t.clientHeight + 1; })()`));
  await press("Scratched");
  await sees(new RegExp(`${FRIEND} at the table`));
  await press("Fouled");
  check("one pocket, no limit: both sides can owe", await sees(/owes 1[^]*owes 1/), await body());
  await plus(0, 2);
  await plus(1, 1);
  await press("…then missed");
  check("one pocket: a ball in the other pocket counts for the other player, and debts are paid first",
        (await sees(/1\/8/)) && (await body()).match(/0\/8/g)?.length === 1 && !/owes/.test(await body()), await body());
  await sleep(1200);
  await page.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => /Stalemate.*carey breaks/.test(b.textContent)).click()`);
  check("one pocket: a stalemate racks again and keeps the scores",
        (await sees(/carey to break/)) && /1\/8/.test(await body()), await body());
  await remove();

  const ruleFits = () => page.eval(`(() => { const r = document.querySelector('.nn-race__rule'); return !!r && r.scrollWidth <= r.clientWidth; })()`);
  await start("One Pocket", "Cancel, and owing 5 loses");
  check("one pocket, both rules: the rule is on the screen in full",
        (await sees(/cancel, and owing 5 loses/)) && await ruleFits(), await body());
  await remove();

  await start("One Pocket", "Cancel when both owe");
  check("one pocket, cancelling: the rule is on the screen", await sees(/cancel when both owe/));
  await press("Scratched");
  await press("Fouled");
  check("one pocket, cancelling: it says so, and nobody owes",
        (await sees(/1 ball each is cancelled/)) && !/owes/.test(await body()), await body());
  await remove();

  await start("One Pocket", "Owing 5 loses");
  await press("Scratched");
  check("one pocket, five loses: it counts toward five", await sees(/owes 1 of 5/), await body());
  // A safety in between, so that three fouls in a row does not end it first.
  for (const mine of ["Fouled", "Safety", "Fouled", "Fouled", "Safety"]) { await press("Safety"); await press(mine); }
  check("one pocket, five loses: four owed is still alive", await sees(/owes 4 of 5/), await body());
  await press("Safety");
  await press("Fouled");
  check("one pocket, five loses: the fifth owed ball loses the rack", await sees(/Game 2/i, 10000), await body());
  await remove();

  await start("9-Ball Banks");
  check("banks: a rack is five balls", await sees(/0\/5/));
  await press("Broke dry");
  await sees(new RegExp(`${FRIEND} at the table`));
  await press("Ran out");
  check("banks: running out wins the rack", await sees(/Game 2/i), await body());
  await remove();
}

/** An ahead set with weight: games on the wire, the 6 out, the breaks and a note. */
async function aheadChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = () => page.eval(`document.querySelector('.nn-race')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await body()), ms);
  const click = async (scope, pattern) => {
    await sleep(900);
    return page.eval(`(() => { const b = [...document.querySelectorAll('${scope} button')].find(x => ${pattern}.test(x.innerText || x.textContent)); b?.click(); return !!b; })()`);
  };
  const set = async (selector, value) => {
    await page.eval(`(() => { const s = document.querySelector('${selector}');
      s.value = s.options ? [...s.options].find(o => o.text.startsWith(${JSON.stringify(value)})).value : ${JSON.stringify(value)};
      s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    await sleep(500);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await set("#race-opponent", FRIEND);
  await set("#race-format", "An ahead set");
  check("ahead set: it says how long one takes",
        /about 25 games/.test(await page.eval(`document.querySelector('#race-length').innerText`)));
  await page.eval(`document.querySelector('#race-handicap').click()`);
  await sleep(500);
  await set("#race-wire", "3");
  await set("#race-spot", "The 6 out");
  await page.eval(`document.querySelector('#race-breaks').click()`);
  await click(".nn-start-race__ideas", "/Rack your own/");
  await sleep(500);
  await page.eval(`document.querySelector('.nn-start-race__go').click()`);
  check("ahead set: the lead includes games on the wire", await sees(new RegExp(`${FRIEND} 3 up`), 15000), await body());
  check("ahead set: the weight is named on the screen",
        new RegExp(`${FRIEND} gets 3 on the wire, the 6 out and the breaks`).test(await body()), await body());
  check("ahead set: whoever has the breaks breaks first", await sees(new RegExp(`${FRIEND} to break`)));
  check("ahead set: the standing is above the balls, and the buttons still fit",
        await page.eval(`(() => { const r = q => document.querySelector(q).getBoundingClientRect();
          return r('.nn-race__standing').bottom <= r('.nn-race__entry').top && r('.nn-race__handicap').bottom <= r('.nn-race__entry').top
            && r('.nn-play__commit').bottom <= innerHeight + 1; })()`));

  await click(".nn-play__menu", "/carey wins this game/");
  check("ahead set: a rack can be given to a player", await sees(new RegExp(`${FRIEND} 2 up`)), await body());
  check("ahead set: the menu closes after that", await page.eval(`!document.querySelector('.nn-play__more').open`));
  await sleep(900);
  await page.eval(`document.querySelectorAll('.nn-race__ball')[0].click()`);
  await click(".nn-race", "/^Break\\s/");
  await sleep(900);
  await page.eval(`document.querySelectorAll('.nn-race__ball')[5].click()`);
  await click(".nn-race", "/^Made 6/");
  check("ahead set: the 6 wins the rack for the player who was given it",
        await sees(new RegExp(`${FRIEND} 3 up`)) && await sees(new RegExp(`${FRIEND} to break`)), await body());

  await click(".nn-play__menu", "/Change handicap notes/");
  await sleep(500);
  await set("#race-note-edit", "Last one <b>buys</b>");
  await click(".nn-race__note-actions", "/Save/");
  check("ahead set: notes can be changed, and stay plain text", await sees(/Last one <b>buys<\/b>/), await body());

  await click(".nn-play__menu", `/${FRIEND} wins this game/`);
  check("ahead set: it says when a player needs one", await sees(new RegExp(`${FRIEND} 4 up · ${FRIEND} needs one`)), await body());
  await click(".nn-play__menu", `/${FRIEND} wins this game/`);
  check("ahead set: it ends at the lead", await sees(new RegExp(`${FRIEND} won 5 ahead, 1–6`)), await body());
}

/** American Rotation: points that carry over, and balls that wait for an owner. */
async function rotationChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = () => page.eval(`document.querySelector('.nn-race')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await body()), ms);
  const totals = () => page.eval(`[...document.querySelectorAll('.nn-race__racks')].map(x => x.innerText.trim()).join(' ')`);
  const scores = (want) => page.waitFor(async () => (await totals()) === want, 8000);
  const click = async (scope, pattern) => {
    await sleep(900);
    return page.eval(`(() => { const b = [...document.querySelectorAll('${scope} button')].find(x => ${pattern}.test((x.innerText || x.textContent).trim())); b?.click(); return !!b; })()`);
  };
  const tap = async (...balls) => {
    await sleep(900);
    for (const b of balls) {
      await page.eval(`document.querySelectorAll('.nn-race__ball')[${b - 1}].click()`);
      await sleep(250);
    }
  };
  const choose = async (selector, text) => {
    await page.eval(`(() => { const s = document.querySelector('${selector}');
      s.value = [...s.options].find(o => o.text === ${JSON.stringify(text)}).value;
      s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    await sleep(500);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await choose("#race-game", "American Rotation");
  await choose("#race-opponent", FRIEND);
  check("american rotation: it is played to points, with no ahead set",
        await page.eval(`document.querySelector('#race-length-mine').value === '50' && !document.querySelector('#race-format')`));
  await page.eval(`document.querySelector('.nn-start-race__go').click()`);
  await sees(/Rack 1/i, 15000);

  await tap(12);
  await click(".nn-race", "/^Break\\s+12 down \\(\\+2\\)$/");
  check("american rotation: the breaker has ball in hand, and the 12 counts two",
        await sees(/carey at the table, ball in hand, on the 1/) && await scores("2/50 0/50"), await body());

  await tap(1, 13);
  check("american rotation: the buttons fit the phone with balls tapped",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const e = document.querySelector('.nn-race__entry'); return r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  await click(".nn-race", "/^Not called$/");
  check("american rotation: balls on a missed call wait for an owner",
        await sees(/3 points to whoever shoots next/) && await scores("2/50 0/50"), await body());
  await click(".nn-race", "/^Make carey shoot, and give up the 3 points$/");
  check("american rotation: passing the shot passes the points", await scores("5/50 0/50"), await body());

  await tap(2);
  await click(".nn-race", "/^Scratched$/");
  await click(".nn-race", "/^Fell on the foul$/");
  check("american rotation: a ball on a foul goes to the other player",
        await scores("5/50 1/50") && await sees(new RegExp(`${FRIEND} at the table, ball in hand`)), await body());
  await click(".nn-race", "/^Ran out/");
  check("american rotation: the points carry into the next rack",
        await sees(/Rack 2/i) && await scores("5/50 15/50") && await sees(new RegExp(`${FRIEND} to break`)), await body());

  await click(".nn-play__menu", "/carey wins the game/");
  check("american rotation: giving it up gives up the game", await sees(/carey won 5–15/), await body());
  await page.goto(`${BASE}/sets`);
  check("american rotation: results show points a rack, not racks won",
        await page.waitFor(() => page.eval(`/American Rotation[^]*of 20 points/.test(document.querySelector('main').innerText)`), 8000));
  await page.goto(`${BASE}/races`);
  check("sets: the old address still opens My sets", await page.waitFor(() => page.eval(`document.querySelector('h1')?.textContent === 'My sets'`), 8000));
}

/** Rotation (61): a race of racks, each won by points. */
async function sixtyOneChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = () => page.eval(`document.querySelector('.nn-race')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await body()), ms);
  const totals = () => page.eval(`[...document.querySelectorAll('.nn-race__balls')].map(x => x.innerText.trim()).join(' ')`);
  const scores = (want) => page.waitFor(async () => (await totals()) === want, 8000);
  const click = async (scope, pattern) => {
    await sleep(900);
    return page.eval(`(() => { const b = [...document.querySelectorAll('${scope} button')].find(x => ${pattern}.test((x.innerText || x.textContent).trim())); b?.click(); return !!b; })()`);
  };
  const tap = async (...balls) => {
    await sleep(900);
    for (const b of balls) {
      await page.eval(`document.querySelectorAll('.nn-race__ball')[${b - 1}].click()`);
      await sleep(250);
    }
  };
  const choose = async (selector, text) => {
    await page.eval(`(() => { const s = document.querySelector('${selector}');
      s.value = [...s.options].find(o => o.text === ${JSON.stringify(text)}).value;
      s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    await sleep(500);
  };
  const fits = () => page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
    const e = document.querySelector('.nn-race__entry'); return r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`);
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await choose("#race-game", "Rotation (61)");
  await choose("#race-opponent", FRIEND);
  await page.eval(`document.querySelector('#race-handicap').click()`);
  await sleep(500);
  check("rotation: each player can have a target of their own, 61 unless changed", await page.eval(
    `document.querySelector('#race-rack-mine').value === '61' && document.querySelector('#race-rack-theirs').value === '61' && !document.querySelector('#race-owed')`));
  await page.eval(`(() => { const s = document.querySelector('#race-rack-theirs'); s.value = '50'; s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await sleep(500);
  await page.eval(`document.querySelector('.nn-start-race__go').click()`);
  await sees(/Game 1/i, 15000);
  await click(".nn-race", "/^Illegal break$/");
  check("rotation: after an illegal break the other player chooses",
        await sees(/Rack again and break/) && await sees(/Rack again, carey breaks/), await body());
  await click(".nn-race", "/^Rack again, carey breaks$/");
  await sees(/carey to break/);
  await tap(15);
  await click(".nn-race", "/^Break\\s+15 down \\(\\+15\\)$/");
  check("rotation: a ball is worth its number", await scores("15 0") && await sees(/carey at the table, on the 1/), await body());
  await tap(14);
  await click(".nn-race", "/^Scratched$/");
  await click(".nn-race", "/^Fell on the foul$/");
  await click(".nn-race", "/^Make carey shoot$/");
  check("rotation: a ball on a foul counts for nobody, and the shot can be passed back",
        await scores("15 0") && await sees(/carey at the table, ball in hand behind the line/)
        && await page.eval(`!document.querySelectorAll('.nn-race__ball')[13].disabled`), await body());
  await tap(14, 13, 12, 7);
  check("rotation: it says when the balls tapped win the rack",
        await page.eval(`/Made 14, 13, 12, 7 \\(\\+46\\), and the game/.test(document.querySelector('.nn-play__commit').innerText)`));
  check("rotation: the buttons fit the phone with balls tapped", await fits());
  check("rotation: the score leaves room for the names", await page.eval(
    `[...document.querySelectorAll('.nn-race__name')].every(n => n.scrollWidth <= n.clientWidth)`));
  await click(".nn-race", "/and the game$/");
  check("rotation: reaching 61 wins the rack, and the points start again",
        await sees(/Game 2/i) && await scores("0 0") && await sees(/of 61 · 1 game/) && await sees(/of 50 · 0 games/), await body());
  check("races start on winner breaks: the winner of a rack breaks the next", await sees(/carey to break/), await body());
  await click(".nn-race", "/^Break\\s+dry$/");
  await sees(new RegExp(`${FRIEND} at the table`));
  await click(".nn-race", "/^Ran out in order to 50$/");
  check("rotation: running out goes to that player's own target", await sees(/Game 3/i) && /1 game[^]*1 game/.test(await body()), await body());
  await page.eval(`document.querySelector('.nn-play__more').open = true`);
  await click(".nn-play__menu", "/^Stop here, keep the games$/");
  check("rotation: the racks are kept", await page.waitFor(
    () => page.eval(`/Rotation \\(61\\)/.test(document.querySelector('[aria-labelledby=nn-races-results]')?.innerText ?? '')`), 10000));
}

/** How I break: 99 and the races played above, each on its own. */
async function breakChecks(page) {
  await page.goto(`${BASE}/stats/breaks`);
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  check("breaks: 99 and the races are there, and safety breaks are not", await page.waitFor(async () => {
    const t = await main();
    return /99/.test(t) && /9-ball/.test(t) && /Rotation \(61\)/.test(t) && !/One Pocket, /.test(t);
  }, 10000), await main());
  check("breaks: each game says how many made a ball", await page.eval(
    `[...document.querySelectorAll('.nn-breaks section')].every(s => /Made a ball\\s+(\\d+ of \\d+|\\d+%)/.test(s.innerText))`));
  check("breaks: the page fits a phone", await page.eval(`document.documentElement.scrollWidth <= innerWidth`));
}

/** Straight pool: runs that carry across racks, a game to a target, stopping, and practice alone. */
async function straightPoolChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = () => page.eval(`document.querySelector('.nn-race')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await body()), ms);
  const totals = () => page.eval(`[...document.querySelectorAll('.nn-race__racks')].map(x => x.innerText.trim()).join(' ')`);
  const scores = (want) => page.waitFor(async () => (await totals()) === want, 8000);
  const click = async (scope, pattern) => {
    await sleep(900);
    return page.eval(`(() => { const b = [...document.querySelectorAll('${scope} button')].find(x => ${pattern}.test((x.innerText || x.textContent).trim())); b?.click(); return !!b; })()`);
  };
  const made = async (n) => {
    await sleep(900);
    await page.eval(`document.querySelectorAll('.nn-run__count')[${n - 1}].click()`);
    await sleep(300);
  };
  const fits = () => page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
    const e = document.querySelector('.nn-run'); return r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`);
  const start = async (against, points) => {
    await page.goto(`${BASE}/play`);
    await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
    await sleep(1500);
    const set = (selector, value) => page.eval(`(() => { const s = document.querySelector('${selector}');
      s.value = s.options ? [...s.options].find(o => o.text.startsWith(${JSON.stringify(value)})).value : ${JSON.stringify(value)};
      s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
    await set("#race-game", "Straight pool");
    await sleep(500);
    const usual = await page.eval(`document.querySelector('#race-length-mine')?.value`);
    await set("#race-opponent", against);
    await sleep(500);
    if (points) await set("#race-length-mine", points);
    await sleep(500);
    await page.eval(`document.querySelector('.nn-start-race__go').click()`);
    await sees(/Inning 1/i, 15000);
    return usual;
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });

  check("straight pool: a game is to 100 unless you say", (await start(FRIEND, "20")) === "100");
  check("straight pool: the break fits the phone", await fits());
  check("straight pool: what the game is to can be read", await page.eval(
    `(() => { const m = document.querySelector('.nn-play__meta'); return /Game to 20/.test(m.innerText) && m.scrollWidth <= m.clientWidth; })()`));
  await click(".nn-race", "/^Safe break$/");
  await sees(new RegExp(`${FRIEND} at the table, 15 up`));
  await made(6);
  check("straight pool: the buttons fit the phone with a count tapped", await fits());
  await click(".nn-race", "/then fouled$/");
  check("straight pool: a foul comes off the score and not off the run",
        await scores("0 5") && await sees(/high run 6/), await body());
  await sees(/carey at the table, 9 up/);
  await made(8);
  check("straight pool: the last ball stays up, unless two fell together", await page.eval(
    `document.querySelectorAll('.nn-run__count').length === 14 && /The last ball fell too \\(9\\)/.test(document.querySelector('.nn-run__row').innerText)`));
  await click(".nn-race", "/^Made 8, rack again$/");
  await made(3);
  await click(".nn-race", "/^Made 3, still shooting$/");
  check("straight pool: the score leaves room for the names", await page.eval(
    `[...document.querySelectorAll('.nn-race__name')].every(n => n.scrollWidth <= n.clientWidth)`));
  check("straight pool: a run carries on into the next rack",
        await scores("11 5") && await sees(/on 11 · high run 11/) && await sees(/carey at the table, 12 up/), await body());

  await page.eval(`document.querySelector('.nn-play__more').open = true`);
  await click(".nn-play__menu", "/^Stop here, keep the score$/");
  await page.waitFor(() => page.eval(`location.pathname === '/sets'`), 10000);
  check("straight pool: stopping keeps the game", await page.waitFor(
    () => page.eval(`/11–5/.test(document.querySelector('.nn-races__list li')?.innerText)`), 8000));
  await page.eval(`document.querySelector('.nn-races__list li a').click()`);
  await sees(/Stopped at 11–5/, 10000);
  await page.waitFor(() => page.eval(`!!window.Blazor`), 10000);
  await sleep(1500);
  await click(".nn-race", "/^Undo the last thing$/");
  check("straight pool: and it can be picked up again", await sees(/on 11 · high run 11/), await body());
  await made(9);
  await click(".nn-race", "/^Made 9, and the game$/");
  check("straight pool: reaching the target wins, with the runs beside it",
        await sees(/carey won 20–5/) && /20\s+2\s+10\.0/.test(await body()), await body());

  await start("Nobody");
  await made(4);
  await click(".nn-race", "/then missed$/");
  await sees(/Inning 2/i);
  await made(7);
  await click(".nn-race", "/still shooting$/");
  check("straight pool: alone, the big number is the run you're on",
        await scores("7") && await sees(/high run 7 · 11 balls in 2 innings/), await body());
  check("straight pool: practice fits the phone", await fits());
  await page.eval(`document.querySelector('.nn-play__more').open = true`);
  await click(".nn-play__menu", "/^Finish practice$/");
  check("straight pool: runs are kept by table, practice apart from games",
        await page.waitFor(() => page.eval(`(() => { const t = document.querySelector('[aria-labelledby=nn-races-runs]')?.innerText ?? '';
          return /against people/.test(t) && /practice/.test(t); })()`), 10000));
}

/** Drills: a ladder start to finish, resuming, a shot of your own, and privacy. */
async function drillChecks(page) {
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await main()), ms);
  const click = async (label) => {
    await sleep(650);
    return page.eval(`(() => { const b = [...document.querySelectorAll('main button')].find(x => (x.innerText || x.textContent).trim() === ${JSON.stringify(label)}); b?.click(); return !!b; })()`);
  };
  const open = async (id) => {
    await page.goto(`${BASE}/drills/${id}`);
    await page.waitFor(() => page.eval(`!!document.querySelector('.nn-drill__go') && !!window.Blazor`), 20000);
    await sleep(1500);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/drills`);
  check("drills: the list opens", await sees(/Wagon wheel/) && await sees(/Your own shot/));

  await open("stop-ladder");
  check("drills: the layout is linked, not copied",
        await page.eval(`!!document.querySelector('.nn-drill a[href^="https://billiarduniversity.org/"]')`));
  await click("Start");
  check("drills: a ladder starts in the middle", await sees(/Shot 1 of 10/) && await sees(/Position 4\. Make it and go to 5/), await main());
  check("drills: the buttons fit the phone without scrolling",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const e = document.querySelector('.nn-shoot__entry'); return r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  await click("Made the ball, wrong position");
  check("drills: a miss goes back one", await sees(/Position 3\./), await main());
  await click("Undo");
  check("drills: undo takes it back", await sees(/Position 4\./) && await sees(/Shot 1 of 10/));
  await click("Made it");
  await sees(/Shot 2 of 10/);

  const path = await page.eval("location.pathname");
  await page.goto(`${BASE}/play`);
  check("drills: an unfinished drill is on the Play page", await page.waitFor(() => page.eval(`!!document.querySelector('a[href="${path}"]')`), 8000));
  const other = await secondBrowser();
  await other.goto(`${BASE}/mock/signin-as?displayName=${process.env.UX_SMOKE_FRIEND || "tom"}&returnUrl=${path}`);
  check("drills: not even a friend can open it",
        await other.waitFor(() => other.eval(`/Drill not found/.test(document.querySelector('main')?.innerText ?? '')`), 10000));

  await page.goto(`${BASE}${path}`);
  await sees(/Shot 2 of 10/);
  await sleep(1500);
  for (let n = 3; n <= 9; n++) { await click("Made it"); await sees(new RegExp(`Shot ${n} of 10`)); }
  check("drills: it says when the ten is safe", await sees(/Your 10 is safe/), await main());
  await click("Made it");
  await sees(/Shot 10 of 10/);
  await click("Made it");
  check("drills: a perfect ladder is ten, and fourteen with no ceiling",
        await sees(/10 out of 10/) && await sees(/14 with no ceiling/), await main());

  await open("own-shot");
  const type = (id, value) => page.eval(`(() => { const i = document.querySelector('${id}'); i.value = ${JSON.stringify(value)}; i.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await type("#drill-shot", "Smoke <b>bank</b>");
  await type("#drill-count", "3");
  await click("Start");
  check("drills: your own shot keeps its name as plain text", await sees(/Smoke <b>bank<\/b>/) && await sees(/Shot 1 of 3/), await main());
  for (const shot of ["Made it", "Missed", "Made it"]) await click(shot);
  check("drills: your own shot is counted", await sees(/2 of 3 made/), await main());
  await page.goto(`${BASE}/drills/own-shot`);
  check("drills: its results are kept", await sees(/Smoke <b>bank<\/b>, /) && await sees(/67%/), await main());
}

/** The runout ladder: start at a level, move both ways, stop, carry on. */
async function runoutChecks(page) {
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await main()), ms);
  const click = async (label) => {
    await sleep(650);
    return page.eval(`(() => { const b = [...document.querySelectorAll('main button')].find(x => (x.innerText || x.textContent).trim() === ${JSON.stringify(label)}); b?.click(); return !!b; })()`);
  };
  const open = async () => {
    await page.goto(`${BASE}/drills/runout-ladder`);
    await page.waitFor(() => page.eval(`!!document.querySelector('#drill-level') && !!window.Blazor`), 20000);
    await sleep(1500);
  };
  const level = (n) => page.eval(`(() => { const s = document.querySelector('#drill-level'); s.value = '${n}'; s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });

  await open();
  check("runout ladder: the levels and where the idea is from are on the page",
        await sees(/1 to 6 in three rows\. Lowest ball first\./) && await sees(/The levels are our own/));
  await level(13);
  await sleep(500);
  await click("Start");
  // "Level 13" is on the page before too, in the list of levels.
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-shoot__left')`), 10000);
  await sleep(800);
  check("runout ladder: fifteen balls still fit the phone without scrolling",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const e = document.querySelector('.nn-shoot__entry'); return document.querySelectorAll('.nn-shoot__left button').length === 15
            && r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  for (const tap of ["4", "Missed, didn't count", "15"]) await click(tap);
  check("runout ladder: three misses move down", await sees(/Down to level 12/) && await sees(/A 10-ball rack/), await main());
  await click("Undo");
  check("runout ladder: undo puts the level back", await sees(/Miss this one and go down/) && await sees(/Level 13/), await main());
  await click("Ran it");
  await sees(/Run this one and go up/);
  await click("Ran it");
  check("runout ladder: two out of three move up", await sees(/Up to level 14/), await main());

  await page.eval(`document.querySelector('.nn-play__more').open = true`);
  await click("Stop here");
  check("runout ladder: it ends where it stopped", await sees(/Level 14, ran 2 of 4/) && await sees(/4 left on average when you missed/), await main());
  await open();
  check("runout ladder: next time starts there",
        await page.waitFor(() => page.eval(`document.querySelector('#drill-level').selectedOptions[0].text === 'Level 14, where you left off'`), 5000));
}

/** The fundamentals exam, the draw grid, and a total from paper. */
async function switchChecks(page) {
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await main()), ms);
  const press = async (pattern) => {
    await sleep(650);
    return page.eval(`(() => { const b = [...document.querySelectorAll('main button')].find(x => ${pattern}.test((x.innerText || x.textContent).trim())); b?.click(); return !!b; })()`);
  };
  const pad = async (row, n) => {
    await sleep(300);
    await page.eval(`document.querySelectorAll('.nn-switch__pad')[${row}].querySelectorAll('button')[${n}].click()`);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/drills/random-rotation`);
  await page.waitFor(() => page.eval(`!!document.querySelector('#drill-table') && !!window.Blazor`), 20000);
  await sleep(1500);
  check("random to rotation: it says whose game it is, and that it is no FargoRate",
        await sees(/Mike Page/) && await sees(/nothing to do with a FargoRate rating/));
  await press("/^Start$/");
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-switch')`), 10000);
  await sleep(1000);
  check("random to rotation: the numbers fit the phone, big enough to tap", await page.eval(
    `(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect(); const e = document.querySelector('.nn-switch');
      const b = document.querySelector('.nn-switch__count').getBoundingClientRect();
      return r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1 && b.height >= 44 && b.width >= 40; })()`));
  await pad(0, 5);
  await sleep(400);
  check("random to rotation: only what is left can be run in order", await page.eval(
    `(() => { const b = document.querySelectorAll('.nn-switch__pad')[1].querySelectorAll('button'); return !b[10].disabled && b[11].disabled; })()`));
  await press("/^Cleared the table$/");
  await press("/^Save rack 1, \\+25$/");
  check("random to rotation: a ball in order counts double", await sees(/Rack 2 of 10/i) && await sees(/25 so far/), await main());
  await pad(0, 3);
  await pad(1, 4);
  await press("/^Save rack 2, \\+11$/");
  await sees(/36 so far/);
  await press("/^Undo$/");
  check("random to rotation: undo takes back a rack", await sees(/25 so far/), await main());
  for (let rack = 2; rack <= 10; rack++) {
    await press(`/^Save rack ${rack}, no score$/`);
    if (rack < 10) await sees(new RegExp(`Rack ${rack + 1} of 10`, "i"));
  }
  check("random to rotation: ten racks end it, with what waiting cost",
        await sees(/25 out of 300/) && await sees(/would have been worth 5 more/) && await sees(/1 of 10/), await main());
}

async function tallyChecks(page) {
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  const sees = (pattern, ms = 8000) => page.waitFor(async () => pattern.test(await main()), ms);
  const press = async (label) => {
    await sleep(650);
    return page.eval(`(() => { const b = [...document.querySelectorAll('main button')].find(x => (x.innerText || x.textContent).trim() === ${JSON.stringify(label)}); b?.click(); return !!b; })()`);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });
  await page.goto(`${BASE}/drills/ten-ball-balls`);
  await page.waitFor(() => page.eval(`!!document.querySelector('#drill-table') && !!window.Blazor`), 20000);
  await sleep(1500);
  await press("Start");
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-shoot__balls')`), 10000);
  await sleep(1000);
  check("10-ball by balls: nought to nine and a run-out, and it fits the phone", await page.eval(
    `(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect(); const e = document.querySelector('.nn-shoot__entry');
      return document.querySelectorAll('.nn-shoot__balls button').length === 10 && /Ran out, \\+10/.test(document.querySelector('.nn-play__commit').innerText)
        && r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  await press("7");
  await sees(/Rack 2 of 10/i);
  await press("Ran out, +10");
  check("10-ball by balls: one tap scores a rack", await sees(/Rack 3 of 10/i) && await sees(/17 so far/), await main());
  await press("Undo");
  check("10-ball by balls: undo takes back a rack", await sees(/7 so far/) && await sees(/Rack 2 of 10/i), await main());
  for (let rack = 2; rack <= 10; rack++) {
    await press("5");
    if (rack < 10) await sees(new RegExp(`Rack ${rack + 1} of 10`, "i"));
  }
  check("10-ball by balls: ten racks end it", await sees(/52 out of 100/) && await sees(/5\.2 a rack on average/), await main());

  await page.goto(`${BASE}/drills/equal-offense`);
  await page.waitFor(() => page.eval(`!!document.querySelector('#drill-table') && !!window.Blazor`), 20000);
  await sleep(1500);
  check("equal offense: the rules and whose game it is", await sees(/Jerry Briesath/) && await sees(/behind the head string/));
  await press("Start");
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-shoot__balls')`), 10000);
  await sleep(1000);
  check("equal offense: nought to nineteen still fit the phone", await page.eval(
    `(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect(); const e = document.querySelector('.nn-shoot__entry');
      return document.querySelectorAll('.nn-shoot__balls button').length === 20
        && r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  await press("14");
  check("equal offense: it counts innings", await sees(/Inning 2 of 10/i) && await sees(/14 so far/), await main());
  await press("All 20");
  for (let inning = 3; inning <= 10; inning++) {
    await sees(new RegExp(`Inning ${inning} of 10`, "i"));
    await press("2");
  }
  check("equal offense: ten innings end it", await sees(/50 out of 200/) && await sees(/5 an inning on average/), await main());

  await page.goto(`${BASE}/drills/rail-cuts`);
  await page.waitFor(() => page.eval(`!!document.querySelector('#drill-balls') && !!window.Blazor`), 20000);
  await sleep(1500);
  check("run drills: each length has its own sheet", await page.eval(
    `document.querySelectorAll('.nn-drill__facts a[href*="Skills-"]').length === 3`));
  await page.eval(`(() => { const s = document.querySelector('#drill-balls'); s.value = '7'; s.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await sleep(500);
  await press("Start");
  await sees(/Run 1 of 5/i);
  await sleep(1000);
  check("run drills: no more than the balls that are up",
        await page.eval(`document.querySelectorAll('.nn-shoot__balls button').length === 7`) && await sees(/All 7/));
  const runs = ["3", "4", "0", "All 7", "2"];
  for (let i = 0; i < runs.length; i++) { await press(runs[i]); if (i < 4) await sees(new RegExp(`Run ${i + 2} of 5`, "i")); }
  check("run drills: the average and the middle run", await sees(/3\.2 a run, best 7/) && await sees(/Your middle run was 3/), await main());
}

async function examChecks(page) {
  const main = () => page.eval(`document.querySelector('main')?.innerText ?? ''`);
  const sees = (pattern, ms = 10000) => page.waitFor(async () => pattern.test(await main()), ms);
  const click = async (label) => {
    await sleep(650);
    return page.eval(`(() => { const b = [...document.querySelectorAll('main button, main a')].find(x => (x.innerText || x.textContent).trim() === ${JSON.stringify(label)}); b?.click(); return !!b; })()`);
  };
  const open = async (path, ready) => {
    await page.goto(`${BASE}${path}`);
    await page.waitFor(() => page.eval(`!!document.querySelector('${ready}') && !!window.Blazor`), 20000);
    await sleep(1500);
  };
  await page.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 664, deviceScaleFactor: 1, mobile: true });

  await page.goto(`${BASE}/drills`);
  check("exams: they are listed with the drills", await sees(/Fundamentals exam/) && await sees(/Exams on paper/));
  await open("/exams/fundamentals", "#exam-table");
  await click("Start the exam");
  check("exams: a new one shows its eight parts",
        await sees(/0 points, 0 of 8 parts done/) && await page.eval(`document.querySelectorAll('.nn-exam__parts li').length === 8`), await main());
  const sitting = await page.eval("location.pathname");
  await sleep(1200);
  await click("Carry on with this part") || await click("Start this part");
  await sees(/Shot 1 of 10/);
  await sleep(1000);
  for (let n = 2; n <= 9; n++) { await click("Made it"); await sees(new RegExp(`Shot ${n} of 10`)); }
  await click("Stop here");
  check("exams: a ladder that is safe at ten can stop early", await sees(/10 out of 10/), await main());
  await click("On with the exam");
  check("exams: the total moves and the next part is ready",
        await sees(/10 points, 1 of 8 parts done/) && await sees(/Stop shots\./), await main());
  const other = await secondBrowser();
  await other.goto(`${BASE}/mock/signin-as?displayName=${process.env.UX_SMOKE_FRIEND || "tom"}&returnUrl=${sitting}`);
  check("exams: not even a friend can open one",
        await other.waitFor(() => other.eval(`/Exam not found/.test(document.querySelector('main')?.innerText ?? '')`), 10000));
  await open(sitting, ".nn-exam__parts");
  await click("Delete this exam…");
  await click("Yes, delete the exam and its parts");
  check("exams: one can be deleted whole", await page.waitFor(() => page.eval(`location.pathname === '/exams/fundamentals'`), 8000));

  await open("/drills/follow-grid", ".nn-drill__go");
  await click("Start");
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-shoot__cell')`), 10000);
  await sleep(800);
  check("draw and follow: twenty-five cells and the buttons fit the phone",
        await page.eval(`(() => { const r = document.querySelector('.nn-play__commit').getBoundingClientRect();
          const e = document.querySelector('.nn-shoot__entry'), m = document.querySelector('.nn-drill-map').getBoundingClientRect();
          return document.querySelectorAll('.nn-drill-map tbody td').length === 25 && m.bottom <= e.getBoundingClientRect().top + 1
            && r.bottom <= innerHeight + 1 && e.scrollHeight <= e.clientHeight + 1; })()`));
  await click("All 3");
  await sees(/Follow 2 diamonds/);
  await click("1");
  check("draw and follow: a cell is one tap, and the map fills in",
        await sees(/1 diamond away\. Follow 3 diamonds\./) && await page.eval(`[...document.querySelectorAll('.nn-drill-map tbody td')].slice(0, 2).map(x => x.innerText.trim()).join() === '3/3,1/3'`), await main());

  await open("/drills/skills-1", "#drill-total");
  await page.eval(`(() => { const i = document.querySelector('#drill-total'); i.value = '37'; i.dispatchEvent(new Event('change', { bubbles: true })); })()`);
  await click("Save");
  check("exams on paper: a total is kept", await sees(/Last\s+37/), await main());
}

/** Pictures: upload one, see it wherever the player is named, at a size that fits, then take it away. */
async function avatarChecks(page) {
  const upload = async () => {
    await page.goto(`${BASE}/players/me/edit`);
    const path = await page.eval("location.pathname");
    await page.waitFor(() => page.eval(`!!document.querySelector('input[type=file][name=file]')`), 10000);
    await page.eval(`(async () => {
      const c = document.createElement('canvas'); c.width = c.height = 600;
      const g = c.getContext('2d'); g.fillStyle = '#c0392b'; g.fillRect(0, 0, 600, 600); g.fillStyle = '#f1c40f'; g.fillRect(150, 150, 300, 300);
      const blob = await new Promise(r => c.toBlob(r, 'image/png'));
      const files = new DataTransfer(); files.items.add(new File([blob], 'me.png', { type: 'image/png' }));
      const input = document.querySelector('input[type=file][name=file]'); input.files = files.files;
      input.form.requestSubmit ? input.form.requestSubmit() : input.form.submit();
    })()`);
    await page.waitFor(() => page.eval(`/avatar=updated/.test(location.search)`), 10000);
    return path;
  };
  const pictures = (scope) => page.eval(`[...document.querySelectorAll('${scope} .nn-avatar__img')].map(i => [i.naturalWidth, i.getBoundingClientRect().width, i.currentSrc])`);

  await page.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
  await page.goto(`${BASE}/players/me/edit`);
  if (await page.eval(`!!document.querySelector('form[action$="avatars/remove"]')`)) {
    console.log("  SKIP  avatar: this player has a picture already, and the check would replace it");
    return;
  }
  await upload();
  await page.goto(`${BASE}/`);
  await page.waitFor(async () => (await pictures(".nn-mine__me"))[0]?.[0] > 0, 10000);
  const [mine] = await pictures(".nn-mine__me");
  check("avatar: my picture is at the top of my home page, at a size that fits",
        mine?.[0] === 256 && mine?.[1] > 60 && mine?.[1] < 80, JSON.stringify(mine));
  check("avatar: the sidebar shows a new picture without signing in again",
        await page.waitFor(async () => (await page.eval(`document.querySelector('.nn-user__trigger .nn-avatar__img')?.naturalWidth`)) === 128, 8000));

  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const friend = await secondBrowser();
  await friend.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/friends`);
  check("avatar: a friend sees it in their list",
        // What a viewer may see is remembered for a minute, so look again until it has run out.
        await friend.waitFor(async () => {
          if (await friend.eval(`[...document.querySelectorAll('main .nn-avatar__img')].some(i => i.naturalWidth > 0)`)) return true;
          await friend.goto(`${BASE}/friends`);
          return false;
        }, 75000));
  check("avatar: people without a picture get their initials",
        await friend.eval(`[...document.querySelectorAll('main .nn-avatar')].some(a => !a.querySelector('img') && a.querySelector('text')?.textContent.trim().length > 0)`));
  const src = mine[2].replace(/&s=\d+/, "");
  const sizes = await page.eval(`(async () => { const n = async s => (await (await fetch('${src}&s=' + s)).blob()).size; return [await n(64), await n(256), await n(9999)]; })()`);
  check("avatar: small ones are small, and an odd size gets the stored one", sizes[0] < sizes[1] && sizes[1] < sizes[2], JSON.stringify(sizes));

  await page.goto(`${BASE}/players/me/edit`);
  await page.eval(`document.querySelector('form[action$="avatars/remove"]').requestSubmit()`);
  await page.waitFor(() => page.eval(`/avatar=removed/.test(location.search)`), 10000);
  await page.goto(`${BASE}/`);
  check("avatar: taking it away brings the initials back at once",
        await page.eval(`!document.querySelector('.nn-mine__me .nn-avatar__img') && !!document.querySelector('.nn-mine__me svg')`));
}

/** A friend sweats a race against the ghost. */
async function raceSweatChecks(shooter) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const friend = await secondBrowser();
  await friend.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/`);
  await sleep(1500);
  const sees = (pattern, ms = 10000) => friend.waitFor(
    () => friend.eval(`${pattern}.test(document.querySelector('main')?.innerText ?? '')`), ms);
  const press = async (label) => {
    await sleep(800);
    await shooter.eval(`[...document.querySelectorAll('.nn-race button')].find(x => x.innerText.replace(/\\s+/g, ' ').trim() === ${JSON.stringify(label)}).click()`);
  };

  await shooter.goto(`${BASE}/play`);
  await shooter.waitFor(() => shooter.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await shooter.eval(`document.querySelector('.nn-start-race__go').click()`);
  await shooter.waitFor(() => shooter.eval(`location.pathname.startsWith('/set/')`), 15000);
  const id = (await shooter.eval("location.pathname")).split("/")[2];
  check("sweat a race: it appears on a friend's home page by itself",
        await friend.waitFor(() => friend.eval(`!!document.querySelector('a[href="sweat/set/${id}"]')`), 12000));
  await friend.eval(`document.querySelector('a[href="sweat/set/${id}"]').click()`);
  // A phone opens on The Rail; the score is the other tab.
  await friend.waitFor(() => friend.eval(`!!document.querySelector('.nn-therail__tabs')`), 10000);
  await friend.eval(`[...document.querySelectorAll('.nn-therail__tabs button')].find(b => /Score/.test(b.textContent))?.click()`);
  await sleep(300);
  check("sweat a race: the rail sees who is up", await sees(/to break/));
  check("sweat a race: the shooter sees 1 on the rail",
        await shooter.waitFor(() => shooter.eval(`/1 on the rail/.test(document.querySelector('.nn-play__top').innerText)`), 8000));

  await shooter.eval(`document.querySelectorAll('.nn-race__ball')[3].click()`);
  await sleep(700);
  check("sweat a race: a tapped ball is not shown until it is recorded", await sees(/to break/, 300));
  await press("Break 4 down");
  check("sweat a race: the balls still up arrive by themselves",
        await friend.waitFor(() => friend.eval(`document.querySelectorAll('.nn-sweat-race__balls li').length === 8`), 8000));
  await press("Ran out");
  check("sweat a race: so does the score", await sees(/ran out/), "");

  await shooter.eval(`document.querySelector('.nn-play__more').open = true`);
  await sleep(300);
  for (const label of [/Delete set/, /Yes, delete/]) {
    await shooter.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => ${label}.test(b.textContent)).click()`);
    await sleep(600);
  }
  check("sweat a race: a deleted race just ends", await sees(/Game ended/));
}

/** Pages with several forms: a post must not trip over the forms it did not send. */
async function formChecks(page) {
  const submit = (selector, value) => page.eval(`(() => {
    const box = document.querySelector('${selector}');
    if (!box) return false;
    box.value = '${value}';
    box.form.querySelector('button[type=submit]').click();
    return true;
  })()`);
  const says = (pattern) => page.waitFor(() => page.eval(`${pattern}.test(document.querySelector('main')?.innerText ?? '')`), 10000);

  await page.goto(`${BASE}/friends?tab=find`);
  await submit("#search-query", "rookie_brad");
  check("friends: searching for a player finds them", await says(/rookie_brad/));

  await page.goto(`${BASE}/communities`);
  const url = await page.eval(`[...document.querySelectorAll('a[href*="communities/"]')].find(a => /Pocket Sports/.test(a.textContent))?.getAttribute('href')`);
  await page.goto(new URL(url, `${BASE}/`).href);
  await submit("#invite-display-name", "nobody_by_this_name");
  check("community: inviting answers instead of failing", await says(/no player|not found|No such/i),
        (await page.eval(`document.body.innerText`)).slice(0, 120));
}

/** The Email page: its forms post from a real browser, which a direct request cannot show (DEF-039). */
async function emailChecks(page) {
  const alert = () => page.eval(`[...document.querySelectorAll('main .alert, .nn-auth-card .alert')].map(a => a.textContent.trim()).join(' | ')`);
  await page.goto(`${BASE}/settings/email`);
  await page.eval(`document.querySelector('#email-notify').form.querySelector('button[type=submit]').click()`);
  check("email: the notification switch saves", await page.waitFor(async () => /Saved/.test(await alert()), 8000), await alert());

  await page.goto(`${BASE}/settings/email`);
  await page.eval(`(() => {
    const set = (q, v) => { const e = document.querySelector(q); e.value = v; e.dispatchEvent(new Event('change', { bubbles: true })); };
    set('#new-email', 'somebody.new@players.winnerbreaks.com'); set('#email-password', 'not-my-password');
    document.querySelector('#new-email').form.querySelector('button[type=submit]').click();
  })()`);
  check("email: changing the address needs the password", await page.waitFor(async () => /password isn.t right/.test(await alert()), 8000), await alert());
  check("email: and nothing is waiting after a refusal", !/Waiting for you/.test(await page.eval(`document.querySelector('main').innerText`)));
}

/** The score footer for streaming: a link a streaming app shows without signing in, updating as frames finish. */
async function overlayChecks(page) {
  await page.goto(`${BASE}/settings/stream`);
  await page.eval(`[...document.querySelectorAll('main button')].find(b => /Make my link|Make a new link/.test(b.textContent)).click()`);
  await page.waitFor(() => page.eval(`!!document.querySelector('#overlay-link')`), 8000);
  const link = await page.eval(`document.querySelector('#overlay-link').value`);
  check("overlay: the settings page gives a link", /\/overlay\/[A-Za-z0-9_-]{40,}$/.test(link), link);

  await page.goto(`${BASE}/play`);
  await page.waitFor(() => page.eval(`!!document.querySelector('.nn-start__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await page.eval(`document.querySelector('.nn-start__go').click()`);
  await page.waitFor(() => page.eval(`/\\/games\\/.*\\/play/.test(location.pathname)`), 15000);
  await sleep(2000);
  const key = (k) => page.eval(`document.dispatchEvent(new KeyboardEvent('keydown', { key: '${k}', bubbles: true }))`);
  const frame = async (...balls) => {
    for (const b of balls) { await key(b); await sleep(250); }
    await key("Enter"); await sleep(1100);   // Break
    await key("Enter"); await sleep(1500);   // Finish
  };
  await frame("1", "2");

  const viewer = await secondBrowser();   // a streaming app: not signed in
  const footer = () => viewer.eval(`document.querySelector('.nn-footer')?.innerText.replace(/\\s+/g, ' ') ?? ''`);
  await viewer.goto(link);
  check("overlay: a streaming app sees the live game's score without signing in",
        await viewer.waitFor(async () => /Frame 2 of 9/.test(await footer()), 10000), await footer());
  check("overlay: the page is see-through", await viewer.eval(
    `getComputedStyle(document.body).backgroundColor === 'rgba(0, 0, 0, 0)' && getComputedStyle(document.documentElement).backgroundColor === 'rgba(0, 0, 0, 0)'`));

  await frame("3");
  check("overlay: it follows the game without a reload", await viewer.waitFor(async () => /Frame 3 of 9/.test(await footer()), 10000), await footer());

  await page.goto(`${BASE}/settings/stream`);
  await page.eval(`[...document.querySelectorAll('main button')].find(b => /Make a new link/.test(b.textContent)).click()`);
  await page.waitFor(() => page.eval(`document.querySelector('#overlay-link')?.value !== ${JSON.stringify(link)}`), 8000);
  check("overlay: a new link blanks the old one at once, still open in the streaming app",
        await viewer.waitFor(async () => (await footer()) === "", 8000), await footer());
  await viewer.goto(link);
  await sleep(2500);
  check("overlay: and the old one shows nothing when opened again", (await footer()) === "", await footer());

  await page.eval(`[...document.querySelectorAll('main button')].find(b => /Turn it off/.test(b.textContent)).click()`);
  await page.waitFor(() => page.eval(`!!document.querySelector('main button') && /Make my link/.test(document.querySelector('main').innerText)`), 8000);

  // Leave the game as it was found.
  await page.goto(`${BASE}/play`);
  await sleep(1500);
  const resume = await page.eval(`[...document.querySelectorAll('a[href*="/games/"]')].map(a => a.getAttribute('href')).find(h => /play$/.test(h))`);
  if (resume) {
    await page.goto(new URL(resume, `${BASE}/`).href);
    await sleep(2000);
    await page.eval(`document.querySelector('.nn-play__more').open = true`);
    await sleep(300);
    await page.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => /Abandon/.test(b.textContent)).click()`);
    await sleep(600);
    await page.eval(`document.querySelector('.nn-play__menu-danger').click()`);
    await sleep(1500);
  }
}

/** The administrators' page: for carey here, and a missing page for anybody else. */
async function adminChecks(page) {
  await page.goto(`${BASE}/admin`);
  check("admin: an administrator sees the accounts and whether each email is verified",
        await page.eval(`document.querySelector('h1')?.textContent === 'Admin' && document.querySelectorAll('.nn-admin__table tbody tr').length > 5 && /verified/i.test(document.querySelector('.nn-admin__table').innerText)`));
  check("admin: no email address is on the page", await page.eval(`!document.querySelector('main').innerText.includes('@')`));
  await page.goto(`${BASE}/menu`);
  check("admin: the menu links to it", await page.eval(`!!document.querySelector('.nn-menu a[href="/admin"]')`));

  const other = await secondBrowser();
  await other.goto(`${BASE}/mock/signin-as?displayName=tom&returnUrl=/`);
  await sleep(1000);
  const answer = (path) => other.eval(`fetch('${path}').then(async r => r.status + ' ' + (await r.text()).length)`);
  const [admin, missing] = [await answer("/admin"), await answer("/no-such-page")];
  check("admin: anybody else gets what a page that is not there gets", admin === missing && admin.startsWith("404"), `${admin} | ${missing}`);
  await other.goto(`${BASE}/menu`);
  check("admin: and no link in their menu", await other.eval(`!!document.querySelector('.nn-menu') && !document.querySelector('a[href="/admin"], a[href="admin"]')`));
}

/** What somebody sees who has not signed in. Plain requests, so there is no cookie to forget about. */
async function signedOutChecks(page) {
  const resend = await (await fetch(`${BASE}/resend-verification`)).text();
  check("signed out: a verification link can be asked for whether or not one is required", /id="email"/.test(resend));
  const board = await (await fetch(`${BASE}/stats`)).text();
  const player = board.match(/players\/([0-9a-f-]{36})/)?.[1];
  const profile = await (await fetch(`${BASE}/players/${player}`)).text();
  check("signed out: a profile keeps recent games and when they played for signed-in players",
        /Sign in<\/a> to see recent games/.test(profile) && !/Last played|Recent matches|href="\/games\//.test(profile));
  await page.goto(`${BASE}/players/${player}`);
  check("signed in: the same profile shows them", await page.eval(`/Last played/.test(document.body.textContent) && !!document.querySelector('a[href^="/games/"]')`));
  const match = await fetch(`${BASE}/matches/${player}`, { redirect: "manual" });
  check("signed out: a match asks for a sign-in", match.status === 302 && /\/login/.test(match.headers.get("location") ?? ""), String(match.status));
  const guides = await (await fetch(`${BASE}/how-to-play`)).text();
  const slugs = [...guides.matchAll(/href="\/how-to-play\/([^"]+)"/g)].map((m) => m[1]);
  const opened = await Promise.all(slugs.map(async (slug) => /nn-howto__summary/.test(await (await fetch(`${BASE}/how-to-play/${slug}`)).text())));
  check("signed out: every game has a guide that opens", slugs.length >= 11 && opened.every(Boolean), slugs.join(", "));
  check("signed out: venues are public", (await fetch(`${BASE}/venues`)).status === 200);
}

/** A public community from start to finish: found, joined, voted in, looked after and deleted. */
async function communityChecks(owner) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const name = `Smoke ${Date.now()}`;
  const text = (p) => p.eval("document.querySelector('main')?.innerText ?? ''");
  const says = (p, pattern, ms = 10000) => p.waitFor(async () => pattern.test(await text(p)), ms);
  const fill = (p, fields, button) => p.eval(`(() => {
    const fields = ${JSON.stringify(fields)};
    let form;
    for (const [selector, value] of Object.entries(fields)) {
      const box = document.querySelector(selector);
      if (!box) return false;
      box.value = value;
      form = box.form;
    }
    (${JSON.stringify(button)} ? [...form.querySelectorAll('button')].find(b => b.textContent.includes(${JSON.stringify(button)})) : form.querySelector('button[type=submit]')).click();
    return true;
  })()`);
  const press = (p, label) => p.eval(`(() => {
    const b = [...document.querySelectorAll('main button')].find(x => x.textContent.trim() === ${JSON.stringify(label)});
    b?.click();
    return !!b;
  })()`);

  await owner.goto(`${BASE}/communities/new`);
  await owner.eval(`document.querySelector('#community-results').click()`);
  await fill(owner, { "#community-name": name, "#community-slug": name.toLowerCase().replace(" ", "-") });
  check("community: the owner lands on the new one", await says(owner, /Community created/));
  const path = await owner.eval("location.pathname");

  const member = await secondBrowser();
  await member.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/communities`);
  check("community: the list shows public ones before anybody searches",
        await member.eval(`document.querySelectorAll('section[aria-label="Browse public communities"] .nn-community-card').length > 1`));
  await fill(member, { "#browse-query": name.split(" ")[1] });
  check("community: part of the name finds it",
        await member.waitFor(() => member.eval(`!!document.querySelector('section[aria-label="Browse public communities"] a[href="${path}"]')`), 10000));
  await member.goto(`${BASE}${path}`);
  await press(member, "Join community");
  check("community: one press joins it", await says(member, /You joined the community/));

  // Results: each player decides, and only what is finished afterwards counts.
  for (const [who, p] of [["owner", owner], ["member", member]]) {
    await p.goto(`${BASE}${path}`);
    check(`results: nothing of the ${who}'s is shown unasked`, /Your results don.t show here/.test(await text(p)));
    await press(p, "Show my results");
    check(`results: the ${who} can switch theirs on`, await says(p, /Your results show here/));
  }
  await owner.goto(`${BASE}/play`);
  await owner.waitFor(() => owner.eval(`!!document.querySelector('.nn-start-race__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await owner.eval(`(() => {
    const s = document.querySelector('#race-opponent');
    s.value = [...s.options].find(o => o.text === ${JSON.stringify(FRIEND)}).value;
    s.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(600);
  await owner.eval(`(() => {
    const n = document.querySelector('#race-length-mine');
    n.value = '1';
    n.dispatchEvent(new Event('change', { bubbles: true }));
  })()`);
  await sleep(600);
  await owner.eval(`document.querySelector('.nn-start-race__go').click()`);
  await owner.waitFor(() => owner.eval(`/Rack 1/.test(document.querySelector('.nn-play__frame')?.innerText ?? '')`), 15000);
  await sleep(1500);
  // A ball on the break, then the rest of the rack.
  await owner.eval(`document.querySelectorAll('.nn-race__ball')[0].click()`);
  await sleep(800);
  await owner.eval(`document.querySelector('.nn-play__finish').click()`);
  await owner.waitFor(() => owner.eval(`[...document.querySelectorAll('.nn-race button')].some(x => x.innerText.trim() === 'Ran out')`), 8000);
  await sleep(900); // past the double-tap guard
  await owner.eval(`[...document.querySelectorAll('.nn-race button')].find(x => x.innerText.trim() === 'Ran out').click()`);
  const won = await owner.waitFor(() => owner.eval(`/won 1/.test(document.querySelector('.nn-play__result')?.innerText ?? '')`), 10000);
  await member.goto(`${BASE}${path}`);
  const listed = await member.eval(`document.querySelector('.nn-results__list')?.innerText.replace(/\\s+/g, ' ') ?? ''`);
  check("results: a race between them is listed, with who won", won && listed.includes(FRIEND) && /1\s*won/.test(listed) && /9-ball/i.test(listed), listed);
  await press(member, "Stop showing my results");
  await says(member, /Your results don.t show here/);
  check("results: taking it back takes the race off the page", await member.eval(`!document.querySelector('.nn-results__list')`));

  await owner.goto(`${BASE}${path}/polls/new`);
  await fill(owner, { "#poll-title": "Which night?", "input[placeholder='Option 1']": "Tuesday", "input[placeholder='Option 2']": "Thursday" });
  check("poll: it is created", await says(owner, /Poll created/));

  await member.goto(`${BASE}${path}`);
  await fill(member, { "#message-body": "posted with a poll open" });
  check("poll: an open one does not break the rest of the page", await says(member, /posted with a poll open/),
        (await text(member)).slice(0, 80));
  await member.eval(`document.querySelectorAll('.nn-poll-card__radio')[1].click()`);
  await press(member, "Vote");
  check("poll: a vote is taken", await says(member, /vote has been recorded/));
  await owner.goto(`${BASE}${path}`);
  await press(owner, "Close now and show the result");
  check("poll: the owner can close it", await says(owner, /Poll closed/));
  await member.goto(`${BASE}${path}`);
  check("poll: and everyone sees the result", /Thursday[\s\S]*\b1\b/.test(await text(member)) && /voted/.test(await text(member)));

  check("community: its settings are the owner's alone", await (async () => {
    await member.goto(`${BASE}${path}/settings`);
    return says(member, /isn.t yours to change/);
  })());
  await owner.goto(`${BASE}${path}`);
  await press(owner, `Remove ${FRIEND}`);
  check("community: the owner can remove a member", await says(owner, /Member removed/));
  await member.goto(`${BASE}${path}`);
  await press(member, "Join community");
  check("community: who then cannot walk back in", await says(member, /You were removed/));

  await owner.goto(`${BASE}${path}/settings`);
  await fill(owner, { "#community-description": "Changed by the smoke test" }, "Save");
  check("community: the owner can change it", await says(owner, /Changed by the smoke test/));
  await owner.goto(`${BASE}${path}/settings`);
  await fill(owner, { "#delete-name": "something else" }, "Delete");
  check("community: deleting needs its name", await says(owner, /nothing was deleted/));
  await fill(owner, { "#delete-name": name }, "Delete");
  check("community: and then it is gone", await says(owner, /Community deleted/));
}

/** A count in the menu of a page that stays open: it has to come and go by itself (DEF-036). */
async function notificationChecks(page) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const badge = (p) => p.eval(`(() => {
    const b = document.querySelector('[data-notification-badge]');
    return !b || b.style.display === 'none' ? 0 : Number(b.textContent.trim());
  })()`);
  const shows = (count, ms = 3000) => page.waitFor(async () => (await badge(page)) === count, ms, 50);
  // An in-app link: the page changes and the menu stays.
  const follow = async (href) => {
    await page.eval(`document.querySelector('a[href="${href}"]').click()`);
    await page.waitFor(() => page.eval(`location.pathname === '/${href.replace(/^\//, "")}'`), 10000);
  };

  await page.goto(`${BASE}/notifications`);
  await page.goto(`${BASE}/venues`);
  await sleep(2500); // the menu's circuit
  check("notifications: nothing is waiting to begin with", (await badge(page)) === 0);

  const friend = await secondBrowser();
  await friend.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/venues`);
  await sleep(1500);
  // One flag, then replies to it: a player may send only five flags an hour.
  await friend.eval(`document.querySelector('[data-nn-feedback-open]').click()`);
  await friend.waitFor(() => friend.eval(`document.getElementById('nn-feedback')?.open === true`), 5000);
  await friend.eval(`[...document.querySelectorAll('.nn-feedback__choice')].find(b => /idea/i.test(b.textContent)).click()`);
  const saved = await friend.waitFor(() => friend.eval(`document.querySelector('[data-nn-feedback-saved]')?.hidden === false`), 8000);
  const number = Number((await friend.eval(`document.querySelector('[data-nn-feedback-name]').textContent`)).replace(/\D/g, ""));
  check("notifications: one shows on an open page by itself", saved && await shows(1), `saved ${saved}, ${await badge(page)}`);

  const reply = async () => {
    await friend.goto(`${BASE}/feedback/${number}`);
    await friend.eval(`(() => {
      const form = document.querySelector('main form[action$="/${number}/note"]');
      form.querySelector('textarea').value = 'smoke reply';
      form.requestSubmit();
    })()`);
  };
  await reply();
  check("notifications: and so does the next", await shows(2, 8000), String(await badge(page)));

  await follow("notifications");
  check("notifications: opening the list clears the count without a reload", await shows(0), String(await badge(page)));
  await follow("venues");
  await reply();
  check("notifications: one that arrives straight after still shows", await shows(1, 8000), String(await badge(page)));
  await page.goto(`${BASE}/feedback`);
  await sleep(2500);
  check("notifications: the feedback list on its own clears nothing", (await badge(page)) === 1);
  await page.eval(`document.querySelector('a[href$="feedback/${number}"]').click()`);
  check("notifications: opening the item clears the one about it", await shows(0, 5000), String(await badge(page)));
}

/** Two members of a community, one board. */
async function boardChecks(writer) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  await writer.goto(`${BASE}/communities`);
  const url = await writer.eval(`[...document.querySelectorAll('a[href*="communities/"]')].find(a => /Pocket Sports/.test(a.textContent))?.getAttribute('href')`);
  if (!url) { check("board: Pocket Sports is listed", false); return; }
  const path = new URL(url, `${BASE}/`).pathname;
  const list = (page) => page.eval(`document.querySelector('.nn-board-messages__list')?.innerText ?? ''`);

  // A member with some other page open, and nothing waiting.
  const member = await secondBrowser();
  await member.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/notifications`);
  await member.goto(`${BASE}/venues`);
  await sleep(2500);
  const bell = () => member.eval(`(() => {
    const b = document.querySelector('[data-notification-badge]');
    return !b || b.style.display === 'none' ? 0 : Number(b.textContent.trim());
  })()`);

  // Markup has to come out as the characters that were typed.
  const text = `smoke ${Date.now()} <b>not bold</b>`;
  await writer.goto(`${BASE}${path}`);
  await writer.eval(`(() => {
    const box = document.querySelector('#message-body');
    box.value = ${JSON.stringify(text)};
    box.form.querySelector('button').click();
  })()`);
  check("board: a message is posted and shown as typed",
        await writer.waitFor(async () => (await list(writer)).includes(text), 10000), await list(writer));
  check("board: a member hears of it on an open page by itself",
        await member.waitFor(async () => (await bell()) === 1, 5000, 50), String(await bell()));
  check("board: markup in a message is never rendered",
        await writer.eval(`!document.querySelector('.nn-board-messages__list b')`));

  const reader = await secondBrowser();
  await reader.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/`);
  check("home: a new message shows for the other member",
        await reader.waitFor(() => reader.eval(`document.querySelector('.nn-mine')?.innerText.includes(${JSON.stringify(text)})`), 10000));
  await reader.goto(`${BASE}${path}`);
  check("board: the other member reads it, and cannot delete it",
        (await list(reader)).includes(text)
        && await reader.eval(`![...document.querySelectorAll('.nn-board-messages__list li')].find(li => li.innerText.includes(${JSON.stringify(text)})).querySelector('button')`));
  check("board: reading it clears the count on that member's other page too",
        await member.waitFor(async () => (await bell()) === 0, 5000, 50), String(await bell()));
  await reader.goto(`${BASE}/`);
  check("home: once read, it is not new any more",
        await reader.eval(`!document.querySelector('.nn-mine').innerText.includes(${JSON.stringify(text)})`));

  const stranger = await secondBrowser();
  await stranger.goto(`${BASE}/mock/signin-as?displayName=rookie_brad&returnUrl=${path}`);
  check("board: someone who is not a member does not see it",
        await stranger.eval(`!document.body.innerText.includes(${JSON.stringify(text)})`));

  await writer.eval(`[...document.querySelectorAll('.nn-board-messages__list li')].find(li => li.innerText.includes(${JSON.stringify(text)})).querySelector('button').click()`);
  check("board: the author can delete it",
        await writer.waitFor(async () => !(await list(writer)).includes(text), 10000));
}

/** One player scores; a friend in another browser sweats it. */
async function sweatChecks(shooter) {
  const FRIEND = process.env.UX_SMOKE_FRIEND || "tom";
  const body = (page) => page.eval("document.querySelector('main')?.innerText ?? ''");
  const sees = (page, pattern, ms = 12000) => page.waitFor(async () => pattern.test(await body(page)), ms);
  const railShows = (page, pattern, ms = 12000) => page.waitFor(
    () => page.eval(`${pattern}.test(document.querySelector('.nn-play__top')?.innerText ?? '')`), ms);

  const friend = await secondBrowser();
  await friend.goto(`${BASE}/mock/signin-as?displayName=${FRIEND}&returnUrl=/`);
  check("home: is about the player who is signed in",
        await friend.waitFor(() => friend.eval(`document.querySelector('.nn-mine h1')?.textContent === '${FRIEND}'`)));
  await sleep(1500); // the live list's circuit

  // A new game shows up on the friend's home page without a reload.
  await shooter.goto(`${BASE}/play`);
  await shooter.waitFor(() => shooter.eval(`!!document.querySelector('.nn-start__go') && !!window.Blazor`), 20000);
  await sleep(1500);
  await shooter.eval(`document.querySelector('.nn-start__go').click()`);
  await shooter.waitFor(() => shooter.eval(`/\\/games\\/.*\\/play/.test(location.pathname)`), 15000);
  const gameId = (await shooter.eval("location.pathname")).split("/")[2];
  await shooter.waitFor(() => shooter.eval(`!!document.querySelector('[data-ball="2"], .nn-rack__ball, .nn-play__finish')`), 15000);
  // The rest needs the shooter's switch on, whatever it was left at.
  await sleep(1500);
  if (await shooter.eval(`(() => { const b = [...document.querySelectorAll('.nn-play__menu button')].find(x => /sweat my games: off/.test(x.textContent)); b?.click(); return !!b; })()`))
    await sleep(1500);
  check("sweat: the game appears on a friend's home page by itself",
        await friend.waitFor(() => friend.eval(`!!document.querySelector('a[href="sweat/${gameId}"]')`), 12000));

  await friend.eval(`document.querySelector('a[href="sweat/${gameId}"]').click()`);
  check("sweat: one tap puts them on the rail", await sees(friend, /Shooting frame 1/), await body(friend));
  check("sweat: the shooter sees 1 on the rail", await railShows(shooter, /1 on the rail/));
  check("sweat: and who it is, by name",
        await shooter.waitFor(() => shooter.eval(`(document.querySelector('.nn-play__top .nn-rail-count')?.getAttribute('title') ?? '').includes('${FRIEND}')`), 8000));
  check("sweat: the rail sees who is on it, by name", await sees(friend, new RegExp(`On the rail:[\\s\\S]{0,20}${FRIEND}`)), await body(friend));

  // The shooter's camera, when this site has the video keys.
  if (await shooter.eval(`!!document.querySelector('[data-nn-camera]')`)) {
    const status = () => shooter.eval(`document.querySelector('.nn-camera__status')?.textContent ?? ''`);
    const playing = () => friend.eval(`(() => { const v = document.querySelector('.nn-camera-watch__video');
      return !!v && v.videoWidth > 0 && !v.paused; })()`);
    // A phone first: it stands on a tripod and does both jobs.
    const fits = () => shooter.eval(`(() => {
      const r = [...document.querySelectorAll('.nn-play__live button')].filter(b => b.offsetParent).map(b => b.getBoundingClientRect());
      const title = document.querySelector('.nn-play__frame');
      return r.length >= 3 && r.every(b => b.left >= 0 && b.right <= innerWidth && b.height >= 36)
        && title.getBoundingClientRect().height < 2 * parseFloat(getComputedStyle(title).fontSize); })()`);
    await shooter.send("Emulation.setDeviceMetricsOverride", { width: 390, height: 844, deviceScaleFactor: 1, mobile: true });
    await sleep(400);
    check("camera: a phone has the stream, sound and Rail buttons, and the title keeps its line", await fits());
    await shooter.send("Emulation.setDeviceMetricsOverride", { width: 844, height: 390, deviceScaleFactor: 1, mobile: true });
    await sleep(400);
    check("camera: on its side too, without the menu column", await fits()
          && await shooter.eval(`getComputedStyle(document.querySelector('.nn-sidebar')).display === 'none'`));
    await shooter.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
    await sleep(400);
    check("camera: the button shows on a laptop",
          await shooter.eval(`getComputedStyle(document.querySelector('[data-nn-camera]')).display !== 'none'`));
    // With the room's sound (a made-up microphone too).
    if (await shooter.eval(`/Sound off/.test(document.querySelector('[data-nn-sound]')?.textContent ?? '')`)) {
      await shooter.eval(`document.querySelector('[data-nn-sound]').click()`);
      await sleep(400);
    }
    await shooter.eval(`document.querySelector('[data-nn-camera]').click()`);
    check("camera: the shooter's camera goes live, with sound",
          await shooter.waitFor(async () => /Live on the rail, with sound/.test(await status()), 20000), await status());
    check("camera: a friend sweating sees it without a reload", await friend.waitFor(playing, 20000), await body(friend));
    check("camera: the friend's sound stays off until they turn it on",
          await friend.waitFor(() => friend.eval(`!!document.querySelector('[data-nn-hear]') && document.querySelector('.nn-camera-watch__video').muted`), 8000));
    await friend.eval(`document.querySelector('[data-nn-hear]').click()`);
    check("camera: one tap and they hear the room",
          await friend.waitFor(() => friend.eval(`!document.querySelector('.nn-camera-watch__video').muted
            && document.querySelector('.nn-camera-watch__video').srcObject?.getAudioTracks().length === 1`), 8000));
    await shooter.eval(`document.querySelector('.nn-camera__hide').click()`);
    check("camera: the player puts the picture away and the friend still sees it",
          await shooter.waitFor(() => shooter.eval(`document.querySelector('.nn-camera__preview').hidden`), 5000) && await playing());
    await shooter.eval(`document.querySelector('[data-nn-camera]').click()`);
    check("camera: tapping Streaming brings it back, and never ends the stream",
          await shooter.waitFor(() => shooter.eval(`!document.querySelector('.nn-camera__preview').hidden`), 5000) && await playing());
    const onVideo = () => friend.eval(`!!document.querySelector('.nn-camera-watch__score .nn-footer')`);
    check("camera: the score is laid over the video, see-through",
          await friend.waitFor(onVideo, 5000) && await friend.eval(
            `parseFloat(document.querySelector('.nn-camera-watch__score').style.opacity) < 1`));
    const level = (v) => friend.eval(`(() => { const r = document.querySelector('.nn-camera-watch__level input');
      r.value = '${v}'; r.dispatchEvent(new Event('input', { bubbles: true })); })()`);
    await level(0);
    check("camera: the viewer can turn the score off", await friend.waitFor(async () => !(await onVideo()), 5000));
    await level(70);
    check("camera: and back on", await friend.waitFor(onVideo, 5000));
    // The same player, signed in on a second device: streaming from one, The Rail on the other.
    const laptop = await secondBrowser();
    await laptop.goto(`${BASE}/mock/signin-as?displayName=${PLAYER}&returnUrl=/sweat/${gameId}`);
    check("camera: the player sees their own stream on another device", await laptop.waitFor(() => laptop.eval(
      `(() => { const v = document.querySelector('.nn-camera-watch__video'); return !!v && v.videoWidth > 0 && !v.paused; })()`), 20000), await body(laptop));
    check("camera: and both devices stay signed in, with the friend still watching", await playing()
          && await shooter.eval(`/Live on the rail/.test(document.querySelector('.nn-camera__status').textContent)`)
          && await shooter.eval(`[...document.querySelectorAll('.nn-play__menu a')].some(a => a.getAttribute('href') === '/sweat/${gameId}')`));
    await laptop.goto("about:blank");
    await shooter.eval(`document.querySelector('.nn-camera__stop').click()`);
    await shooter.eval(`document.querySelector('[data-nn-sound]').click()`);   // leave it as it was: off
    check("camera: stopping it takes it off the friend's page",
          await friend.waitFor(() => friend.eval(`!document.querySelector('.nn-camera-watch')`), 10000));
  } else {
    console.log("  (camera: this site has no video keys; camera checks skipped)");
  }

  // The Rail: the rail types, the player sees a quiet count and reads it when they choose.
  await friend.eval(`(() => { const i = document.querySelector('.nn-railchat__say input');
    i.value = 'nice out'; i.dispatchEvent(new Event('input', { bubbles: true })); })()`);
  await sleep(400);
  await friend.eval(`document.querySelector('.nn-railchat__say button').click()`);
  check("rail: a friend on the rail says something", await sees(friend, /nice out/), await body(friend));
  const panel = () => shooter.eval(`document.querySelector('[data-nn-rail-panel]')?.textContent ?? ''`);
  check("rail: the player sees a quiet count, nothing pops up",
        await shooter.waitFor(async () => /1 new/.test(await panel()), 8000)
        && await shooter.eval(`document.querySelector('.nn-railpanel').hidden`), await panel());
  await shooter.eval(`document.querySelector('[data-nn-rail-panel]').click()`);
  check("rail: and reads it when they open The Rail",
        await shooter.waitFor(() => shooter.eval(`/nice out/.test(document.querySelector('.nn-railpanel')?.innerText ?? '')`), 5000));
  check("rail: the player can't type, they answer by voice",
        await shooter.eval(`!document.querySelector('.nn-railpanel .nn-railchat__say')`));
  await shooter.eval(`document.querySelector('[data-nn-rail-panel]').click()`);
  await sleep(300);

  // Entering a frame stays private until it is finished.
  await sleep(1200);
  const tap = (n) => shooter.eval(`document.dispatchEvent(new KeyboardEvent('keydown', { key: '${n}', bubbles: true }))`);
  await shooter.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 900, deviceScaleFactor: 1, mobile: false });
  await sleep(400);
  await shooter.eval(`document.querySelector('.nn-play__finish').click()`);   // a dry break
  await sleep(1200);
  await tap(1); await tap(2); await tap(3);
  const entered = await shooter.waitFor(() => shooter.eval(`/\\+3/.test(document.querySelector('.nn-play__finish')?.innerText ?? '')`), 8000);
  await sleep(800);
  const total = () => friend.eval(`document.querySelector('.nn-sweat__total')?.textContent`);
  check("sweat: a frame being entered is not shown to the rail", entered && (await total()) === "0", await total());

  await shooter.eval(`document.querySelector('.nn-play__finish').click()`);
  check("sweat: the finished frame arrives without a reload",
        await friend.waitFor(async () => (await total()) === "3", 8000), await total());
  check("sweat: the rail sees the next frame being shot", await sees(friend, /Shooting frame 2/));

  // A stranger is turned away.
  const stranger = await secondBrowser();
  await stranger.goto(`${BASE}/mock/signin-as?displayName=rookie_brad&returnUrl=/sweat/${gameId}`);
  check("sweat: someone who is not a friend cannot watch", await sees(stranger, /Not on the table/));

  // ...but can ask to join, and a player lets them in from the request in their notifications.
  await stranger.eval(`[...document.querySelectorAll('button')].find(b => /Ask to join the rail/.test(b.textContent))?.click()`);
  check("rail: somebody who is nobody's friend can ask to join", await sees(stranger, /Asked/), await body(stranger));
  const answerer = await secondBrowser();
  await answerer.goto(`${BASE}/mock/signin-as?displayName=${PLAYER}&returnUrl=/rail/requests`);
  check("rail: the player sees who is asking", await sees(answerer, /rookie_brad/), await body(answerer));
  await sleep(1200);
  await answerer.eval(`[...document.querySelectorAll('button')].find(b => /Let in/.test(b.textContent)).click()`);
  check("rail: let in, they're on the rail without a reload", await sees(stranger, /Shooting frame/, 12000), await body(stranger));

  // The shooter switches it off mid-game.
  const menu = async (pattern) => {
    await shooter.eval(`document.querySelector('.nn-play__more').open = true`);
    await sleep(300);
    await shooter.eval(`[...document.querySelectorAll('.nn-play__menu button')].find(b => ${pattern}.test(b.textContent)).click()`);
    await sleep(500);
  };
  await menu(/sweat my games: on/);
  check("sweat: switching it off takes the game off the table", await sees(friend, /Game ended/));
  const onRail = () => shooter.eval(`document.querySelector('.nn-play__top .nn-rail-count')?.getAttribute('title') ?? ''`);
  check("sweat: and the friend is off the rail, while the one let in stays",
        await shooter.waitFor(async () => { const t = await onRail(); return !t.includes(FRIEND) && t.includes('rookie_brad'); }, 8000),
        await onRail());
  await menu(/sweat my games: off/);

  await menu(/Abandon/);
  await shooter.eval(`document.querySelector('.nn-play__menu-danger').click()`);
  await shooter.waitFor(() => shooter.eval(`location.pathname === '/play'`), 10000);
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
