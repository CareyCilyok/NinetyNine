# NinetyNine — Accessibility audit, pass 2 (WCAG 2.2 AA), 2026-12-12

Second pass over the tree at `66c6347`, after the scoring-screen rebuild and the shell changes.
Companion to [04-accessibility-audit.md](04-accessibility-audit.md); finding IDs from that
document (S-nn, R-nn, A-nn) are reused, new findings are numbered `N-`, `F-` (forms),
`M-` (match play), `H-` (shell), `O-` (other pages).

## 1. Method and limits

- Headless Chromium driven over the DevTools protocol against `http://localhost:5099`
  (Development, signed in as the seeded player `carey`). Computed styles, bounding boxes,
  `Accessibility.getFullAXTree`, real `Input.dispatchKeyEvent` key presses, and a
  `MutationObserver` on every `[role=status]` / `[aria-live]` node to record what changes
  and when.
- Viewports: 320x568, 360x740, 390x844 (touch), 568x320 / 740x360 / 844x390 (landscape touch),
  768x1024, 1024x768, 1280x900, plus 640x450 and 320x256 as the 200 % and 400 % zoom
  equivalents of a 1280-wide desktop.
- **No screen reader was available.** Everything said about announcements is *by
  accessibility tree and live-region inspection, not heard*.
- `axe-core` / `pa11y` are not installed; contrast is computed from composited computed
  colours (WCAG relative luminance), not from a rule engine.
- State touched in the dev database: frame 6 of one in-progress game of `carey`'s was
  committed and undone twice (left as found: frame 6 open, nothing entered). The profile,
  venue and community forms were submitted **invalid only**; nothing was created or changed
  (profile display name verified unchanged after the test).
- Captures: `screenshots/review/pass2-a11y/`.

## 2. Verdict

The rebuilt solo scoring screen clears every P0 from pass 1 and all but one of its P1s. It
introduces one new Level A failure (2.1.4, the single-key shortcuts), one focus-order
regression (focus is dropped after every commit), and a handful of name/status gaps. Forms
across the app identify errors in text and set `aria-invalid`, but never associate the
message with its field and never move focus to the error. Sections 5–7 cover match play,
the shell and the remaining pages.

## 3. Scoring screen (`/games/{id}/play`)

### 3.1 Status of the pass-1 findings

| ID | Pass-1 finding | Now | Evidence |
|---|---|---|---|
| S-01 | Balls 1–8 unpainted on phones (duplicate gradient ids) | **Fixed** | 0 duplicate element ids on the page; balls render coloured at 320/360/390 (`play-390-edit.png`) |
| S-02 | Desktop ball picker clipped | **Not applicable** to the solo screen (picker removed). Match play: see §5 | |
| S-03 | Landscape phone: commit off-screen | **Fixed** | 844x390, 740x360, 568x320: rack and commit bar fully inside the viewport; smallest ball 83x44 at 568x320 |
| S-04 | 14 invisible Tab stops in the closed drawer | **Fixed**: closed sidebar is `visibility: hidden`; 0 hidden stops, and its `nav` is out of the accessibility tree | §6 |
| S-05 | Focus to `<body>` after closing the picker | Picker gone; **replaced by N-02** (focus dropped after Finish) | |
| S-06 | Title always "NinetyNine" | **Fixed**, with a defect: `Frame 6 of 9 · 31 — NinetyNine` on load, but it never updates (N-08) | |
| S-07 | `--nn-text-tertiary` 4.28:1 | **Fixed** on this screen: lowest enabled text pair is 6.60:1 | |
| S-08 | Active cell 3.16:1 | **Fixed**: active strip cell `#e8ecef` on `#5a4520`, 7.66:1 | |
| S-09 | Up to six announcements per commit | **Fixed**: two mutations per commit (`Total 34/99`, then `Frame 6 saved: +3 Edit`); nothing fires on ball taps | Gaps: N-03, N-05, N-06 |
| S-10 | `.btn` 13.33 px | **Fixed**: Finish 18 px/700. `html { font-size: 16px }` is still fixed (A-09 open) | |
| S-11 | 9 px labels | Moot here. Smallest text is 11 px (strip frame number and running total, `×2`, `no bonus`) at 7.6–9.4:1 | |
| S-12 | Weak focus ring on `.btn` | **Fixed**: Finish/Undo 3 px `#e8ecef`, 13.79:1; every other control 2 px `#1fb892` offset 2 px, 6.5–7.14:1; no focused control obscured at any stop | |
| S-13 | Label in Name | **Fixed** for break, scratch, all nine, clear, finish. Residual: Undo (N-10) | |
| S-14 | Frame strip as a fake tablist | **Fixed**: `list "Frames"` of plain buttons | New gap N-04 |
| S-15 | No `h1` | **Fixed**: `h1` "Frame 6 of 9" | |
| S-17 | Picker 9-ball without "worth 2" | Moot here; rack 9-ball is "Ball 9, worth 2 points, not pocketed" | |
| S-18 | Commit before input in focus order | **Fixed**: order is options, frames 1–n, break, scratch, balls 1–9, clear, all nine, undo, finish (20 stops at frame 6) | |
| S-19 | 16 disabled duplicate buttons | **Fixed**: unplayed frames are text | but silent, N-04 |
| S-20 | `aria-label` on role-less elements | Old instances gone; **reintroduced** in the strip (N-04) | |
| S-21 | Tile boundary 1.17:1 | Improved to 2.17:1. Not a failure: the ball graphic identifies the control | |
| S-22 | Frame 9 cannot be undone | From code only (`Play.razor:128-131, 134`): the completed game stays on the page and every frame is editable. Not driven live — it would have completed a real game | |
| R-01, R-02 | Reconnect overlay | **Fixed** (script path exercised; real drop not reproduced) | §6 |

### 3.2 Contrast (dark theme), measured at 390x844; 320 and 360 are identical

