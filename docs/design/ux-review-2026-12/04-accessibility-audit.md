# NinetyNine — Accessibility audit (WCAG 2.2 AA), December 2026

**Date:** 2026-12-12 · **Build:** `master` @ `a9b5669`, Development, `http://localhost:5099`
**Scope:** scoring flow (`/games/{id}/play`) first, then the rest of the app. Audit only; nothing under `src/` or `tests/` was changed.
**Supersedes:** `docs/accessibility-audit.md` (2026-04-10, static analysis only). Section 7 diffs against it.

## 1. Method

Measured in headless Chromium over the DevTools protocol (same approach as `scripts/ux-smoke.mjs`), signed in as `carey`, against in-progress game `3ef4d7fb…` at frame 6. Computed styles, bounding boxes, the accessibility tree, focus order (real `Tab` key events), and pixel samples from screenshots. Viewports: 390x844, 360x640, 320x568, 844x390 (phone landscape), 1024x768, 1280x900, 1920x1080. Emulated: `prefers-reduced-motion`, `forced-colors`, root font 200%, WCAG 1.4.12 text spacing.

Contrast ratios are computed from the rendered colours (alpha and `opacity` composited down to the page background); token names are given beside them. Screenshots are in `screenshots/review/a11y/`. Scratch scripts are outside the repo.

One frame was committed and undone by keyboard during testing (frame 6 of that game); the game was left as found.

**Not available:** `axe-core` and `pa11y` are not installed; none were added. No screen reader was run. See section 9 for everything unverified.

## 2. Verdict

The portrait phone rack (`FrameRack`) is in good shape on the things the brief asked about: 94.7 px ball targets, `aria-pressed` on every ball and the break bar, "worth 2 points" in the 9-ball's name plus a visible `×2`, a non-colour selected state (20 px check + border + fill), reduced motion honoured, no orientation lock, reflow clean at 320 px.

It does not meet AA, and three defects are worse than any contrast number:

1. **Solid balls 1–8 render with no body on phones** — pixel-confirmed. Colour coding is gone on the device the app is used on.
2. **The desktop ball picker is clipped by the score grid** — 5 of 9 balls, Clear, Break & run and Done cannot be clicked at 1024, 1280 or 1920 wide.
3. **Phone landscape gets the desktop layout** — Finish runs 45 px off the right edge with no way to scroll to it, and it inherits defect 2.

Then: every page's title is "NinetyNine"; the off-canvas sidebar is in the tab order while closed (14 invisible stops on a phone); the reconnect overlay moves no focus and leaves the dead page behind it operable.

## 3. Scoring screen — measurements

### 3.1 Contrast (dark theme, the only one reachable)

Phone portrait, 390x844. Failures first.

| Element | Colour on background (tokens) | Size | Ratio | Need | Result |
|---|---|---|---|---|---|
| Break bar `+1`, off state | `--nn-text-tertiary` #848e96 on `--nn-bg-tertiary` #262b30 | 14 px/600 | **4.28** | 4.5 | FAIL |
| Frame-strip chip total `—` on selected chip | #848e96 on #262b30 | 11 px | **4.28** | 4.5 | FAIL (placeholder glyph) |
| `Clear`, disabled (`opacity: .45`) | #575d61 on #141719 | 14 px/600 | 2.69 | exempt | exempt, but see T-5 |
| Unselected ball numeral on its disc (pixel sample) | #1d1f21 on #868989 | 29 px tall | 4.69 | 3 (large) | pass |
| Unselected ball disc vs tile (pixel sample) | #868989 on #262b30 | 27.7 px disc | 4.05 | 3 | pass |
| Unselected **solid ball body** vs tile (pixel sample) | #262b30 on #262b30 | 64 px | **1.00** | — | not rendered, S-01 |
| Unselected ball tile border vs page | `--nn-border-subtle` → #222527 on #141719 | 2 px | **1.17** | 3 | FAIL as a boundary; the disc carries identification |
| Break bar border, off | #222527 on #141719 | 1 px | **1.17** | 3 | FAIL as a boundary; label carries it |
| Selected ball border vs page / vs own fill | `--nn-accent-teal` #1fb892 on #141719 / on `--nn-accent-teal-muted` #0e5c48 | 2 px | 7.14 / 3.15 | 3 | pass |
| Selected check | #141719 on #1fb892 | 20 px | 7.14 | 3 | pass |
| `×2` badge | `--nn-accent-gold` #e0b46c on #141719 | 11 px/700 | 9.36 | 4.5 | pass |
| Break label off / on | #a9b2b9 on #262b30 / #e8ecef on `--nn-accent-gold-muted` #5a4520 | 16 px/600 | 6.63 / 7.66 | 4.5 | pass |
| `+1`, on state | #e0b46c on #5a4520 | 14 px | 4.73 | 4.5 | pass, thin margin |
| Finish label | `--nn-text-on-accent` #0a1512 on #1fb892 | **13.33 px**/600 | 7.38 | 4.5 | pass; size is S-10 |
| Undo / Scratch break | `--nn-text-secondary` #a9b2b9 on #141719 | 14 px/600 | 8.36 | 4.5 | pass |
| Eyebrow "Your turn" | #e0b46c on #141719 | 11 px/700 | 9.36 | 4.5 | pass |
| "In progress" pill | #e0b46c on #5a4520 | 12.8 px | 4.73 | 4.5 | pass, thin margin |
| "Started …", "Exit to history", summary labels | #848e96 on `--nn-bg-secondary` #1c2024 | 11–14 px | 4.91 | 4.5 | pass |
| Score so far value | #1fb892 on #1c2024 | 16.8 px | 6.50 | 4.5 | pass |