| Pair | Colours | Size | Ratio | |
|---|---|---|---|---|
| Strip, finished cell: frame no. / running total | `#a9b2b9` on `#1c2024` | 11 px/400 | 7.61 | pass |
| Strip, finished cell: frame score | `#e8ecef` on `#1c2024` | 14 px/700 | 13.79 | pass |
| Strip, gold active cell (all three numerals) | `#e8ecef` on `#5a4520` | 11–14 px | 7.66 | pass |
| Total `31` / `/99` | `#e0b46c` / `#a9b2b9` on `#141719` | 36 / 14 px | 9.36 / 8.36 | pass |
| Break bar, off: label and `+1` | `#a9b2b9` on `#262b30` | 16 / 14 px | 6.63 | pass |
| Break bar, on: label / `+1` | `#e8ecef` / `#e0b46c` on `#5a4520` | 16 / 14 px | 7.66 / **4.73** | pass (0.23 of margin) |
| Break bar, disabled by Scratch | `#686f75` on `#262b30` (opacity 0.5) | 16 px | 2.78 | exempt (disabled); legible enough |
| Scratch, off: label / `no bonus` | `#a9b2b9` on `#262b30` | 16 / 11 px | 6.63 | pass |
| Scratch, on: label / `no bonus` | `#e8ecef` / `#a9b2b9` on `#2a0e0e` | 16 / 11 px | 15.14 / 8.36 | pass; border 6.51:1 against the page |
| `×2` badge | `#e0b46c` on `#141719` | 11 px/700 | 9.36 | pass |
| Clear, disabled / enabled | `#949ea6` / `#a9b2b9` on `#141719` | 16 px | 6.60 / 8.36 | pass |
| All nine | `#e0b46c` on `#141719` | 16 px | 9.36 | pass |
| Finish, enabled | `#0a1512` on `#1fb892` | 18 px/700 | 7.38 | pass |
| Finish, blocked ("Tap the ball made on the break") | `#a9b2b9` on `#262b30` | 18 px | 6.63 | pass — see N-03 for why the contrast is not the problem |
| "Frame 6 saved: +3" / its Edit button | `#e8ecef` / `#26d0a6` on `#141719` | 14 px | 15.15 / 9.14 | pass |
| "Editing frame 6" | `#e0b46c` on `#141719` | 14 px | 9.36 | pass |
| Options menu items | `#e8ecef` on `#2e353b` | 16 px | 10.47 | pass |
| Laptop side notes: `dt` / `kbd` | `#a9b2b9` on `#1c2024` / `#e8ecef` on `#262b30` | 12 px | 7.61 / 12.02 | pass |

Non-text: selected ball tile border 7.14:1 and fill 2.27:1 against the unselected tile, plus a
check mark — selection does not depend on colour. Break bar on: border 9.36:1 plus a check
mark. Scratch on: border 6.51:1, fill change only 1.0:1 against the page and **no glyph**;
the state is carried by the border colour (grey to red) and `aria-pressed`. That is a
1.4.1 margin case (N-11).

**No 1.4.3 or 1.4.11 failure on the scoring screen.**

### 3.3 Target size and spacing (2.5.8, 24x24 CSS px)

| Control | 320 wide | 360 wide | 390 wide | 1280 desktop |
|---|---|---|---|---|
| Strip cell (finished frame = Edit button) | 30.2 x 56, 3.1 px gap | 34.7 x 56 | 38 x 56, 3 px gap | 59.5 x 88 |
| Ball | 93.3 x 53.5 | 106.7 x 117 | 116.7 x 151.7 | 116.7 x 120 |
| Break / Scratch | 216 x 56 / 72 x 56 | — | 270 x 56 / 88 x 56 | same |
| Clear / All nine | 144 x 44 | — | 179 x 44 | 179 x 44 |
| Undo / Finish | 88 x 61 / 200 x 61 | — | 88 x 61 / 270 x 61 | 88 x 61 / 270 x 61 |
| Options `⋯` | 44 x 44 | 44 x 44 | 44 x 44 | 44 x 44 |
| "Edit" in the saved line | — | — | 52.8 x 32 | — |

Every target passes **2.5.8 (AA)** at 320, 360 and 390: the narrowest is the strip cell at
30.2 px, which is over the 24 px floor on its own, so the 3 px gap does not matter. The
strip cells fail the 44 px **2.5.5 (AAA)** floor at every phone width (30–38 px), and at
568x320 landscape they are 26.9 px. With a chalked finger a mis-tap on the neighbouring
frame is likely; the consequence is entering edit mode on the wrong frame, which Cancel
reverses, so this is a usability note and not an AA failure.

The strip cell fails 2.5.8 only at 320x256 (400 % zoom): 13.1 px wide — see N-07.

### 3.4 Keyboard and focus

Tab order at 1280x900 (20 stops inside `<main>`, none hidden, none obscured, all with a
visible ring — table above). Space and Enter toggle a focused ball; Enter on a focused
button or link is left to the button (`play-session.js:47`).

**N-01 — 2.1.4 Character Key Shortcuts (Level A): fails.** `play-session.js:35-58` binds
`1`–`9`, `b`, `s`, `c`, `a` on `document`. Measured:

| Focus is on | Key | Result |
|---|---|---|
| `<body>` | `1` | ball 1 toggled |
| Sidebar brand link (outside the scoring component) | `s` | Scratch toggled |
| same | `9` | ball 9 toggled |
| same | `c` | entry cleared |
| "Exit to history" link inside the open options menu | `a` | all nine balls set |

The shortcuts are printable single characters, are active wherever focus is (anything
except `input`/`textarea`/`select`/contenteditable), cannot be turned off and cannot be
remapped. None of the three 2.1.4 outs is met. The user this hurts is a speech-input user:
dictating "cab" into the page clears the entry, fills all nine balls and sets the break
bonus. The handler also ignores `event.repeat` (a held `1` toggles the ball at the key
repeat rate) and does not exclude Shift.

What satisfies it — any **one** of these is sufficient; (a)+(c) together is the
recommendation:

- **(a) Turn off.** A "Keyboard shortcuts" checkbox in the options menu, persisted
  (`nnPlay.save("keys", "off")`), read at the top of the handler. This alone meets 2.1.4.
- **(b) Remap** to include a non-printing modifier (Alt+1…9). Meets 2.1.4, defeats the
  purpose.
- **(c) Active only on focus.** Act only when `event.target.closest(".nn-play__entry, .nn-play__commit")`
  is non-null, give `.nn-rack` `tabindex="-1"`, and focus it on load and after each
  commit. The shortcuts then belong to a component and fire only while it has focus. This
  also fixes N-02. On its own it leaves an argument about whether a nine-button group is "a
  user interface component"; with (a) there is no argument.

Also add `if (event.repeat || event.shiftKey) return;`, and `aria-keyshortcuts="1"` … on the
controls so the bindings are discoverable outside the ≥1024 px side panel.

**N-02 — 2.4.3 Focus Order: focus position is lost on every commit.** Keyboard-only frame:
Space on Break, Tab, Tab, Space on ball 1, Tab to Finish, Enter. The frame commits; the
next Tab lands on **"Skip to main content"**. At 390 touch emulation `document.activeElement`
was `<body>` immediately after the commit; at 1280 it reported the re-rendered Finish
button but the sequential-navigation starting point had been reset. Cause: Finish is
`disabled` while `_committing` (`Play.razor:224`), and Chromium drops focus from a control
that becomes disabled. A Tab-only user re-walks the skip link, the options button and up to
nine strip cells for every frame — up to 180 extra key presses a game. The same happens
after activating "Edit" in the saved line: the button is removed from the DOM and focus
falls to `<body>`. Undo keeps focus (it stays on Undo).