Desktop grid (1280x900), additional:

| Element | Colour on background | Size | Ratio | Result |
|---|---|---|---|---|
| Active cell ball count after selection | #1fb892 on #53532e | 18 px/700 | **3.16** | FAIL (18 px bold is below the 18.66 px large-text line) |
| Active cell `BALL` label after selection | #a9b2b9 on #53532e | **9 px** | **3.70** | FAIL |
| Picker `Clear` | #848e96 on `--nn-surface-raised` #2e353b | 11 px | **3.73** | FAIL |
| Picker `Break & run` | #1fb892 on #2e353b | 11 px | 4.93 | pass |
| Completed-cell `BREAK`/`BALL` labels (`opacity: .7`) | #657278 on #1c3231 | 9 px | 2.73 | disabled controls, exempt; unreadable |
| Active cell `—` placeholder | #848e96 on #262b30 | 18 px | 4.28 | FAIL (placeholder glyph) |

Root cause of most text failures: `--nn-text-tertiary` (#848e96) is certified in `theme.css:46` against `bg-primary` and `bg-secondary` only. It is used on `bg-tertiary` (4.28) and `surface-raised` (3.73). The theme header's claim that "every text/background pairing in this file has been verified" (`theme.css:26`) is false for those two surfaces.

### 3.2 Target sizes and spacing (CSS px)

| Control | 390 wide | 360 wide | 320 wide | Gap to nearest |
|---|---|---|---|---|
| Ball tile | 94.7 x 94.7 | 84.7 x 84.7 | 71.3 x 71.3 | 7.3–8.3 |
| Break bar | 300 x 56 | 270 x 75.6 | 230 x 75.6 | 12 to rack |
| Undo / Scratch break | 146.7 x 44 / 153.3 x 44 | 132.8 / 137.3 x 44 | 238 x 44 stacked | 8 |
| Finish | 308 x 44 | 278 x 44 | 238 x 44 | 8 below Undo/Scratch |
| Clear / Break & run | 146 x 44 | 131 x 44 | 111 x 44 | 8 |
| Frame-strip chips | 44 x 45 | same | same | 8 |
| Hamburger | 44 x 44 | same | same | — |
| Exit to history | 88.3 x **21.7** | same | same | isolated; passes 2.5.8 by spacing |

Portrait passes 2.5.8 everywhere. Every commit-path control sits at exactly the 44 px floor while the balls get 95; the proportions are backwards for the one button that writes to the database (T-2).

Desktop / phone landscape:

| Control | Size | Note |
|---|---|---|
| Cell Break / Ball buttons, 1280 | 75.8 x 44, 6 px apart | pass |
| Cell Break / Ball buttons, 844x390 landscape | **41.8** x 44 | pass 2.5.8, under 44 |
| Picker ball | 90 x 90 | pass, when reachable (S-02) |
| Picker `Break & run` / `Clear` | 87.8 x **19** / 49.8 x **19** | under 24; pass 2.5.8 only via the spacing exception (12 px to the ball row, 148 px apart) |
| Picker Done | 286 x 44 | pass, when reachable |

### 3.3 Name, role, state

Accessibility tree, phone: `button "Ball 3, worth 1 point, pocketed" pressed=true`, `button "Ball 9, worth 2 points, not pocketed" pressed=false`, `button "Pocketed a ball on the break. Worth 1 bonus point." pressed`, `button "Finish frame 6, scoring 4 points"`. Correct and sufficient.

Defects:

- 18 extra `image "N ball"` nodes are exposed inside the ball buttons and frame-strip tabs (`PoolBall.razor:28-29` sets `role="img"` + `aria-label` unconditionally). Redundant with the parent's name; on iOS VoiceOver nested images inside buttons can become separate swipe stops (unverified).
- Desktop picker names omit the value: `"Ball 9, not pocketed"` (`BallPicker.razor:79`) and there is no `×2` badge. The 9's double value is conveyed on phone and not on desktop.
- 16 disabled buttons named identically `"Break bonus"` / `"Ball count picker"` are exposed for the eight non-active cells (`FrameCell.razor:65-67, 95-97`).
- `aria-label` on elements with no role, ignored by AT: `Play.razor:64` (`<span aria-label="Venue">`), `ScoreCardGrid.razor` wrapper `div.sc-wrapper`.
- The frame strip is `role="tablist"` with nine `role="tab"` buttons (`ScoreCardGrid.razor:149, 162`) and no `tabpanel`, no `aria-controls`, no arrow keys, and all nine in the tab order.
- No `h1` on the page; the only heading is `h2 "Frame 6 of 9"` (`TurnCalloutCard.razor:50`).
- `document.title` is `NinetyNine`; the `Frame N / 9` title in `Play.razor:10-12` never reaches the browser (A-01).

### 3.4 Status messages

A `MutationObserver` on every live region, during real input:

- Toggling balls and the break bar: **zero** live-region changes. Correct — the button's own pressed state is the feedback. The running delta lives only in the Finish button's name, which is not announced until focus returns to it.
- Finish: `span.nn-play-page__score-so-far` changes once ("Score so far: 33 / 99", `Play.razor:135`) and `div.sc-summary` (`aria-live="polite" aria-atomic="true"`, `ScoreCardGrid.razor` summary strip) mutates **four times**, each re-reading "Total 33 / 99 Avg / Frame 5.5 Completed 6 / 9 Current 7". Focus also stays on Finish, whose name changes to "Finish frame 7, scoring no points". That is up to six utterances for one commit, none of which says what was just recorded.
- Undo: same pattern.
- Errors: `role="alert"` at `Play.razor:88`. Correct.

### 3.5 Keyboard

Tab order, desktop, fresh load: skip link → 13 sidebar stops → Undo → Scratch break → **Finish** → Break → Ball → Exit. Phone portrait: skip link → hamburger → **14 off-screen sidebar stops** → Undo → Scratch → Finish → break bar → 9 balls → Break & run → 9 frame chips → Exit.

A full frame was entered and committed without a mouse on desktop (Space on Break, Enter on Ball, Tab into the picker, Space on a ball, Esc, Enter on Finish, Enter on Undo). It works, with these defects:

- Commit precedes input in the order. After marking balls a keyboard user Shift+Tabs back past every input to reach Finish (12 stops on phone).
- Closing the picker with Esc or Done drops focus to `<body>` (measured both). `BallPicker.razor:124-128` moves focus in on open; nothing in `FrameCell.razor:365, 398` returns it to the Ball button.
- Tab past Done leaves the picker open and lands on "Exit to history".
- In the picker, the focused `Break & run` and `Clear` are entirely clipped (5 of 5 sample points covered) — S-02.
- Focus indicator on Finish and Done: no outline; a 1 px `rgba(31,184,146,.6)` ring plus an 18 px glow, and the fill moves #1fb892 → #26d0a6 (1.28:1). Every other control on the screen gets a 2 px solid outline at 6.5–9.4:1. See `play-1280-finish-focus.png`.
- `Clear` is `disabled` until there is input, so it leaves and re-enters the tab order as the user types.

### 3.6 Resize, reflow, orientation, motion

| Check | Result | Evidence |
|---|---|---|
| Reflow at 320 px (1.4.10) | pass — no horizontal scroll, rack present, 71 px balls | `play-320x568.png` |
| Root font 200% at 390 | no horizontal scroll; `+1` on the break bar pushed 8 px past the edge; **Finish label stays 13.33 px** | `play-390-text200.png` |
| Text spacing (1.4.12) | pass, nothing clipped | `play-390-textspacing.png` |
| Orientation (1.3.4) | not locked. Landscape is broken: S-03 | `play-844x390-landscape.png` |
| Reduced motion | pass — 121 elements with transitions/animations by default, 0 under `reduce` | — |
| Forced colors | pressed and unpressed tiles get the same 2 px border and fill; only the 20 px check differs | `play-390-forced-colors.png` |
| Sticky/fixed chrome | hamburger (fixed, 44x44 at 12,12) covers nothing on this page. The layout footer is static but outside the scroller, so it permanently takes 49.8 px (5.9% of 844; 12.8% of a 390 px landscape viewport) | `play-390-selected.png` |
| Zoom | `user-scalable` not disabled | viewport meta |

## 4. Reconnect overlay

`Components/App.razor:48-83`, `wwwroot/js/reconnect-ui.js`, `app.css:1116-1204`. States were forced by setting the `components-reconnect-*` class; `Blazor.disconnect()` does not raise the overlay, so a genuine drop was not observed (section 9).

| Check | Measured |
|---|---|
| Contrast | title 13.79, body 7.61, button #0a1512 on #e0b46c 9.67. Pass |
| Button size | Try again 104 x 44, Reload 87.7 x 44. Pass |
| Role | container: none. Panel: `role="status" aria-live="polite"`. No `dialog`, no `aria-modal`, no accessible name |
| Focus on appearance | stays on the ball button underneath, behind a 72% scrim |
| Background | not `inert`, not `aria-hidden`; every control behind the scrim is still focusable and still fires at a dead circuit |
| Reaching the button by keyboard | **21 Tab presses** from a ball button (wraps through the whole page) |
| Announcement | all three states' text is in the DOM permanently and revealed by `display`. A live region that is un-hidden without a content change is not announced consistently across screen readers. Unverified with a real one |
| Reduced motion | spinner animation removed. Pass |
| Operation | delegated click handler works; Enter/Space activate natively |

The copy is right ("Every frame you finished is saved…"). The mechanics are those of a toast, and the situation is a modal: nothing behind it works.

## 5. Rest of the app

Per-page sweep at 390 wide; contrast and target measurements inside `<main>`.

| Page | Finding |
|---|---|
| All | `document.title` = "NinetyNine". The server emits two `<title>` elements; the static one at `App.razor:9` precedes `<HeadOutlet />` (`App.razor:32`) and wins. `/games/{id}/play` emits only the static one |
| All (phone) | Closed sidebar is `transform: translateX(-100%)` only (`Sidebar.razor.css:41`): 14 focusable, invisible stops. Open: `aria-expanded="true"` correct, overlay present, but focus stays on the hamburger, Tab runs out of the drawer into the page behind, `<main>` is not inert, Esc does not close |
| All | User menu: `role="menu"` + 5 `menuitem` (`UserMenu.razor:38-53`); Arrow keys do nothing. Esc closes and returns focus to the trigger (good) |
| All | Every `h1` count is 1 except the scoring page (0). Heading order is clean everywhere checked. Landmarks: `main`, `nav "Main"`, `aside "Primary navigation"`; skip link present and visible on focus |
| All | `html { font-size: 16px }` (`app.css:44`) overrides the browser's default-font-size preference. `.btn` sets no `font-size` (`app.css:363`) and Bootstrap's stylesheet is not loaded, so every `.btn` renders at the UA default 13.33 px and ignores root scaling |
| `/login`, `/register`, `/forgot-password` | Labels, `autocomplete`, `aria-describedby` hints present. Input border 1.46:1 against the card. Links 19–21.7 px tall ("Forgot password?" 114.6 x 21.7, "Resend verification email" 161.4 x 21.7, "Create an account" 119.3 x 19). Separator `·` 3.73:1 (decorative) |
| `/play`, `/matches/new` | Roster `<select>` has no label (`NewMatch.razor:99`). Efren checkboxes are unstyled **13 x 13** (`NewMatch.razor:87, 108`). "+ Add player" / "− Remove last" 32 px tall. Seat number 4.28:1 |
| `/games` | Table has caption + scoped headers; replaced by cards on phone. "Play" button 35 x 44 |
| `/games/{id}` | Stat labels 4.28:1 at 10–14 px (`--nn-text-tertiary` on `--nn-bg-tertiary`). 18 duplicate element IDs (S-01 mechanism) |
| `/stats` | Caption + scoped headers. Efren filter checkbox 16 x 16; "Filter" 47.9 x 32 |
| `/venues` | Community chip #1fb892 on #2d4244, 12 px, **4.22:1**; chips 27 px tall; Edit buttons 48.3 x 32 (34 sub-44 targets on the page) |
| `/venues/new` | Labels present; checkbox 18.4 x 18.4 |
| `/communities` | Search input `#browse-query` has no label (`Communities/Index.razor:93`). Tree links 41.3 px tall |
| `/players/me`, `/players/me/edit` | One 4.28:1 label. 22 inputs, all labelled; grouped by `h2`, no `fieldset`/`legend` |
| `/friends` | Remove buttons 67.3 x 32 with good names ("Remove eli from your friends") |
| `/Error` | `main` landmark, one `h1`, no contrast failures, no dependency on the sidebar. "Back to home" link 86.9 x 19. Title broken like every other page |
| Form controls generally | Borders 1.41–1.46:1 against their container (`--nn-border-default`). Fails 1.4.11 as a boundary; inputs are found by label and a 1.15:1 fill |

### Themes

- **A light theme does not exist for users.** `theme.css:277` defines `[data-bs-theme="light"]` tokens, `App.razor:2` hard-codes `dark`, nothing toggles it, and there is no `prefers-color-scheme`, `prefers-contrast` or `forced-colors` rule in any stylesheet. `<meta name="color-scheme" content="dark light">` (`App.razor:7`) advertises support the app does not have.
- Forcing `data-bs-theme="light"` on the scoring page: 9 text failures (`--nn-text-tertiary` #6b7280 at 4.39:1 on #f3f4f6 and 3.90:1 on #e5e7eb), rack tile borders 1.13:1. The light tokens' "verified" comment (`theme.css:270-275`) checked only #fafafa. See `play-390-light-forced.png`.
- **Recommendation:** do not ship the light theme as it stands. Do ship a second *dark* variant — a "table mode" — because the weak elements on the scoring screen are exactly the ones glare kills: unselected tiles at 1.17:1, secondary text, 11–14 px labels. Spec in T-4. Wire it to `prefers-contrast: more` as well as a visible toggle.

## 6. Remediation list

Severity: **P0** blocks the task for some users or loses data/function; **P1** AA failure with real impact; **P2** AA failure or defect with a workaround; **P3** polish. Effort: S under an hour, M half a day, L more.

### Scoring screen

| ID | WCAG | Where | What the user experiences | Fix | Sev | Effort |
|---|---|---|---|---|---|---|
| S-01 | — (defect; 1.4.1 margin) | `PoolBall.razor:105-106`; hidden copy in `ScoreCardGrid.razor.css:57` | On phones balls 1–8 have no coloured body: a grey numeral disc on a grey tile, selected or not (body vs tile 1.00:1). Gradient IDs are per ball number; the first match in the DOM is inside the `display:none` desktop grid, and a paint server in a non-rendered subtree does not paint. The comment at `PoolBall.razor:102-104` is wrong | Make IDs unique per instance (`$"nn-pb-{Number}-{Guid:N}"` or an incrementing counter), or hoist one shared `<svg><defs>` into the layout with `width="0" height="0"`, never `display:none`. Add a smoke assertion that a rack ball's body pixel differs from the tile | P0 | S |
| S-02 | 2.4.11, 1.4.10, 2.1.1 (mouse path lost) | `FrameCell.razor.css:283` (`transform: translateY(-2px)`), `BallPicker.razor.css:24` (`position: fixed`), `ScoreCardGrid.razor.css:62` (`overflow-x: auto`) | Desktop: the picker opens clipped inside the score grid. Not clickable at 1024/1280/1920: Done, Clear, Break & run and balls 1, 2, 3, 6, 9. Keyboard focus lands on fully hidden controls. The transform makes the active cell the containing block for the fixed picker, defeating the intent stated at `BallPicker.razor.css:19` | Remove the transform from `.frame-cell-active` (use `box-shadow` or `outline` for lift), or render the picker outside the grid. Then confirm 9/9 balls hittable at all three widths | P0 | S |
| S-03 | 1.4.10, 1.3.4 | `ScoreCardGrid.razor.css:38, 66, 88` (768 px breakpoint); `TurnCalloutCard.razor.css` action row | Phone held sideways (844x390): desktop grid, 240 px sidebar, Finish ends at x=889 in an 844 viewport under `overflow: hidden` — the "no score / +N" half of the label and the right edge of the button are unreachable. Cell buttons 41.8 px wide | Gate the rack on input and height, not width alone: `@media (max-width: 767.98px), (pointer: coarse) and (max-height: 500px)`. Let `.nn-turn-callout__action` wrap. Collapse the sidebar under 992 px when height is under 500 px | P0 | M |
| S-04 | 2.4.3, 2.4.7, 2.4.11, 4.1.2 | `Sidebar.razor:53-55`, `Sidebar.razor.css:41` | Phone with a keyboard or switch: 14 Tab presses with no visible focus before reaching the score. Screen-reader users swipe through hidden navigation on every page | When closed below 768 px add `inert` to the `<aside>` (or `visibility: hidden` after the transition). Same fix serves A-02 | P1 | S |
| S-05 | 2.4.3 | `FrameCell.razor:365, 398`; `BallPicker.razor:124-128` | After Done or Esc in the desktop picker, focus is on `<body>`; the next Tab starts from the top of the page | Hold an `ElementReference` to the Ball button and `FocusAsync()` on close | P1 | S |
| S-06 | 2.4.2 | `App.razor:9`, `Play.razor:10-12` | Tab title, task-switcher entry and screen-reader page announcement are "NinetyNine" on the scoring page (and every page). A returning player cannot tell which tab holds the game | Delete the static `<title>` at `App.razor:9`; rely on `<PageTitle>`. Verify `Play`'s title renders once the page is interactive; if not, set it from the layout via a default `<PageTitle>` | P1 | S |
| S-07 | 1.4.3 | `theme.css:46` | `+1` on the break bar 4.28:1; picker Clear 3.73:1; `—` placeholders 4.28:1; same token fails on game details, profile and new-match | `--nn-text-tertiary: #949ea6`. Computed: 4.58 on `surface-raised`, about 5.2 on `bg-tertiary`, about 6.0 on `bg-secondary`. Update the comment to list all four surfaces | P1 | S |
| S-08 | 1.4.3 | `FrameCell.razor.css` active-cell ball count (`frame-cell-ball-count--active`) and label rule at `:286` | Desktop: the ball count the user just entered is teal on olive, 3.16:1 at 18 px; its `BALL` label 3.70:1 at 9 px | Count: `--nn-text-primary` (about 8:1 on that fill). Label: `--nn-text-primary` and 11 px minimum (S-11) | P1 | S |
| S-09 | 4.1.3 | `Play.razor:135`; `ScoreCardGrid.razor` summary strip (`aria-live="polite" aria-atomic="true"`) | One commit produces up to six announcements, the 4-stat summary repeated four times, and none says what was recorded | Remove `aria-live` from both. Add one visually hidden `role="status"` in `Play.razor`, written once per commit/undo: "Frame 6 recorded, 2 points. Total 33. Frame 7." | P1 | S |
| S-10 | 1.4.4 (margin), usability | `app.css:363` | Finish, Done and every `.btn` are 13.33 px — the smallest control text on the screen is on the primary action — and do not scale with root font size | `.btn { font-size: 1rem; }`; scoring Finish `font-size: var(--nn-text-lg)` (18 px) | P1 | S |
| S-11 | 1.4.4 (margin), usability | `FrameCell.razor.css:136`; `BallPicker.razor.css:100, 128` | Desktop: `BREAK`/`BALL` labels are 9 px; picker Break & run / Clear are 11 px text in 19 px-tall targets | Labels `var(--nn-text-xs)` (12 px) minimum. Picker header buttons `min-height: 44px; padding-inline: 12px; font-size: var(--nn-text-sm)` | P2 | S |
| S-12 | 1.4.11, 2.4.7 | `app.css:174-181, 420-427` | Focus on Finish/Done is a 1 px translucent ring and a glow on a same-hue button; fill shift 1.28:1. Hard to find on a laptop beside a lit table | `.btn:focus-visible { outline: 2px solid var(--nn-text-primary); outline-offset: 2px; }` (15.15:1 on the page, about 2.6:1 against teal, separated by the 2 px offset gap) and drop `outline: none` | P2 | S |
| S-13 | 2.5.3 | `FrameRack.razor:52` vs `:64`; `TurnCalloutCard.razor:80` vs `:82`; `FrameRack.razor:116` | Voice control: "tap Pocketed on the break" and "tap Scratch break" do not match the accessible names ("Pocketed a ball on the break…", "Scratch on break — …") | Start each name with the visible text verbatim: "Pocketed on the break, worth 1 bonus point"; "Scratch break — forfeit the break bonus…"; "Break & run — …". Or move the explanation to `aria-describedby` | P2 | S |
| S-14 | 4.1.2, 2.1.1 | `ScoreCardGrid.razor:149, 162` | Frame strip announces as tabs, gives nine Tab stops, ignores arrow keys, controls no tabpanel | Simplest correct option: drop `tablist`/`tab`, use plain buttons with `aria-current="true"` on the selected frame inside `role="group" aria-label="Frames"` | P2 | S |
| S-15 | 1.3.1, 2.4.6 | `TurnCalloutCard.razor:50`; `Play.razor:62` | No `h1`; heading navigation finds only "Frame 6 of 9" at level 2 | Visually hidden `<h1>` in `Play.razor`: "Scoring — {venue}" | P2 | S |
| S-16 | 4.1.2 | `PoolBall.razor:28-29`; callers in `FrameRack.razor:81`, `BallPicker.razor:81`, `ScoreCardGrid.razor` chips | 18 redundant `image "N ball"` nodes inside named buttons | Add a `Decorative` parameter that emits `aria-hidden="true"` and no role; set it wherever the parent carries the name | P2 | S |
| S-17 | 1.3.1 (consistency) | `BallPicker.razor:79` | Desktop picker's 9-ball has no "worth 2 points" in its name and no `×2` badge; phone has both | Reuse `FrameRack.BallAriaLabel` and the `×2` badge | P2 | S |
| S-18 | 2.4.3 | `Play.razor:102-126` (callout before the score card) | Commit precedes input in focus order and in thumb travel | Move Finish/Undo/Scratch below the rack in DOM and layout on phone (see T-1) | P2 | M |
| S-19 | 4.1.2 | `FrameCell.razor:62-99` | 16 identically named disabled buttons exposed for non-active frames | Render completed/pending cells as text, not disabled buttons | P3 | M |
| S-20 | 4.1.2 | `Play.razor:64`; `ScoreCardGrid.razor` `div.sc-wrapper` | `aria-label` on role-less elements is ignored | Remove, or use visually hidden text ("Venue: …") | P3 | S |
| S-21 | 1.4.11 | `FrameRack.razor.css` tile/break borders (`--nn-border-subtle`) | Unselected tile and break-bar boundaries are 1.17:1 — under glare the rack reads as nine floating discs | Border `--nn-border-strong` composited (about 3.2:1 on #141719) or a solid #5b646b | P3 | S |
| S-22 | 3.3.4 (not strictly in scope), error prevention | `Play.razor:264-265, 201-205` | From code only: completing frame 9 leaves the page and `CanUndo` requires an in-progress game, so a mis-tap on the last frame cannot be undone. Scratch break commits in one tap, 8 px from Finish and Undo | Keep the completed state on the page with an "Undo frame 9" action before navigating; or confirm on frame 9 only. Unverified live | P2 | M |

### Reconnect overlay

| ID | WCAG | Where | What the user experiences | Fix | Sev | Effort |
|---|---|---|---|---|---|---|
| R-01 | 2.4.3, 2.4.11, 2.1.1 | `App.razor:48-83`; `reconnect-ui.js` | Unlock the phone: a panel appears, focus is still on a ball button behind the scrim, and the page behind remains operable against a dead circuit. Keyboard: 21 Tabs to reach "Try again" | Make the container a `<dialog>` — Blazor on .NET 9+ calls `showModal()` on a `<dialog id="components-reconnect-modal">`, which gives focus containment and an inert background for free — or in `reconnect-ui.js` listen for `components-reconnect-state-changed`, set `inert` on the layout root, and focus the visible button (the panel itself with `tabindex="-1"` in the `show` state). Restore focus on hide | P1 | M |
| R-02 | 4.1.2, 4.1.3 | `App.razor:49` | No dialog role or name; announcement depends on un-hiding a pre-populated `role="status"`, which is unreliable | `role="alertdialog" aria-modal="true" aria-labelledby` on the visible title. If staying non-modal for the transient `show` state, inject the text on state change instead of toggling `display` | P1 | S |
| R-03 | — | `App.razor:51-57` | "Reconnecting…" gives no way out if it hangs | Add a Reload button to the `show` state after about 5 s | P3 | S |

### Rest of the app

| ID | WCAG | Where | What the user experiences | Fix | Sev | Effort |
|---|---|---|---|---|---|---|
| A-01 | 2.4.2 | `App.razor:9` | Every page is titled "NinetyNine" | Same as S-06 | P1 | S |
| A-02 | 2.4.3, 2.1.2 (inverse), 4.1.2 | `Sidebar.razor:33-55` | Mobile drawer: focus not moved in, not contained, Esc ignored, page behind live | On open focus the first link, `inert` on `<main>`, close on Esc, return focus to the hamburger. With S-04 | P1 | M |
| A-03 | 1.3.1, 3.3.2, 4.1.2 | `NewMatch.razor:99`; `Communities/Index.razor:93` | Roster player select and community search have no accessible name | `aria-label="Player for seat N"`; a `<label for="browse-query">` (visually hidden if needed) | P1 | S |
| A-04 | 2.5.8 | `NewMatch.razor:87, 108`; leaderboard `.nn-leaderboard__variant-checkbox`; `#venue-private` | Checkboxes 13 x 13, 16 x 16, 18.4 x 18.4. The Efren toggle on the start-game form is the 13 px one. Whether the label enlarges the target was not measured | `.form-check-input, input[type=checkbox] { width: 1.5rem; height: 1.5rem; }` and wrap each in a label with `min-height: 44px` | P1 | S |
| A-05 | 4.1.2, 2.1.1 | `UserMenu.razor:38-53` | `role="menu"` promises arrow-key navigation; there is none | Drop `menu`/`menuitem` (a list of links under an `aria-expanded` button is correct), or implement Up/Down/Home/End | P2 | S |
| A-06 | 1.4.3 | `Venues/List` chip (`.nn-venues-page__community-chip`) | 12 px teal on tinted fill, 4.22:1 | Text `--nn-accent-teal-hover` #26d0a6 (about 5.4:1) or drop the tint | P2 | S |
| A-07 | 1.4.11 | `theme.css:86` via `.form-control` | Input borders 1.41–1.46:1 | Form-control border `--nn-border-strong` or solid #6b757d (about 3.4:1 on #1c2024) | P2 | S |
| A-08 | 2.5.8 margin, 2.5.5 | `app.css:397-400`; auth links; venue chips | `.btn-sm` 32 px (Filter, Add player, Remove, Edit — 34 on `/venues`); auth links 19–21.7 px; chips 27 px | `.btn-sm { min-height: 2.75rem }` below 768 px; auth links `display: inline-block; padding-block: 12px` | P2 | S |
| A-09 | 1.4.4 margin | `app.css:44` | Browser default-font-size preference ignored | `html { font-size: 100%; }` | P2 | S |
| A-10 | 2.1.1 | `MainLayout.razor:38` | From code: the error-UI dismiss is `<a role="button" tabindex="0">` with no href and no key handler, so Enter/Space likely do nothing | Make it a `<button type="button">` | P2 | S |
| A-11 | 1.3.1 | `Players/EditProfile.razor` | 22 inputs grouped only by headings | `fieldset`/`legend` for Privacy and Personal Information | P3 | S |
| A-12 | — | `App.razor:7` | `color-scheme` advertises a light mode that is unreachable | `content="dark"` until a light theme ships | P3 | S |
| A-13 | 1.1.1 | `AvatarImage.razor:5, 10` | Name announced twice (was F-D1) | Inner `alt=""` | P3 | S |
| A-14 | 4.1.2 | `VisibilityToggle.razor:19` | `aria-label` overrides the visible label (was L-3) | Remove the `aria-label` | P3 | S |

## 7. Diff against the 2026-04-10 audit

**Fixed since**

- F-D4 skip link: present, first in order, visible on focus (2 px outline, 7.14:1).
- F-D3 / L-2 user-menu focus return: Esc closes and focus returns to the trigger (measured).
- F-D2 / M-4 `FrameInputDialog` focus trap: the component no longer exists. Its replacement, `BallPicker`, is correctly a non-modal `role="group"`, but introduces S-02 and S-05.
- H-1 nested `<main>`: still fixed.
- The phone had no scoring controls in April (the audit missed that entirely); `FrameRack` now provides them with correct names and states.
- Reconnect overlay and `/Error` are new and broadly sound in content.

**Persist**

- F-D5 / M-5 `.btn-sm` at 32 px — A-08.
- F-D1 / M-3 avatar double announcement — A-13.
- L-3 `VisibilityToggle` — A-14.
- L-5 redundant `role="navigation"` (`Sidebar.razor:67`) and `role="main"` (`MainLayout.razor:22`). Harmless.
- M-1 dismiss link: given a role and tabindex, still not a button — A-10.

**Passed in April, fail when measured**

| Criterion | April | Now |
|---|---|---|
| 1.4.3 Contrast | "PASS", from the comments in `theme.css` | Fails on `bg-tertiary` and `surface-raised` (4.28, 3.73), plus 3.16 and 4.22 component cases |
| 1.4.11 Non-text contrast | "PASS", borders called "marginal" | Tile, break-bar and input borders 1.17–1.46:1; primary-button focus ring |
| 1.4.10 Reflow | "PASS" | Fails in phone landscape (S-03); desktop picker clipped (S-02) |
| 2.4.11 Focus not obscured | "PASS" | Fails: closed sidebar (S-04), picker header (S-02) |
| 2.4.3 Focus order | "PASS" | Fails: S-04, S-05, A-02 |
| 4.1.3 Status messages | "PASS" | Over-announces (S-09) |
| 4.1.2 | "PASS (with deferred)" | Tablist, menu, nested images, unlabelled inputs |

**New — not examined in April**

2.4.2 page titles (A-01), 2.5.3 label in name (S-13), S-01 ball rendering, the reconnect overlay (R-01–R-03), orientation, forced colours, theme availability.

## 8. At-the-table changes (beyond WCAG)

These are ordered by effect on a player with chalk on one hand, a cue in the other and two seconds to look.

- **T-1. Put commit under the thumb.** Finish sits at y=333–377; the rack runs 475–775. The eye and thumb go down to mark balls and back up to commit, every frame. Move the action row below the rack and pin it to the bottom of the viewport (`position: sticky; bottom: 0` inside the scroller, with `scroll-padding-bottom` equal to its height so it never covers a focused ball). Fixes S-18 with it.
- **T-2. Make Finish the biggest thing after the balls.** 308 x 44 at 13.33 px today. Target 64 px tall, 18–20 px/700, with the delta ("+4") at 22 px. Undo and Scratch break: 48 px tall and at least 16 px from Finish — today they are 8 px away, and one of them commits a frame in a single tap.
- **T-3. Give the screen back its pixels.** On a 390x844 screen the layout footer takes 49.8 px, the venue header about 115 px and the callout copy about 100 px before the first input; Clear and Break & run start at y=787 against a 794 px scroller and are cut off on first paint (`play-390-selected.png`). Real browser chrome removes another 100–150 px, which pushes balls 7–9 below the fold. On `/games/{id}/play` hide the layout footer, collapse the header to one 32 px line, and drop the helper paragraph after frame 1. Goal: break bar, nine balls and Finish all visible without scrolling at 390x664.
- **T-4. Add a "table mode" (high-contrast dark), not a light theme.** Triggered by a toggle on the scoring screen and by `prefers-contrast: more`. Token overrides: `--nn-text-secondary` → #e8ecef; `--nn-text-tertiary` → #c3cbd1; tile and break-bar borders solid #6b757d (3.4:1); unselected balls at full colour with `opacity: 1` and no greyscale (state then carried by border + check + fill, which already exist); minimum label size 14 px; running total in the callout at 28 px.
- **T-5. Stop dimming the default state.** Unselected balls are `grayscale(.7) opacity(.45)` (`PoolBall.razor.css`, `--dim`). The unselected state is what the player looks at when deciding what to tap; it is the least legible thing on the screen (numeral 4.69:1, body invisible even once S-01 is fixed it will be 45% opaque). Show unselected balls at full strength; mark *selected* with the fill, border and check. Likewise disabled Clear at 2.69:1 reads as missing — use 0.6 opacity (about 4:1) or hide it.
- **T-6. Keep the screen awake and say so.** The reconnect overlay exists because the phone locks. Request a screen wake lock (`navigator.wakeLock.request('screen')`) while a game is in progress, re-acquire on `visibilitychange`. Fewer drops means fewer encounters with R-01.
- **T-7. Persist the in-flight frame.** A drop loses the current frame's taps (`Play.razor:153-156`). Mirror the buffer to `sessionStorage` keyed by game and frame and restore on load; the overlay's warning then becomes unnecessary.

## 9. Not verified

- **No screen reader was run.** Announcement order, whether the reconnect panel is spoken at all, and VoiceOver's handling of the nested ball images are inferred from the accessibility tree and DOM mutations.
- **Genuine circuit loss.** Overlay states were forced by CSS class; `Blazor.disconnect()` did not raise the overlay. Focus behaviour during a real drop, and whether "Try again" succeeds, were not observed.
- **Real devices.** All sizes are CSS px in emulation. Browser chrome, safe-area insets, and glare are not modelled; the fold estimate in T-3 assumes 100–150 px of chrome.
- **Frame 9 and game completion** (S-22, and the `aria-live="assertive"` complete block at `Play.razor:37`): no game was completed.
- **Form error states.** No form was submitted; `aria-invalid`, error association and focus-on-error (3.3.1, 3.3.3) are unmeasured.
- **Match play** (`Matches/Play`, `ConcurrentMatchPlay`), community detail, polls, delete-account flow, email verification pages: not audited.
- **Windows High Contrast.** `forced-colors` was emulated in Chromium only.
- **Browser zoom at 200%/400% on desktop** was not run separately; it maps to the 640 px and 320 px layouts, which were.
- **Checkbox label hit areas** (A-04) and spacing between adjacent auth links (A-08).
- **A-10** (error-UI dismiss key handling) and **S-22** are from reading code.
- Computed replacement colours in the fix column (S-07, S-08, S-12, S-21, A-06, A-07, T-4) are calculated, not rendered; re-measure after applying.

## 10. Evidence index (`screenshots/review/a11y/`)

| File | Shows |
|---|---|
| `play-390-initial.png`, `play-390-selected.png` | Phone portrait, empty and with 3 + 9 + break selected; S-01, footer overlap |
| `rack-ball5-unselected-x4.png`, `rack-ball9-unselected-x4.png` | Pixel-sample crops: solid ball has no body, 9-ball does |
| `play-844x390-landscape.png` | S-03, Finish clipped |
| `play-1280-picker-open.png`, `play-1280-picker-selected.png`, `play-1920-picker-open.png`, `play-1024-picker-open.png` | S-02, picker clipped by the grid |
| `play-1280-finish-focus.png` | S-12, focus indicator on Finish |
| `play-1280-initial.png` | Desktop grid baseline |
| `play-320x568.png`, `play-360x640.png` | Reflow |
| `play-390-text200.png`, `play-390-textspacing.png` | Resize and text spacing |
| `play-390-forced-colors.png`, `play-390-light-forced.png` | Forced colours; light tokens forced on |
| `play-390-focus-last.png` | Focus at the end of the phone tab walk |
| `reconnect-show-390.png`, `reconnect-failed-390.png`, `reconnect-rejected-390.png` | Overlay states |
| `sidebar-open-390.png` | Mobile drawer open |
| `page-anon_*-390.png`, `page-320_*.png` | Anonymous pages and 320 px reflow of the main pages |

Existing `screenshots/current/06-phone-scoring.png` already shows S-01.