Fix: do not use the `disabled` attribute for the in-flight state — use
`aria-disabled="true"` and ignore the click (the handlers already return early on
`_committing`). After a commit call `FocusAsync()` on the rack group (or the break bar);
after "Edit", on the rack; after Save/Cancel edit, on the rack.

**Options menu (`<details>`).** AX: `DisclosureTriangle "Game options"`, `expanded=false/true`
— name and state are correct. Enter/Space toggle; focus stays on the summary; Tab enters
the three items; 44 px rows. Escape does not close it and neither does a click outside; the
panel overlays frames 5–9 of the strip until the summary is activated again (N-09). The
two-step "Abandon game… / Yes, delete this game / Keep playing" swaps the buttons in
place; the swap is not announced and focus was not measured.

### 3.5 Name, role, state

- `list "Frames"` → five `button "Frame 1: scored 7, running total 7. Edit this frame."`
  with `pressed=false` → four `generic` nodes.
- **N-04 — 4.1.2 / 1.3.1.** The in-progress and unplayed cells are `<div aria-label="Frame 6, in progress: 0 so far, running total 31">`
  with every child `aria-hidden` (`ScoreStrip.razor:40-55`). `aria-label` on a role-less
  `div` is prohibited naming; Chromium computes it but exposes role `generic`, and NVDA and
  JAWS do not read names on generic containers. Expected result: four empty list items —
  the current frame and its pending points are not readable from the strip. (The Finish
  button's name does carry the pending points, which limits the damage.) Fix: drop the
  `aria-label` and the `aria-hidden`s on those cells and add a visually hidden sentence, or
  put the sentence in one `<span class="visually-hidden">` and hide the three numerals.
  Keep `aria-current="step"` on the `<li>`.
- **Edit mode.** Entering it sets `aria-pressed="true"` on that frame's strip button — the
  attribute is right. The name stays "… Edit this frame." so the reading is "Edit this
  frame, toggle button, pressed", which is intelligible. The status line gets "Editing
  frame 6" (announced, §3.6) and the entry region is renamed `region "Edit frame 6"`.
  Three things are not updated: the `h1` still reads "Frame 7 of 9", the title still reads
  frame 6 of the load, and frame 7 keeps `aria-current="step"` and its gold fill, so two
  cells are highlighted at once (gold outline on 6, gold fill on 7). See N-12.
- Balls: `button "Ball 9, worth 2 points, not pocketed", pressed=false`. State is in both
  the name and `aria-pressed`, so a screen reader says it twice ("not pocketed … not
  pressed"). Harmless; drop the state from the name if it is ever touched.
- `h1` accessible name is "Frame 6of 9" — the space before the `<span>` is lost
  (`Play.razor:60`). Cosmetic.
- Finish name: "Finish frame 6: 1 points, running total 32" — "1 points".

### 3.6 Status messages (4.1.3) — by live-region inspection, not heard

Two live regions on the screen: `p.nn-play__total` (`aria-live="polite" aria-atomic="true"`)
and `div.nn-play__notice` (`role="status"`).

| Action | Mutations recorded | Would be announced |
|---|---|---|
| Tap a ball / break / scratch / clear | none | nothing (the button's own state change only) |
| Finish frame | total, notice | "Total 34/99"; "Frame 6 saved: +3 Edit" |
| Edit (from the saved line or a strip cell) | notice | "Editing frame 6" |
| Tap a ball while editing | none | nothing |
| Cancel edit | notice emptied | nothing |
| Undo | total | "Total 31/99" only |
| Break set with no ball (Finish blocked) | none | nothing |
| Save failure | notice | the error text (from code, `Play.razor` error branch; not triggered) |

- **N-03 — 4.1.3 / 3.3.1.** When the entry is invalid (break bonus with no ball), Finish
  becomes `disabled` and its label becomes the instruction "Tap the ball made on the
  break". A disabled button is not in the Tab order, so a keyboard user Tabs from "All
  nine" to Undo and out of the page with no Finish and no explanation; nothing is written
  to the status line. Fix: `aria-disabled="true"` instead of `disabled` (keeps it
  focusable and readable), and write the reason to the status line when the state is
  entered.
- **N-05 — 4.1.3.** Undo and Cancel-edit produce no message. Undo is announced only as a
  changed total. Write "Frame 6 reopened" / "Edit cancelled" to the status line.
- **N-06 — 4.1.3 (minor).** The saved line's `Edit` button is inside the `role="status"`
  element, so its label is read as part of the message ("Frame 6 saved: +3 Edit") and an
  interactive control sits inside a live region. Move the button outside the status
  element (sibling in the same flex row).
- The total is a second live region that fires on the same commit. Two polite
  announcements per commit is acceptable; folding the total into the one status sentence
  ("Frame 6 saved, 3 points. Total 34.") and dropping `aria-live` from the total would make
  it one.

### 3.7 Reflow, text resize, spacing, orientation, motion

| Test | Result |
|---|---|
| 1.4.10 at 320x568 | Pass. No horizontal scroll, nothing clipped except the venue name (ellipsis: "Bumpers Billiards of Hunt…") |
| 200 % zoom (640x450) | Pass. Two-column layout, balls 94 px, Finish 206x61, all on screen |
| 400 % zoom (320x256) | **Fails — N-07.** See below |
| 1.3.4 landscape 844x390 / 740x360 / 568x320 | Pass at all three |
| 1.4.12 text spacing (390x844) | Pass. Top bar grows from 52 to 86 px, rack shrinks, nothing clipped |
| Root font 200 % (390x844) | Layout collapses: the rack box is 22 px high, ball rows run to y=1040 in an 844 viewport under `overflow: hidden`, Finish is 160x293. Unreachable today because `html { font-size: 16px }` overrides the user preference (A-09). **Fixing A-09 without fixing this breaks the screen for large-text users** — fix them together |
| `prefers-reduced-motion: reduce` | Pass. Every transition on the page computes to 0.00001 s; no animation runs |
| Pinch zoom | Allowed (`width=device-width, initial-scale=1.0`, no `user-scalable=no`) |

**N-07 — 1.4.10 Reflow.** At 320x256 (a 1280x1024 window at 400 %) the two-column
landscape layout is kept and the shell is `overflow: hidden` (`play-zoom400.png`): the
`h1` is clipped to "6 of 9", the options button sits under the break bar, the break label
is cut to "Ball on the brea", the rack overlaps Finish, Clear / All nine are hidden behind
the third ball row, that row is cut at the viewport edge (rack box y=8…280 in a 256 px
viewport), and strip cells are 13.1 px wide. Nothing can be scrolled into view. The
screen's "nothing scrolls" rule is the cause. Fix: below about 20 rem of height (and
whenever content does not fit) let `.nn-play` scroll —
`@media (max-height: 20rem) { .nn-play { overflow-y: auto; height: auto; } }` — and drop
the two-column split under 480 px wide.

### 3.8 Scoring-screen findings not tied to a pass-1 ID

| ID | WCAG | Where | Summary | Sev |
|---|---|---|---|---|
| N-01 | 2.1.4 (A) | `wwwroot/js/play-session.js:35-58` | Single-key shortcuts global, no off switch | P1 |
| N-02 | 2.4.3 | `Play.razor:205-208, 222-226, 122-125` | Focus dropped after Finish and after Edit | P1 |
| N-03 | 4.1.3, 3.3.1, 2.1.1 | `Play.razor:224, 227-230` | Blocked-Finish reason lives only on a disabled button | P1 |
| N-04 | 4.1.2, 1.3.1 | `ScoreStrip.razor:40-55` | Current and unplayed frames are silent | P2 |
| N-05 | 4.1.3 | `Play.razor:106-132` | Undo / Cancel not announced | P2 |
| N-07 | 1.4.10 | `Play.razor.css:398-423` | Content cut off at 400 % zoom | P2 |
| N-06 | 4.1.3 | `Play.razor:118-126` | Button inside the status region | P3 |
| N-08 | 2.4.2 | `Play.razor:34` | Title never updates after the first render | P3 |
| N-09 | — | `Play.razor:73-93` | Options panel: no Escape, no outside-click close | P3 |
| N-10 | 2.5.3 | `Play.razor:217-219` | "Undo 5" visible vs "Undo frame 5 and score it again" | P3 |
| N-11 | 1.4.1 margin | `FrameRack.razor:152-161` | Scratch "on" state is border colour only | P3 |
| N-12 | 3.2.4 / cognitive | `Play.razor:58-61`, `ScoreStrip.razor.css` | Edit mode: heading and active cell still say frame 7 | P3 |

## 4. Forms — error states

All eight are static-SSR `EditForm`s with `DataAnnotationsValidator` and per-field
`ValidationMessage` (no `ValidationSummary`). Each was submitted empty by pressing Enter on
its submit button, once with native validation and once with `novalidate` to reach the
server path (a whitespace-only value reaches the same path in real use).

| Form | Native (`required`) | Server render: field | Message | Focus after submit |
|---|---|---|---|---|
| `/login` | yes — focus to `#identifier`, browser bubble | `aria-invalid="true"`, class `invalid` | `div.validation-message` after the input, no `id`, not referenced | `h1` |
| `/login`, wrong credentials | — | fields not marked | `div.alert-danger role="alert"` "Invalid credentials." 6.5:1 | `h1` |
| `/register` | yes | `aria-invalid="true"` | as login; `#email` has `aria-describedby="email-hint"` and **no element with that id exists** | `h1` |
| `/forgot-password` | yes | `aria-invalid="true"` | as login | `h1` |
| `/reset-password` (with token) | yes | `aria-invalid="true"` | as login | `h1` |
| `/reset-password` (no token) | — | — | `role="alert"`, 6.5:1 | `h1` |
| `/venues/new` | **no** (`aria-required` only) | `aria-invalid="true"`, red border 5.92:1 | "Venue name is required." 5.92:1, unassociated | `h1` |
| `/communities/new` | no | `aria-invalid="true"` | "Please enter a name." / "Please enter a URL slug.", unassociated | `h1` |
| `/players/me/edit` | no | `aria-invalid="true"` | "Display name is required.", unassociated; 0 `fieldset`s for 5 groups | `h1`, scroll at top |

What is right: every error is stated in text next to its field; `aria-invalid` is set by
Blazor; message contrast is 4.50:1 on the auth card (exactly at the floor) and 5.92:1
elsewhere; required fields carry `required` or `aria-required`; `autocomplete` tokens are
correct (`username`, `current-password`, `new-password`, `email`, `organization`).
**3.3.1 passes at the letter.**

What fails:

- **F-01 — 1.3.1, 3.3.1 (technique ARIA21/ARIA1), 3.3.3.** No message is programmatically
  tied to its field. Blazor's `ValidationMessage` renders `<div class="validation-message">`
  with no `id`. A screen-reader user who lands on the field hears "invalid entry" and the
  *hint* (via the existing `aria-describedby`), not the error. Fix: wrap each message in a
  container with a stable id and append it to the input's `aria-describedby`
  (`aria-describedby="display-name-hint display-name-error"` — the reference may dangle
  when there is no error; that is permitted), or replace `ValidationMessage` with a small
  `FieldError` component that renders `<p id="@Id" class="validation-message">`.
- **F-02 — 2.4.3, 3.3.1.** After a failed submit, focus goes to the page `h1` (Blazor's
  `FocusOnNavigate`), and nothing says the submit failed: no summary, no `role="alert"`,
  the title is unchanged. Announced result: "Sign in to NinetyNine, heading level 1" —
  identical to a first visit. On `/players/me/edit` the page is also scrolled to the top
  while the failing field is wherever it is in a 22-control form. Fix (static SSR, so it
  must be done at render time): when the `EditContext` has messages, render an error
  summary at the top of the form — `<div role="alert" tabindex="-1" id="form-errors">`
  with "2 problems" and a link to each field — prefix the title with "Error: ", and point
  `FocusOnNavigate` (or `autofocus`) at the summary or the first invalid input instead of
  the `h1`.
- **F-03 — 1.4.1 margin.** On the four auth forms an invalid input keeps the default
  1.46:1 border (`#474d53`); only `#display-name` on Register and the non-auth forms get
  the red border. The text message carries the error, so this is consistency, not a
  failure. Cause is likely a scoped rule in the auth-card CSS out-specifying `.invalid`
  (`app.css:331`).
- **F-04 — 4.1.2.** `Register.razor:47`: dangling `aria-describedby="email-hint"`.
- **F-05 — 3.3.2 / 3.3.1.** Venue, community and profile forms mark required fields with
  `aria-required` and a visual `*` (`aria-hidden`) but no `required` attribute and no
  "* required" legend. Acceptable; adding `required` gives sighted keyboard users the
  browser's focus-to-first-invalid for free.
- A-07 from pass 1 is still open: input borders 1.41–1.46:1 on every form.

Start page (`/play`), structure only — the forms were not submitted because a valid submit
creates a game or match:

- One-tap practice card: Venue and Table selects are labelled (wrapping `<label>`),
  44 px high; the Efren checkbox is 17.9x20 inside its label; "Start practice" 300x60.
- Resume list: `ul` of three links, 300x80–101. **O-01:** the venue/meta line on the gold
  resume card is `#a9b2b9` on `#5a4520` at 14 px — **4.23:1**, fails 1.4.3
  (`NewMatch.razor.css`, `.nn-start__resume-meta`).
- "Play with others" `<details>`: summary 300x44, named by its text. Inside it nothing has
  changed since pass 1: the roster `<select>` still has **no accessible name** (A-03), the
  two per-seat Efren checkboxes are still **13x13** (A-04; they sit inside a `<label>`, so
  the label text extends the target — the box itself is under 24 px), "+ Add player" /
  "− Remove last" 32 px high. One `fieldset`/`legend` ("Players").
- Its error path is `div.alert-danger role="alert"` at the top of an interactive page
  (`NewMatch.razor:40`), which is inserted live and so will be announced; focus is not
  moved (from code).


## 5. Match play (`/matches/{id}/play`, `ConcurrentMatchPlay`)

Measured on two seeded in-progress group matches, frame 1, nothing entered or committed.
These pages still use `TurnCalloutCard` + `ScoreCardGrid` + `FrameCell` + `BallPicker`
(desktop) and `TurnCalloutCard` + `FrameRack` + frame chips (phone). The rebuild did not
reach them, so most of the pass-1 scoring findings are still live here.

| Pass-1 ID | Status on match play | Measurement |
|---|---|---|
| S-02 picker clipped | **Fixed** | Picker is `position: fixed`, 320x407; 12/12 buttons hit-testable and inside the viewport at 1024x768, 1280x900 and 1920x1080. Focus moves to the picker container on open |
| S-05 focus after picker | **Still failing** | After Escape and after Done, `document.activeElement` is `<body>`; next Tab is "Skip to main content" |
| S-03 landscape | **Still failing**, smaller | 844x390: `.nn-turn-callout__finish` right edge at x=862 in an 844 viewport, page not scrollable sideways (was 889) |
| S-09 announcements | **Still failing** | `div.sc-summary aria-live="polite" aria-atomic="true"` (the four-stat summary) is the only live region; no "frame recorded" message |
| S-11 small text / targets | **Still failing** | `BREAK`/`BALL` labels 9 px; picker "Break & run" 88x19 and "Clear" 50x19 at 11 px — under the 24 px floor of 2.5.8 |
| S-12 `.btn` focus ring | **Still failing** outside the solo screen | Picker Done: `outline-style: none`, focus shown by a translucent teal glow on a teal button. Other picker controls: 2 px `#e0b46c`, 6.46:1 |
| S-14 fake tablist | **Still failing** | 10 `tablist`/`tab` nodes |
| S-16 redundant images | **Still failing** | 18 `role="img"` nodes inside named buttons |
| S-17 picker 9-ball | **Still failing** | "Ball 9, not pocketed" — no "worth 2 points", no `×2` |
| S-18 commit before input | **Still failing** | Phone: Scratch and Finish (y=231, 283) precede the rack (y=373…797) in DOM and on screen |
| S-19 disabled duplicates | **Still failing** | 17 disabled buttons, 8 pairs named "Break bonus" / "Ball count picker" |
| S-07/S-08 contrast | **Fixed** | No enabled-text failure on either page at 390 or 1280. Picker Clear is now 4.56:1 (was 3.73) |
| S-01 ball paint | **Fixed** | 0 duplicate ids |

New on match play:

- **M-01 — 2.4.2.** Title is "Match — NinetyNine" for every match and every state. Use
  the players and the frame: "Tom's turn · frame 1 — carey vs tom".
- **M-02 — 2.4.6 / consistency.** The same rack component has "Break & run" here and "All
  nine" on the solo screen, and Scratch lives in the callout here and in the rack there.
  Two layouts for the same task; a user who learns one has to relearn the other.
- Phone frame chips: 44x45, named "Frame 2, not yet played"; the row runs to x=501 in a
  390 viewport inside the page. Not determined whether the row itself scrolls
  horizontally — check by hand.
- Not measured: the interstitial (`role="alert"` hand-off screen), the completed state, a
  commit and its announcements, the alternating (non-concurrent) `Matches/Play` path with
  it being the signed-in player's turn. Committing would have advanced a seeded match.

**Recommendation:** do not patch these pages item by item. Port them onto the solo
screen's `ScoreStrip` + `FrameRack` + commit bar + single `role="status"` line; that
closes S-05, S-09, S-11, S-14, S-16, S-17, S-18 and S-19 in one move and removes
`FrameCell`/`BallPicker` from the tree.

## 6. Shell

**Tab bar (`.nn-tabbar`, phone only).**

- `nav` with `aria-label="Quick navigation"`. Below 768 px the sidebar is
  `visibility: hidden`, so its `nav "Main"` is out of the accessibility tree and the tab
  bar is the **only** navigation landmark. At 768 px and up the tab bar is
  `display: none`. The two never coexist while the drawer is closed — no duplicate
  landmark. With the drawer open there are two (`Main` and `Quick navigation`), distinctly
  named.
- Current page: `NavLink` emits `aria-current="page"`. `/play` → Play, `/games` →
  History, `/stats/me` → Progress, `/menu` → More; `/players/me`, `/players/browse`,
  `/stats`, `/friends` → none (so the `play` prefix match does not catch `/players`).
  Visually the active tab has a 3 px inset top bar, full-opacity icon and a colour change —
  not colour alone.
- Targets 97.5 x 56. Labels 12 px at 7.61:1 (inactive) and 8.32:1 (active). Focus ring
  2 px teal, inset, 6.5:1.
- The bar is in normal flow below the scrolling content pane (`position: static`), so it
  never covers a focused control: 0 of 15 focus stops on `/games` obscured (2.4.11 pass).
- It is hidden on the scoring screen (`app.css:477`), which is right.
- **H-01 (P3, 1.1.1 does not apply — icons are decorative, `alt=""`).** History and More
  use the same glyph, `list.svg` (`MainLayout.razor:39, 47`). Sighted users tell them apart
  by the 12 px label only. Give More a `dots-three` glyph.
- **H-02 (P3).** No tab is current on any page reached through More, so "where am I" on
  `/friends`, `/venues`, etc. rests on the `h1` and the title. Either mark More current
  for those routes or accept it.

**`/menu`.** `h1` Menu, three `h2` groups, three `ul` lists of links, title "Menu —
NinetyNine", no target under 44 px, no contrast failure, no overflow at 320. The lists are
plain lists inside `<main>`, not a `nav` — fine for a page whose whole content is links.
Passes.

**Titles and headings.** Every page swept has a distinct title and exactly one `h1`
(`/`, `/games`, `/stats`, `/stats/me`, `/menu`, `/friends`, `/communities`,
`/notifications`, `/players/me`, `/venues`, `/Error`, `/players/browse`, community
detail, the auth pages). A-01 is fixed. On static pages Blazor focuses the `h1` after
navigation; `h1[tabindex="-1"]:focus { outline: none }` is appropriate for that.

**Mobile drawer (A-02) — still failing.** Hamburger: `aria-label="Toggle navigation"`,
`aria-expanded`, `aria-controls`, 44x44. Opened by Enter: `aria-expanded="true"`, sidebar
visible, **focus stays on the hamburger, `<main>` is not inert, Escape does not close it**.
With the tab bar and `/menu` in place the drawer is redundant on a phone; the cheapest fix
is to remove the hamburger below 768 px rather than to make the drawer a proper dialog.

**Reconnect overlay (R-01, R-02) — fixed.** `Blazor._internal.forceCloseConnection()`
reconnected without ever showing the overlay, so the three states were driven by flipping
the `components-reconnect-*` class on `#components-reconnect-modal`, which is the signal
`reconnect-ui.js` observes.

| State | Role / name | Focus | Page behind | Tab |
|---|---|---|---|---|
| `show` | `alertdialog`, `aria-modal="true"`, `aria-label="Connection"` | the dialog container (`tabindex="-1"`) | `.nn-layout` has `inert` | nothing else focusable |
| `failed` | same | "Try again" (104x44) | inert | cycles between the browser and "Try again" |
| `hide` | — | restored to the ball that had it | `inert` removed | — |

Residue (P3): the panel inside the dialog is still `role="status" aria-live="polite"`, so
the text may be announced twice (once as the dialog, once as a status); and the name is
the generic "Connection" where `aria-labelledby` on the visible title ("Reconnecting…" /
"Connection lost") would say what is happening. R-03 (no Reload in the `show` state) is
unchanged.

**Still open from pass 1, re-measured:** A-07 input borders 1.41–1.46:1; A-09
`html { font-size: 16px }`; A-10 the error-UI dismiss is still `<a role="button" tabindex="0">`
with no `href`; A-04 checkboxes 13x13 (`/play` roster) and 16x16 (`/stats`, `/stats/me`
Efren filter); A-06 venue chip 4.22:1; A-03 roster select unnamed. A-05, A-11…A-14 were
not re-measured.

**H-03 (P3, 1.4.11).** Sidebar brand link focus ring measures 2.89:1 against its
background at 1280 wide — just under 3:1.

## 7. Progress charts (`/stats/me`) and other pages

**Progress section.** `section` labelled by its `h2` "Progress".

| | Chart 1: recent totals | Chart 2: ball left on the table |
|---|---|---|
| Structure | `figure` + `figcaption` "Last 4 completed games, oldest first"; `ol aria-label="Totals of recent games"`; each `li` = decorative bar (`aria-hidden`) + visible value | `h3` + **unlabelled** `ol`; each `li` has `aria-label="Ball 1: 5 frames"`, a visible count (`aria-hidden`), a decorative bar, and a `PoolBall` (`role="img"`, "1 ball") |
| Read non-visually | list of 4: "63", "66", "44", "39" — order explained by the caption. Understandable | Chromium exposes `listitem "Ball 1: 5 frames"`. **Risk:** NVDA and JAWS in browse mode read a list item's *content*, not its `aria-label`; the only non-hidden content is the image, so the expected reading is "1 ball, 2 ball, …" with the counts lost |
| Colour | all bars `#1fb892`, 7.14:1 on the page | all bars `#e0b46c`, 9.36:1 |
| Does colour carry anything? | No. Value is printed on every bar; no highlighted bar | No. Count is printed above every bar; the ball is identified by its numeral. A zero is a 2 px stub plus a printed "0" |
| Text | values 12 px | counts and summary line pass |

The `dl` beside the charts restates the findings in words ("Last 4 average 53.0",
"Runs stop most on: the 1 ball"), which is the right long description.

- **O-03 — 1.1.1 / 1.3.1 (P2).** Chart 2: replace the `li aria-label` with real text —
  `<span class="visually-hidden">Ball 1: 5 frames</span>` — keep the visible count
  `aria-hidden`, and render the `PoolBall` decorative. Give the `ol` `aria-labelledby`
  pointing at the `h3`.
- Chart 1 values have no date. Add a visually hidden date per item ("12 Dec: 63") if the
  data is there.
- The Efren filter checkbox on this page is 16x16 (A-04).

**Tables (1280 wide).** `/stats`, `/stats/me` (two), `/games`: each has a visually hidden
`<caption>`, `scope="col"` on every header, and is replaced by a labelled card list below
768 px. Gaps (P3): no row header (`tbody th` count 0 — the Player / When cell should be
`<th scope="row">`), and the action column header is an empty `<th>` on `/stats/me`. No
sortable columns, so no `aria-sort` is needed.

**Other pages (390 wide, and 320 for reflow).**

| Page | Result |
|---|---|
| `/friends` | `nav "Friends sections"` with `aria-current` on the active tab; Remove buttons named "Remove eli from your friends". 6 targets under 44 px, none under 24. At 320 one tab link runs to x=340; not determined whether its row scrolls |
| `/communities` | **O-04 (P3):** the "Public" pill is `role="status"` — a static label announced as a live region. Search input still unnamed per pass 1 (not re-measured) |
| Community detail | **O-02 — 1.4.10 (P2):** at 320 wide the four "Make Admin" buttons run to x=323…355 and are clipped by `.nn-layout__content` with no horizontal scroll — up to 35 px of the button is cut off. Let `.nn-community-detail__member-actions` wrap. No poll existed on the community measured, so `PollCard` was read from code only: `fieldset role="radiogroup" aria-label="Poll options"`, `label for` on each radio, results as `<progress aria-label="Option: n votes (p%)">` — sound. A `<legend>` carrying the poll question would be better than the generic "Poll options" |
| `/notifications` | Only the empty state exists for this account ("No notifications"). List semantics, per-item names and the unread badge's live region were not exercisable |
| `/venues` | A-06 chip 4.22:1 still; 32 of 37 targets under 44 px, none under 24 |
| `/Error` | `main`, one `h1`, own title, no contrast failure, no shell dependency. "Back to home" is 86.9x19 — under 24 px high but the only target on the page, so the 2.5.8 spacing exception applies |
| `/`, `/menu`, `/players/me`, `/players/browse`, `/games` | No contrast failure, no unnamed control, no overflow at 320 |
| `/play` | O-01 resume-card meta 4.23:1 (§4) |

## 8. Remediation list

Severity: P0 blocks a task; P1 WCAG A/AA failure on a main path; P2 AA failure off the
main path or a serious usability gap; P3 polish. Effort: S under an hour, M half a day,
L more.

### Scoring screen

| ID | WCAG | Where | User experiences | Fix | Sev | Eff |
|---|---|---|---|---|---|---|
| N-01 | 2.1.4 (A) | `wwwroot/js/play-session.js:35-58` | Speech input or a stray key anywhere on the page toggles balls, clears the entry or fills all nine | Options-menu switch persisted in `localStorage` and checked first in the handler; scope the handler to focus inside `.nn-play__entry, .nn-play__commit` (or `<body>`), never links/menus; ignore `event.repeat` and Shift; add `aria-keyshortcuts` | P1 | S |
| N-02 | 2.4.3 | `Play.razor:205-208, 222-226, 122-125` | After every Finish the next Tab is the skip link; after "Edit" focus is on `<body>` | `aria-disabled` instead of `disabled` while committing; `FocusAsync()` on the rack (`tabindex="-1"`) after commit, edit, save, cancel | P1 | S |
| N-03 | 4.1.3, 3.3.1, 2.1.1 | `Play.razor:224, 227-230` | Break set with no ball: Finish vanishes from the Tab order and the reason is never announced | `aria-disabled="true"`, keep it focusable, no-op the click; mirror the reason into the status line | P1 | S |
| N-04 | 4.1.2, 1.3.1 | `ScoreStrip.razor:40-55` | Screen reader hears four empty list items for the current and unplayed frames | Visually hidden text instead of `aria-label` on a `div`; `aria-current="step"` on the `li` | P2 | S |
| N-05 | 4.1.3 | `Play.razor:106-132`, `HandleUndo`, `CancelEdit` | Undo is heard only as a new total; Cancel is silent | Write "Frame 6 reopened" / "Edit cancelled" to the status line | P2 | S |
| N-07 | 1.4.10 | `Play.razor.css:398-423` and the `overflow: hidden` shell rule in `app.css:483` | At 400 % zoom controls overlap and the bottom of the rack cannot be reached | Allow vertical scroll under ~20 rem height; single column under 480 px width | P2 | M |
| N-13 | 1.4.4 (latent) | `Play.razor.css` (rem-based min-heights in a fixed-height grid) | With a 200 % root font the rack collapses to 22 px and ball rows fall below the fold. Masked today by A-09 | Fix together with A-09 and N-07: scroll when content does not fit | P2 | M |
| N-06 | 4.1.3 | `Play.razor:118-126` | "Edit" is read as part of the saved message | Move the button out of the `role="status"` element | P3 | S |
| N-08 | 2.4.2 | `Play.razor:34` | Tab title stays "Frame 6 of 9 · 31" for the rest of the game | `PageTitle` is not re-rendered after the first interactive render; set `document.title` from `OnAfterRenderAsync` via the existing JS module, or drop the frame/score from the title | P3 | S |
| N-09 | — | `Play.razor:73-93` | Options panel covers frames 5–9 until the `⋯` is pressed again | Close on Escape and on outside pointerdown (five lines in `play-session.js`) | P3 | S |
| N-10 | 2.5.3 | `Play.razor:217-219, 225`; `FinishAriaLabel` | "Undo 5" is not a substring of "Undo frame 5 and score it again"; "1 points" | Visible text "Undo frame 5", or name "Undo 5: reopen frame 5"; pluralise | P3 | S |
| N-11 | 1.4.1 margin | `FrameRack.razor:152-161` | Scratch "on" differs from "off" by border colour only | Add a glyph or swap "no bonus" for "bonus forfeited" when on | P3 | S |
| N-12 | cognitive | `Play.razor:58-61`; `ScoreStrip.razor.css` | While editing frame 6 the heading says "Frame 7 of 9" and frame 7 stays gold | Heading "Editing frame 6" in edit mode; drop the active fill from frame 7 while editing | P3 | S |
| N-14 | 4.1.2 | `Play.razor:60` | Heading name is "Frame 6of 9" | Put the space inside the span or use `&nbsp;` | P3 | S |

### Shell

| ID | WCAG | Where | User experiences | Fix | Sev | Eff |
|---|---|---|---|---|---|---|
| A-02 | 2.4.3, 2.1.2, 4.1.2 | `Components/Layout/MainLayout.razor`, `Sidebar.razor` | Phone drawer: focus not moved in, page behind live, Escape ignored | Remove the hamburger below 768 px (tab bar + `/menu` replace it), or make it a real modal | P1 | S |
| A-07 | 1.4.11 | `wwwroot/css/theme.css` (`--nn-border-default` on `.form-control`, `.form-select`) | Input boundaries 1.41–1.46:1 | Border `#6b757d` or `--nn-border-strong` | P2 | S |
| A-09 | 1.4.4 | `wwwroot/css/app.css:44` | Browser default-font-size preference ignored | `html { font-size: 100% }` — with N-13 | P2 | S |
| A-10 | 2.1.1 | `MainLayout.razor:65` | Error-bar dismiss is an `<a>` with no `href` and no key handler | `<button type="button">` | P2 | S |
| S-12 | 2.4.7, 1.4.11 | `wwwroot/css/app.css` `.btn:focus-visible` | Outside the solo screen a focused primary button shows only a teal glow on teal | Copy the solo screen's rule: `outline: 3px solid var(--nn-text-primary); outline-offset: 2px` | P2 | S |
| H-01 | — | `MainLayout.razor:39, 47` | History and More share one icon | Different glyph for More | P3 | S |
| H-02 | — | `MainLayout.razor:46-49` | No current tab on pages under More | Mark More current for those routes | P3 | S |
| H-03 | 1.4.11 | `Sidebar.razor.css` brand link | Focus ring 2.89:1 | `--nn-text-primary` ring | P3 | S |
| R-04 | 4.1.2 | `App.razor` reconnect panel; `wwwroot/js/reconnect-ui.js:75-78` | Possible double announcement; generic name "Connection" | Drop `role="status"` from the panel once the dialog role is applied; `aria-labelledby` the visible title | P3 | S |

### Forms

| ID | WCAG | Where | User experiences | Fix | Sev | Eff |
|---|---|---|---|---|---|---|
| F-01 | 1.3.1, 3.3.1, 3.3.3 | every `<ValidationMessage>`: `Login.razor:52, 61`; `Register.razor:48, 63, 87`; `ForgotPassword.razor:36`; `ResetPassword.razor:56, 65`; `Players/EditProfile.razor:163`; `Venues/Edit.razor:74, 86, 98`; `Communities/New.razor:51, 69` | On the field: "invalid entry" and the hint, never the error text | A `FieldError` component rendering `<p id>`; add the id to each input's `aria-describedby` | P1 | M |
| F-02 | 2.4.3, 3.3.1 | same forms; `Routes.razor` `FocusOnNavigate` | After a failed submit the page announces its `h1` as if nothing happened | Error summary (`role="alert"`, `tabindex="-1"`, links to fields) rendered when the `EditContext` has messages; focus it; prefix the title with "Error: " | P1 | M |
| A-03 | 4.1.2, 3.3.2 | `Matches/NewMatch.razor` roster `<select>` (`.nn-new-match-page__roster-select`) | Unnamed combobox per seat | `aria-label="Player for seat N"` | P1 | S |
| O-01 | 1.4.3 | `Matches/NewMatch.razor.css` `.nn-start__resume-meta` | Venue line on the gold resume card 4.23:1 at 14 px | `--nn-text-primary` on that card (7.66:1) | P2 | S |
| A-04 | 2.5.8 | `NewMatch.razor` seat Efren checkboxes; `.nn-leaderboard__variant-checkbox`; `.nn-mystats__variant-checkbox` | 13x13 and 16x16 boxes | `input[type=checkbox] { width: 1.5rem; height: 1.5rem }`; label `min-height: 44px` | P2 | S |
| F-03 | consistency | auth-card CSS vs `app.css:331` | Invalid auth inputs keep the neutral border | Let `.invalid` win in the auth card | P3 | S |
| F-04 | 4.1.2 | `Register.razor:47` | `aria-describedby` points at a missing id | Add the hint or drop the attribute | P3 | S |
| F-05 | 3.3.2 | `Venues/Edit.razor:73`; `Communities/New.razor:46, 64`; `EditProfile.razor:158` | No native required validation | Add `required` alongside `aria-required` | P3 | S |
| F-06 | 4.1.3 | `Login.razor:28`, `ResetPassword.razor:17, 34` | `role="alert"` present at page load is not reliably announced | Covered by F-02's focused summary | P3 | S |

### Match play

| ID | WCAG | Where | User experiences | Fix | Sev | Eff |
|---|---|---|---|---|---|---|
| M-00 | S-05, S-09, S-11, S-14, S-16, S-17, S-18, S-19 | `Pages/Matches/Play.razor`, `ConcurrentMatchPlay.razor`, `Shared/TurnCalloutCard.razor`, `ScoreCardGrid.razor`, `FrameCell.razor`, `BallPicker.razor` | Everything pass 1 found on the old scoring screen except the two P0s | Port to `ScoreStrip` + `FrameRack` + commit bar + one status line; delete `FrameCell`/`BallPicker` | P1 | L |
| S-05 | 2.4.3 | `FrameCell.razor` (picker close), `BallPicker.razor` Done/Escape | Focus on `<body>` after closing the picker | If M-00 is deferred: `FocusAsync()` on the cell's Ball button | P1 | S |
| S-03 | 1.4.10, 1.3.4 | `TurnCalloutCard.razor.css` action row | 844x390: Finish cut by 18 px | `flex-wrap: wrap` on `.nn-turn-callout__action` | P2 | S |
| S-11 | 2.5.8 | `BallPicker.razor.css` header buttons | "Break & run" 88x19, "Clear" 50x19 | `min-height: 44px; padding-inline: 12px; font-size: var(--nn-text-sm)` | P2 | S |
| M-01 | 2.4.2 | `Matches/Play.razor:8` | Every match tab is titled "Match" | Players and frame in the title | P2 | S |
| M-02 | 3.2.4 | `FrameRack` callers | "Break & run" vs "All nine"; Scratch in two places | Falls out of M-00 | P3 | — |

### Other pages

| ID | WCAG | Where | User experiences | Fix | Sev | Eff |
|---|---|---|---|---|---|---|
| O-02 | 1.4.10 | `Communities/Detail.razor.css` `.nn-community-detail__member-actions` | At 320 wide "Make Admin" is cut off by up to 35 px, no scroll | `flex-wrap: wrap`; `min-width: 0` on the member row | P2 | S |
| O-03 | 1.1.1, 1.3.1 | `Stats/MyStats.razor:149-158` | "Ball left on the table" chart likely read as nine ball names with no counts | Visually hidden text in each `li`; decorative `PoolBall`; label the `ol` | P2 | S |
| A-06 | 1.4.3 | `Venues/List.razor.css` `.nn-venues-page__community-chip` | 12 px teal on tint, 4.22:1 | `--nn-accent-teal-hover` | P2 | S |
| O-04 | 4.1.2 | `Communities/Index.razor` `.nn-community-card__pill` | Static "Public" pill exposed as a live region | Remove `role="status"` | P3 | S |
| O-05 | 1.3.1 | `Stats/Leaderboard.razor`, `Stats/MyStats.razor`, `Games/List.razor` tables | No row headers; one empty column header | `<th scope="row">` on the identifying cell; visually hidden "Actions" | P3 | S |
| S-16 | 4.1.2 | `Shared/PoolBall.razor:28-29` | `role="img"` inside named buttons and inside the chart items | `Decorative` parameter → `aria-hidden="true"` | P3 | S |

## 9. Not verified

- **No screen reader.** Every announcement claim is from the accessibility tree and
  live-region mutations. N-04 and O-03 in particular predict NVDA/JAWS behaviour from
  known handling of `aria-label` on `div`/`li`; confirm with NVDA before and after.
- No real touch device, no iOS Safari, no VoiceOver/TalkBack, no Dragon / Voice Control
  (N-01's impact is argued from the handler, and the shortcut firing was measured; the
  speech-input interaction was not).
- Reconnect overlay: the real circuit drop could not be produced without stopping the app;
  the dialog behaviour was exercised by flipping the class Blazor flips.
- Frame 9 / "Game complete" state, the abandon confirmation's focus, and the save-failure
  message on the scoring screen: from code only.
- Match play: interstitial, completion, commit announcements, and the non-concurrent
  path — not driven.
- `PollCard`, `/notifications` with content, `Settings/*`, `/verify-email`,
  `/resend-verification`, `CreatePoll`, game details for a completed game, the user menu
  (A-05), A-11…A-14: not measured this pass.
- Forced-colors / Windows High Contrast, and a light theme: not tested.
- Android font scaling (which is not the same as root font size) on the fixed-height
  scoring layout: not testable here; N-13 is the nearest measurement.
- Start-page forms were not submitted; the "Venue is required." path is from code.
