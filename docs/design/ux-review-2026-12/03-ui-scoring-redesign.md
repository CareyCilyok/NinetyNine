# 03 — UI review: the scoring screen, and how to rebuild it

Scope: `/games/{id}/play` (primary), `/play` (secondary), light pass on home, history, profile, stats.
Reviewed at `a9b5669`, Development build on `localhost:5099`, signed in as `carey`, 2026-12-12.
Design and review only; nothing under `src/` or `tests/` was edited.

## How this was checked

- Read the code: `Games/Play.razor` + `.css`, `Shared/{FrameRack,ScoreCardGrid,FrameCell,BallPicker,TurnCalloutCard,PoolBall}`, `Layout/MainLayout.razor.css`, `wwwroot/css/{theme,app}.css`, `Matches/NewMatch.razor`, `Services/GameService.cs`.
- Drove headless Chromium over CDP with its own profile and read element rectangles back with `getBoundingClientRect()` at 360x560, 360x740, 390x664, 390x844, 414x896, 768x1024, 1024x768 and 1280x900. All pixel figures below are measured, not estimated. Screenshots are in `screenshots/review/ui/`.
- Scored one frame in the seeded in-progress game (6 Pockets Billiards) on phone and laptop layouts, then undid it. The game is back at frame 1, 0 points.
- Contrast ratios are computed from the token hex values in `theme.css` (WCAG relative luminance), with opacity composited where a rule applies one.

Two things not verified, stated once so they are not mistaken for findings:

- **No real phone was used.** 390x844 is the device size, not the browser viewport. With Safari's toolbars showing, an iPhone 14 gives the page roughly 390x664; that figure is from memory of published viewport tables, not measured here. The 390x664 and 360x560 captures emulate it.
- **The desktop picker defect (problem 1) was reproduced with frame 1 active at 1280 and 1024 only**, and not with `prefers-reduced-motion` set. The CSS says reduced motion avoids it (`FrameCell.razor.css:299`); I did not run that case.

---

## 1. Current scoring screen — problems, ranked

### 1. Laptop: the ball picker is clipped and most of it cannot be clicked (functional defect)

`desk-1280-picker-open.png`, `desk-1024-picker-open.png`.

`BallPicker` is `position: fixed`, centred in the viewport (`BallPicker.razor.css:23-27`), so that the score grid's `overflow-x: auto` (`ScoreCardGrid.razor.css:62`) cannot clip it. But it is rendered inside the active `FrameCell` (`FrameCell.razor:110-117`), and the active cell has `transform: translateY(-2px)` (`FrameCell.razor.css:283`). A transformed ancestor becomes the containing block for fixed descendants, so the picker is positioned against the 87px cell and clipped by the grid after all.

Measured at 1280x900, frame 1 active: picker box is x 204-524, y 177-584 (320x407); the grid's visible box is x 321-1199, y 286-478. Hit-testing the centre of each control with `elementFromPoint`:

| Control | Reachable |
| --- | --- |
| Balls 5, 8 | yes |
| Balls 1, 2, 3, 4, 7 | no (outside the clip) |
| Balls 6, 9 | no (covered by the frame-2 cell) |
| Break & run, Clear (header) | no |
| Done | no |

On a laptop you can currently record the break bonus and balls 5 and 8. This is the screen in `23-desktop-scoring.png`; the static shot hides it because the picker is closed. `ux-smoke.mjs` runs at 390 wide and never opens it.

Fix is one line (remove the transform, or render the picker outside the cell). It is step 0 in section 6.

### 2. Phone: the rack does not fit a real viewport, and 407px of chrome sits above the first control

`score-390x664-realviewport-top.png`, `score-360x740-top.png`, `06-phone-scoring.png`.

Vertical budget at 390 wide, top of page to first tappable scoring control:

| Region | Height | Source |
| --- | --- | --- |
| Hamburger clearance band | 68px | `MainLayout.razor.css:114` |
| Page top padding | 12px | `Play.razor.css:249` |
| Venue / table / started / "IN PROGRESS" card | 114px + 16px | `Play.razor:62-84`, `Play.razor.css:252-256` |
| Turn callout (eyebrow, headline, Scratch, Finish) | 180px | `TurnCalloutCard.razor.css:156-214` |
| Score card wrapper padding | 17px | `ScoreCardGrid.razor.css:33` |
| **Break bar starts at** | **y = 407** | |

The rack then needs y 475-775, Clear / Break & run y 787-831. The scroll pane is the viewport minus a permanent 50px footer carrying a copyright line (`MainLayout.razor:27-31`):

| Viewport | Pane | Result |
| --- | --- | --- |
| 390x844 (the existing screenshot) | 794 | Rack fits; Clear / Break & run clipped (starts at 787) |
| 390x664 (iPhone 14, toolbars shown) | 614 | Row 4-5-6 cut at 614 of 577-672; **row 7-8-9 entirely below the fold** |
| 360x740 | 690 | Break label wraps to two lines (76px); row 7-8-9 starts at 675, 15px visible |
| 360x560 | 510 | One row of balls visible |

So `06-phone-scoring.png` is the best case, and it is not the case at the table. On a real phone every frame involves a scroll down to reach the 9-ball row and a scroll back up to reach Finish.

A correction to the brief: the footer is not `position: fixed` and does not overlay content. The shell is a fixed-height flex column and the footer is a `flex-shrink: 0` sibling of the single scroll region (`MainLayout.razor.css:71-131`). The effect is the same 50px loss, but the fix is to hide it on this page, not to add bottom padding.

### 3. Phone: the commit controls are above the thing you tap first, and there are two of them 8px apart

`score-390-selected-top.png`.

- Order of play is break, balls, finish. Order on screen is Scratch break (y 281-325), Finish (y 333-377), break bar (407), balls (475-775). The thumb goes down to enter and 270px back up to commit, past a second commit button.
- "Scratch break" is the same width as Finish, 8px above it, and commits the frame immediately with no confirmation (`Play.razor:322-329`). On frame 9 that ends the game.
- It is also redundant. It sets `_breakBonus = false` and calls `HandleFinishFrame`. The break bonus already defaults to off (`Play.razor:158`, `:399`), so unless the player has ticked the break bar and then wants to un-tick it, "Scratch break" and "Finish frame" do exactly the same thing. A second commit button whose effect differs from the first in one state out of two is a hazard with no payoff. (Whether the scoresheet needs to *record* a break scratch is the pool reviewer's call; today nothing records it.)
- Finish centre is y = 355 on an 844px device: upper half, outside a one-handed thumb arc. Every tap target on the phone is at least 44px (balls 85-103px square, actions 44px, chips 44x45); size is not the problem, placement is.

### 4. The running total and the nine-frame card are never on screen while you enter a frame

`score-390x844-bottom.png`, `score-390-after-finish-asis.png`.

At 390x844 the frame strip starts at y = 843 and the summary tile with the total at y = 920. Both are below the fold in every phone viewport measured. The total is then shown three times, all down there: the summary tile, the strip's 11px chip text, and the page footer's "Score so far" (`Play.razor:135-137`). Nothing above the fold says what the game stands at. The only above-the-fold number is the pending delta on the Finish button.

The strip itself shows six of nine frames (it scrolls sideways, `ScoreCardGrid.razor.css:238-254`), each as a 20px ball over an 11px total. Frame *scores* are not shown at all on the phone unless you tap a chip, which swaps the rack out for a detail card.

Hierarchy as shipped, by size: "Frame 1 of 9" 18px; pending delta inside the Finish button label; total 28px but 500px below the fold. The paper sheet answers "what did I get each frame, what's my total" at a glance; the phone layout answers neither.

### 5. Mistakes are expensive to correct, and one of them is permanent

- **Frame 9 cannot be undone.** `RecordFrameAsync` auto-completes the game on the ninth frame (`GameService.cs:58-66`); `CanUndo` requires `IsInProgress` (`Play.razor:264-265`) and `ResetFrameAsync` throws otherwise (`GameService.cs:77-79`). A mis-tap on the last frame of a practice game is in the record for good. The button still reads "Finish frame 9".
- **Undo erases, it does not reopen.** `ResetFrameAsync` clears the previous frame; the player re-enters it from memory. The buffer for the frame they were on is discarded too (`Play.razor:383`).
- **Only N-1.** Noticing at frame 7 that frame 3 was wrong costs four undos and four re-entries.
- **Look-back leaves Finish live for a different frame.** Tap chip 1 while on frame 2: the rack is replaced by frame 1's detail card, and the callout above still says "Finish frame 2 · no score" and still commits (`score-390-lookback-frame1.png`; `ScoreCardGrid.razor:88-102`, `Play.razor:102-109`). One tap records a zero for a frame whose controls are not on screen.
- **Leaving the page drops the in-flight frame silently** ("Exit to history", a reload, a dropped circuit; `Play.razor:153-156`).

### 6. Unselected balls are nine identical grey discs

`score-390x844-top.png`.

`PoolBall` in `Dim` mode applies `grayscale(0.7) opacity(0.45)` (`PoolBall.razor.css:17-19`). Composited on the tile (`--nn-bg-tertiary` #262b30) the ball bodies land at 1.04:1 (4), 1.06:1 (7), 1.12:1 (2), 1.17:1 (8), 1.29:1 (3), 1.37:1 (6) against the tile. The sphere is invisible; what remains is a 28px number disc in a 95px tile. Players identify balls by colour first. The colour only appears *after* selection, which is backwards: it is needed to find the target, not to confirm it.

Related, all on the phone rack:

- Tile vs card background: #262b30 on #141719 is 1.26:1, with a 6%-white border. Under a table lamp with the screen dimmed, tile edges are gone.
- "+1" on the break bar: `--nn-text-tertiary` on `--nn-bg-tertiary` is 4.28:1 at 14px (`FrameRack.razor.css:79-85`), under AA for text that size. `theme.css:52-53` quotes tertiary against the two darker surfaces only.
- Disabled Clear: 2.70:1 (`FrameRack.razor.css:200-203`). It reads as absent rather than unavailable.
- The dark theme itself is right for the room. The accent pairs are strong (text on teal 7.4:1, gold on page 9.4:1).

### 7. Feedback depends on a server round trip, and finishing a frame barely registers

- Every tap is a SignalR round trip before anything changes (`FrameRack.razor:80`, `Play.razor:274-278`). There is no `:active` style on `.nn-rack__ball`, so on slow pool-hall wifi a tap looks dead, and a second tap toggles the ball back off.
- After Finish: the headline goes from "Frame 3" to "Frame 4" and the rack clears. That is the whole acknowledgement. The score just recorded is not shown anywhere on screen (it is in the off-screen strip). There is no "saved" state and no undo offered at the moment a mistake is most likely to be noticed.
- Scroll position is kept across the commit (`scrollTop` stayed at 459 after Finish in the capture), so whatever the player scrolled to stays put while the content under it changes meaning.

### 8. The page will lose its connection between frames, and the response is a full-screen scrim

A frame takes minutes; a phone locks in 30-120 seconds; a locked phone suspends the socket. Nothing holds a wake lock (no `wakeLock` anywhere under `src/NinetyNine.Web`). On return the player gets the centred reconnect modal over a 72% scrim (`app.css:1116-1125`), and if the circuit was discarded, a reload that drops whatever was ticked. Completed frames are safe (they are persisted per frame), so the damage is bounded, but the experience at the table is "pick up phone, wait, re-enter".

### 9. Smaller defects

| # | Problem | Evidence | Severity |
| --- | --- | --- | --- |
| a | The fixed hamburger (12,12, 44x44) floats over ball 1 once the page is scrolled | `score-390-after-finish-asis.png`; `Sidebar.razor.css:118-122` | Medium |
| b | 768px: Finish overflows the callout card by 21px (button right edge 753, card 732) | `score-768x1024-top.png` | Medium |
| c | 768px: grid columns are 44px, in-cell buttons 34x44, labels 9px; summary labels collide ("COMPLETED" runs into "CURRENT") | same; `FrameCell.razor.css:136` | Medium |
| d | Break label wraps at 360 wide, pushing the rack down 20px | `score-360x740-top.png` | Low |
| e | Pending-frame labels at 9px and 60% opacity: 2.64:1 | `FrameCell.razor.css:136, 264` | Low |
| f | Look-back selection snaps back to the active frame on any parent re-render | `ScoreCardGrid.razor:260-266` | Low |

### What the laptop does with its width

`23-desktop-scoring.png`, `desk-1280-frame2.png`.

- 944px of content is divided into nine 87px columns, and the *controls* live in whichever column is active: two 77x44 buttons with 9px labels. The active column moves 109px right each frame, so the Break and Ball buttons are never in the same place twice. `FrameRack.razor:19-24` states this exact objection as the reason the phone got a fixed rack; the laptop did not get the same treatment.
- Entering a frame is Break, Ball, n balls, Done, Finish: n + 4 clicks across three regions (cell, centred modal, top-right button).
- The total is 28px in a summary tile (`ScoreCardGrid.razor.css`, `.sc-summary-total .sc-summary-number`). A laptop "beside the table" is read from two or three metres; nothing on the page is sized for that.
- About 170px below the card is empty at 1280x900, then a footer strip that repeats the frame number and total a third time.
- No keyboard path beyond Tab/Enter on individual buttons. On the one device that has a keyboard, digits 1-9 do nothing.

### Where the handoff's intent was lost, and where the handoff was wrong

`docs/design/design_handoff_play_screen_redesign/README.md`.

Lost in shipping:

- The picker was specified as a 224px popover anchored under the active cell (README, "Ball Picker Popover"). It was changed to a centred fixed panel to escape clipping and is now clipped anyway (problem 1). Neither the anchoring nor the escape survived.
- Break and Ball were side by side in the cell; they are stacked (correctly, the columns are too narrow), which doubled the cell's control height and is why the active cell is 192px tall.

Wrong for at-the-table use from the start:

- **There is no phone artboard.** Every layout is 1280x832 or 1280x1280 (README, "Screens / Views"). The phone surface was added afterwards as `FrameRack` and inherited the desktop page order, which is how Finish ended up above the rack.
- **"Paper-faithful" was the wrong fidelity target.** A paper card is filled in with a pen that goes where the eye goes. Translating it literally puts the input controls inside a moving 87px column with 9px labels, a 20px checkbox and a 22px frame badge (README, "Key Component: FrameCell"). The card is a good *display*. It is a poor *input device*.
- **The scoring math in it is wrong** (max 10 per frame, 90 per game; README, "Rules of the Game"). The app already corrected this; noted because the handoff is still in the repo and still says `/90`.
- Helper prose in the callout, a footnote strip, and a decorative ball pair next to Finish are documentation, and they are where the vertical budget went.

Right, and worth keeping: the three frame states with two signals each; the running total as a bare number; the Finish label carrying the frame number (and, since v0.3.x, the pending delta, which is the best single idea on the screen).

---

## 2. The start screen (`/play`)

`02-phone-play.png`, `21-desktop-play.png`, `play-390-top.png`, `play-390-bottom.png`, `play-1280-top.png`; `Matches/NewMatch.razor`.

Decisions and actions between "I'm at the table" and frame 1, phone, returning solo player:

1. Open the menu, tap Play (or Home, then "Start new game").
2. Read past a nine-line roster explanation that is about playing with other people (`NewMatch.razor:70-80`).
3. Scroll 305px. The submit button is at y = 1023 in a 794px pane.
4. Open the venue select; it starts on "-- Select venue --" every time (`NewMatch.razor:176`, `:489`).
5. Pick one of 17 venues from a native picker.
6. Accept or change table size, which is hard-coded to 7 ft (`:491`).
7. Tap "Start playing".

Four taps, a scroll and a list search, for a player who is at the same table as last week. Specific problems:

| Problem | Evidence | Severity |
| --- | --- | --- |
| Nothing is remembered. Venue, table size and Efren flag all reset. | `NewMatch.razor:484-507` | High |
| No resume. `carey` has two in-progress games, one seven months old at 31/99; `/play` does not mention either and will create a third. | `games-390-top.png` | High |
| The form is the multi-player form with solo as a special case: an empty seat 2 row is shown by default when the player has friends (`:363-364`), plus Add / Remove buttons and two Efren boxes. Three of eight controls matter to a solo game. | `play-390-top.png` | Medium |
| "Table number (optional)" is collected for solo and then discarded: `StartNewGameAsync` takes no table number. | `NewMatch.razor:216-220` vs `:421-425` | Medium |
| "Venue is required" is raised only on submit and rendered at the top of the form (`:39-42`, `:381-385`), which is 300px off-screen from the button that triggered it. | code | Medium |
| The Efren control is a 13x13px native checkbox. The label makes the target 88x44, but the visible state is 13px. | measured | Medium |
| Laptop 1280x900: the submit button is cut in half by the footer (y 829-873 in an 850px pane), and it is 99px wide because `.btn` has no padding (see section 5). | `play-1280-top.png` | Medium |

What to remember: venue, table size and Efren flag, all read from the player's most recent game. That is one query against data that already exists; no new field. Table size could later be remembered per venue the same way (`Venue` has no table-size field today).

Proposed start screen, phone:

![Start screen, phone](wireframes/start-phone.svg)

One tap to frame 1 for the returning player; the in-progress game is offered first; the existing roster form moves behind "Play with others" unchanged.

---

## 3. Redesign of the scoring screen

Two forks are real:

- **How balls are entered:** tap each ball (A) or pick a count and toggle the 9 separately (B).
- **How the card is shown:** a nine-cell strip that is always visible (A) or a one-line summary that expands (B).

Everything else is common to both and is not a choice: commit bar at the bottom, total in a top bar, chrome removed, no page scroll on the phone, the nine-column grid read-only on the laptop.

### Alternative A — fixed rack, pinned strip, bottom commit bar (recommended)

![A, phone](wireframes/A-phone-scoring.svg)

![A, laptop](wireframes/A-laptop-scoring.svg)

#### Phone and anything under 1024px wide

The page is a CSS grid that fills the content pane exactly. Nothing scrolls.

| # | Region | Height | Content | Component |
| --- | --- | --- | --- | --- |
| 1 | Top bar | 60px | Hamburger (existing fixed button; the bar reserves 56px on the left for it). "Frame N of 9", `--nn-text-xl`, 700, `--nn-font-display`. Total right-aligned, `--nn-text-3xl` mono, `--nn-accent-gold`, with "/99" at `--nn-text-sm`. Efren games add a gold "Efren" pill after the frame label. | New markup in `Play.razor`. Replaces the venue card, the callout copy and the page footer. |
| 2 | Score strip | 56px | Nine cells, 38px wide at 390, 3px gap. Three lines per cell: frame number (`--nn-text-2xs`, tertiary), frame score (`--nn-text-lg` mono 700), running total (`--nn-text-2xs` mono, secondary). Done: 1px `--nn-accent-teal` border. Active: `--nn-accent-gold-muted` fill, 2px gold border, shows the live pending value. Pending: dashed `--nn-border-default`. A perfect 11 is gold text. A gold dot top-right marks a break bonus. | New `ScoreStrip.razor`. **One button**, not nine: the strip is a 366x56 target that opens the score sheet. Individual cells at 38px would fail the 44px floor and are not needed. |
| 3 | Spacer | `1fr` | Collapses first. Spare height on tall phones goes here, so the controls stay bottom-aligned. | |
| 4 | Break bar | 56px | "Ball on the break", "+1". Label shortened so it cannot wrap at 360. "+1" in `--nn-text-secondary` (6.6:1), not tertiary. | `FrameRack`'s existing `.nn-rack__break`. |
| 5 | Rack | `minmax(208px, 412px)` | 3x3, gap `--nn-space-2`. Row height is the track divided by three: about 105px at 390x664, about 70px at 360x560, capped at 132px (the wireframe draws 106 and quotes 72; the 2px is the collapsed spacer's gap). Not square: `aspect-ratio: 1` goes. Unselected tile: `--nn-bg-tertiary`, 1.5px border at 3:1 or better against the card (see section 4: `--nn-border-strong` reaches only 2.75:1 here), **ball at full colour, not dimmed**. Selected: `--nn-accent-teal-muted` fill, 2px `--nn-accent-teal` border, check badge. The "x2" badge on the 9 stays and grows to `--nn-text-xs`. | `FrameRack`, restyled. |
| 6 | Secondary | 44px | "Clear" (disabled when empty, at 4.5:1 minimum, not opacity .45) and "All nine". | `FrameRack`'s `.nn-rack__actions`. |
| 7 | Commit bar | 72px + `env(safe-area-inset-bottom)` | One 56px button, full width: "Finish frame 4  +6 → 28". `--bs-primary` (teal) with `--nn-text-on-accent`. Frame 9 reads "Finish game  +6 → 71". | New markup in `Play.razor`; the label logic moves from `TurnCalloutCard`. |

Grid: `grid-template-rows: 60px 56px 1fr 56px minmax(208px, 412px) 44px auto; row-gap: var(--nn-space-2); padding-inline: var(--nn-space-3)`. Minimum content height is 60 + 56 + 56 + 208 + 44 + 72 + 6 gaps x 8 = 544px, so it fits a 360x560 viewport with the footer hidden.

Sticky / pinned: nothing is `position: sticky`, because nothing scrolls. The commit bar is the last grid row. If the viewport is under 544px tall (landscape phone), the page falls back to scrolling and the commit bar becomes `position: sticky; bottom: 0; z-index: var(--nn-z-sticky)`.

Removed from this screen: the layout footer (50px), the 68px hamburger band (the top bar occupies it), the venue card (114px), the eyebrow and helper text, "Scratch break", the horizontal chip strip, the four-tile summary, the page footer. Venue, table, start time and "Exit to history" move into the score sheet.

"All nine" replaces "Break & run". Break & run fills break + nine balls: 11 points in one tap, but 10 points (ran out, dry break) costs nine taps. "All nine" sets the nine balls and leaves the break bar alone: 10 in one tap, 11 in two. It also stops one button from silently changing a second control.

Undo is not in the commit bar. It is offered in the saved-frame snackbar (below) and in the score sheet. A destructive action does not belong next to the primary one.

#### Laptop, 1024px and up

| Region | Size | Content |
| --- | --- | --- |
| Header row | 64px | "Frame N of 9" at `--nn-text-2xl`; venue · table · variant · start time at `--nn-text-sm` secondary; total at `--nn-text-4xl` (48px) mono gold, right-aligned. |
| Scorecard | 132px, full width | The existing `.sc-grid` with `FrameCell` in **View mode**: no in-cell buttons, no popover. Cells are 101px at 1280 and 73px at 1024. Labels go from 9px to `--nn-text-xs`. The active cell shows the live pending values. This is the scoreboard. |
| Entry panel | 25rem (400px) wide, left | The same `FrameRack` as the phone, plus Finish directly under it. Tile height `clamp(72px, calc((100dvh - 32.5rem) / 3), 96px)`, which keeps 1024x768 scroll-free. Position never changes. |
| Side column | `1fr`, right | "This frame" (break, balls ticked, frame score, total after), "Game so far" (average per frame, best frame, maximum still reachable), key legend, then Undo frame N-1, Edit an earlier frame, Exit. |

Grid: `grid-template-columns: 25rem 1fr; column-gap: var(--nn-space-5); row-gap: var(--nn-space-4)`, scorecard and header spanning both columns.

Keyboard, active whenever focus is not in a text field: `1`-`9` toggle that ball, `B` break, `A` all nine, `0` clear, `Enter` finish, `Ctrl+Z` undo last frame. One `@onkeydown` on the page root; no JS interop needed.

Breakpoint: the editable nine-column grid is retired. Below 1024px (which includes 768 with the 200px sidebar, where the columns are 44px today) the phone layout is used, capped at `max-width: 30rem` and centred.

#### Why A

- **Recognition, not arithmetic.** The player looks at the table, sees which balls are gone, and taps those. The app owns the rule that the 9 is worth two. B hands that rule back to the player in the form "count the others, leave the 9 out", which is the one calculation `FrameRack.razor:83-85` already identifies as the commonest source of a wrong total.
- **Errors are visible.** A lit rack is a picture of the table. A highlighted "3" is not checkable against anything.
- **It keeps which balls went in.** The model stores only points today (`Frame.BallCount`), so nothing is lost by B *now*. But `Rack`/`Turn` exist precisely to hold richer facts, and practice analysis ("how often do I get past the 5") needs ball identity. A collects it for free; B makes it unrecoverable.
- **It is the smallest change.** `FrameRack` already is this control. A is a re-arrangement around it.

The cost: two more taps on a typical frame (six against four). At one frame every few minutes that is not the constraint; mis-entry is.

The strip over the collapsed line: it costs 12px more than B's summary row and shows all nine frames, their scores and the running totals without a tap. That is the paper card's job and it fits.

### Alternative B — count pad, 9-ball toggle, collapsed score line

![B, phone](wireframes/B-phone-scoring.svg)

![B, laptop](wireframes/B-laptop-scoring.svg)

Same shell as A. Differences:

| Region | Height | Content |
| --- | --- | --- |
| Score line | 44px | One button: last frame's score, average, "Score card" disclosure. Opens the same sheet as A's strip. |
| Break bar | 56px | As A. |
| Count pad | 20px label + 3 x 72px rows | Radio group, values 0-8, "Balls 1-8 pocketed (not counting the 9)". One tap sets the count. A +/- stepper was considered and rejected: up to eight taps to reach 8, and the commonest values (3-6) are the slowest. |
| 9-ball toggle | 56px | "Made the 9-ball  +2", `aria-pressed`. `BallCount` sent = pad value + 2 if on. |
| Secondary | 44px | "Clear", "Ran out (8 + the 9)". |
| Commit bar | 72px | As A. |

Laptop: the same header and scorecard; entry is a horizontal rail (break toggle, 9 toggle, Finish on one 56px row; a 0-8 row of 72px targets below). The count row is deliberately not stretched to the scorecard's nine columns, where "3" under frame 3 would read as a frame selector. Keys: `0`-`8` count, `N` nine, `B` break, `Enter` finish.

B is faster (three or four taps a frame, fits 1024x768 with room to spare) and is a new component rather than a reuse. It is the right design if speed of entry turns out to matter more than I expect, for example in a four-player match with people waiting. I would not build it first. If it is wanted later it can be a per-player input preference on the same shell.

### States (both alternatives; drawn for A)

![A, states](wireframes/A-states.svg)

| State | Behaviour |
| --- | --- |
| **Tap a ball** | `:active` on the tile: `transform: scale(.97)` and a brighter border, in CSS, so it shows before the round trip. Then the tile turns teal, the strip's active cell and the Finish label update together. `prefers-reduced-motion`: no scale, border change only. |
| **Commit in flight** | Finish shows a spinner and "Saving…", every control `disabled` (existing `_committing` guard, `Play.razor:165`). |
| **Frame complete** | Rack clears in place. The strip cell just written flashes gold to teal over 600ms (`--nn-transition-slow` x 2; none under reduced motion). The top-bar total changes. A 44px snackbar appears above the commit bar for 8 seconds: "Frame 4 saved  +6 → 28   UNDO"; the whole bar is the undo target; `role="status"`. This is the acknowledgement the screen lacks today and the only place Undo is one tap away. |
| **Undo** | Reopens the previous frame **with its values loaded** into the rack where the stored points allow it (break bonus always; ball count as "n balls, re-tick"), instead of blank. Also reachable from the score sheet. Needs the service change in step 5; until then it behaves as today and the snackbar label says "Undo and re-enter". |
| **Score sheet** | Tap the strip. Bottom sheet, `max-height: 80%`, `--nn-surface-raised`, `--nn-z-modal`, focus trapped, Esc and scrim close. One 44px row per frame: number, break, balls, frame score, running total, Edit. Below: venue, table, variant, start time, Exit to history. While the sheet is open the commit bar is covered, which removes the look-back hazard in problem 5. |
| **Edit an earlier frame** | Edit on a completed row closes the sheet and loads that frame into the rack under a 36px gold banner "Editing frame 2"; the commit bar becomes "Save frame 2" and "Cancel". Later frames keep their scores; running totals recompute. |
| **Game complete** | Final total at `--nn-text-4xl` or larger in teal (gold with `--nn-shadow-glow-gold` only at 99). The nine-frame strip stays. Primary button in the same position Finish occupied: "Play again · same table" (same venue, table size and variant, one tap). Secondary: "View details". Text button: "Undo frame 9". The emoji (`Play.razor:39`) goes. |
| **Connection lost** | On this page the reconnect UI is a 36px banner pinned to the top (`--nn-warning-bg`, `--nn-warning` text), not the full-screen scrim, so the card stays readable. Tiles drop to 60% opacity and ignore taps; Finish reads "Waiting for connection…". The in-flight buffer is mirrored to `sessionStorage` keyed by game and frame and restored after a reload. A rejected circuit reloads automatically, which is safe because only completed frames are server state. A screen wake lock is held while the page is visible. |

---

## 4. Tokens used

All from `wwwroot/css/theme.css`, with one addition.

| Use | Token |
| --- | --- |
| Page, card, tile, sheet surfaces | `--nn-bg-primary`, `--nn-bg-secondary`, `--nn-bg-tertiary`, `--nn-surface-raised` |
| Active frame, break bar on, total | `--nn-accent-gold`, `--nn-accent-gold-muted` |
| Selected ball, completed frame, primary button | `--nn-accent-teal`, `--nn-accent-teal-muted`, `--nn-text-on-accent` |
| Unselected tile edge | New `--nn-border-control: rgba(255, 255, 255, 0.30)`. Composited on a `--nn-bg-tertiary` tile it is 3.3:1 against the card behind it. The existing tiers give 1.5:1 (`subtle`, used today) and 2.75:1 (`strong`); neither meets the 3:1 floor for a control boundary. |
| Type | `--nn-text-2xs` strip captions; `--nn-text-lg` strip scores; `--nn-text-xl` frame label; `--nn-text-3xl` phone total; `--nn-text-4xl` laptop and final total; `--nn-font-mono` for every numeral |
| Spacing | `--nn-space-2` grid gaps, `--nn-space-3` page inline padding, `--nn-space-5` laptop column gap |
| Targets | `--nn-touch-target` (44px) is the floor for secondary actions; 56px for the break bar and Finish |
| Layers | `--nn-z-sticky` commit bar fallback, `--nn-z-modal` sheet, `--nn-z-toast` snackbar |
| Motion | `--nn-transition-fast` tile state, `--nn-transition-slow` strip flash |

One gap in the token set: there is no text token that clears 4.5:1 on `--nn-bg-tertiary` below `--nn-text-secondary`. Use secondary on tiles; do not use tertiary there.

---

## 5. Lighter pass on the rest

Two causes account for several of these, so they come first.

| # | Where | Problem | Severity |
| --- | --- | --- | --- |
| 1 | Global | **`.btn` has no padding.** `app.css:364-365` sets `--bs-btn-padding-x/y`, but Bootstrap's stylesheet is not loaded (`App.razor:26-31` links fonts, `theme.css`, `app.css`, the scoped bundle) and nothing in `app.css` consumes those variables. Every bare `.btn` is exactly as wide as its text: "Play" on history is 35px wide with the label touching both edges, "Edit profile" touches its border, "Start playing" on the laptop is 99px. | High |
| 2 | Global | **`.visually-hidden` is not defined** (same cause). The history table's caption, "List of my games, 4 total. Each row's date links to that game.", renders as visible centred text above the table. Also used in `Stats/MyStats.razor` and `Stats/Leaderboard.razor`. | High |
| 3 | Global, phone | 118px of every phone screen is chrome with no content: the 68px hamburger band and the 50px copyright footer. That is 18% of a 664px viewport. | Medium |
| 4 | Home | "Start new game" and "View history" each appear twice inside one phone viewport (hero buttons, then the first two "Jump back in" cards). "Jump back in" is five static links; it does not show the in-progress game, which is the one thing worth jumping back into. | Medium |
| 5 | Home, laptop | Five cards in a three-column grid leave an orphan cell. | Low |
| 6 | History | In-progress cards look like completed ones apart from the pill; no Resume affordance, no chevron. "0 / 99" on a live game is styled as a final score. | Medium |
| 7 | History | "1 weeks ago". | Low |
| 8 | History, laptop | A four-row table spans 944px; date and status are 700px apart. Cap the width or use the card list. | Low |
| 9 | Profile | A 96px avatar card takes 300px before any content. The six statistics tiles repeat the Stats page's six numbers exactly. | Medium |
| 10 | Stats | "Efren only" is a checkbox followed by a bare-text "Apply" button: two steps and an unstyled control for one toggle. | Medium |
| 11 | Stats | Six 135px tiles use 450px of phone height to show six numbers. Icons are grey, green, teal, gold and yellow with no meaning attached to the colours. | Low |
| 12 | Stats | "Total games 4", "Completed 2", "Avg score 64.5": the average is over two games and nothing says so. | Low |
| 13 | `/play`, laptop | Submit button cut by the footer at 1280x900. | Medium |

---

## 6. Implementation order for the scoring screen

Each step ships on its own. Step 0 unbreaks the laptop; step 1 alone makes the phone usable at the table. After every step run `./scripts/ux-shots.sh` and `node scripts/ux-smoke.mjs`.

**Step 0 — restore the laptop picker.** One declaration.

- `Components/Shared/FrameCell.razor.css`: remove `transform: translateY(-2px)` from `.frame-cell-active` (line 283) and `transform` from the transition list (line 45).
- `scripts/ux-smoke.mjs`: add a 1280-wide pass that opens the picker and asserts `elementFromPoint` at the centre of ball 1 and of Done lands inside `.nn-ball-picker`. This defect passed every existing check.

**Step 1 — phone: commit at the bottom, rack fits, chrome gone.** CSS plus about fifteen lines of markup; no new component, no service change.

- `Pages/Games/Play.razor`: add a commit bar after the score-card section: one button bound to `HandleFinishFrame`, label from `PendingPoints` and `_liveRunningTotal` ("Finish frame 4  +6 → 28"; "Finish game" when `CurrentFrameNumber == 9`).
- `Pages/Games/Play.razor.css`, under 768px: commit bar `position: sticky; bottom: 0; z-index: var(--nn-z-sticky)`, 56px button, `padding-bottom: env(safe-area-inset-bottom)`; hide `.nn-play-page__header` and `.nn-play-page__footer`.
- `Shared/TurnCalloutCard.razor`: give the Undo button its own class (`nn-turn-callout__undo`); it shares `__scratch` with Scratch break today. `TurnCalloutCard.razor.css`, under 600px: hide `__finish` and the Scratch button, keep Undo, put it on the headline row.
- `Shared/FrameRack.razor.css`: drop `aspect-ratio: 1`; `grid-auto-rows: clamp(56px, calc((100dvh - 24.5rem) / 3), 120px)`.
- `Shared/FrameRack.razor`: shorten the break label to "Ball on the break".
- `wwwroot/css/app.css`: `.nn-layout__main:has(.nn-play-page) .nn-layout__footer { display: none; }` under 768px.
- `scripts/ux-smoke.mjs`: click the *visible* Finish (`offsetParent !== null`). The callout's button still exists in the DOM at phone width and a `.click()` on it would pass while testing a hidden control.

Result at 390x664, top to bottom: 68 (hamburger band) + 12 (page padding) + 69 (callout: eyebrow and headline only) + 8 + 16 (card padding) + 56 (break bar) + 12 + rack + 12 + 44 (Clear / Break & run) + 72 (commit bar) = 369 + rack. The rack gets 295px (90px rows), and break bar, all nine balls, Clear, Break & run and Finish are on screen together with no scroll. At 360x560 the rows are 56px. These are computed from the measured heights, not yet rendered. The strip and summary are still below; that is step 3.

**Step 2 — make taps and commits legible; close the cheap hazards.**

- `Shared/FrameRack.razor`: `Dim="false"` on unselected balls. `FrameRack.razor.css`: `:active` state; tile border `--nn-border-control` (new token in `wwwroot/css/theme.css`); "+1" in `--nn-text-secondary`; disabled Clear by colour, not opacity .45.
- `Shared/FrameRack.razor` + `Pages/Games/Play.razor`: replace Break & run with All nine (`HandleBreakAndRun` stops setting `_breakBonus`).
- `Pages/Games/Play.razor` + `.css`: saved-frame snackbar with Undo, 8 seconds, `role="status"`.
- `Shared/ScoreCardGrid.razor`: while a non-active frame is selected on the phone, pass a flag up so Play disables Finish (or drop the detail card from Edit mode; step 3 removes it anyway).
- `tests/NinetyNine.Web.Tests`: update any bUnit tests that assert the Break & run label or the dim class (not checked which do).

**Step 3 — the phone layout in section 3.**

- New `Shared/ScoreStrip.razor` + `.css` (nine cells, one button).
- `Pages/Games/Play.razor` + `.css`: top bar with the total; render `ScoreStrip` and `FrameRack` directly instead of through `ScoreCardGrid` under 1024px; page grid with the row template above; remove the sticky fallback except under 544px height.
- `Shared/ScoreCardGrid.razor` + `.css`: remove `.sc-mobile`, `.sc-picker`, and the summary strip from Edit mode. View mode on `Games/Details` is untouched.
- `Shared/TurnCalloutCard.razor`: no longer used by `Games/Play`. Leave it for `Matches/ConcurrentMatchPlay.razor` until that page is migrated.

**Step 4 — the laptop layout.**

- `Pages/Games/Play.razor.css`: two-column grid at 1024px and up; breakpoint moves from 768 to 1024.
- `Pages/Games/Play.razor`: `ScoreCardGrid` in `Mode="View"` with the live pending values passed to the active cell; `FrameRack` as the entry panel; side column; `@onkeydown` handler for the key map.
- `Shared/FrameCell.razor` + `.css`: label size to `--nn-text-xs`. The in-cell Break / Ball buttons and `BallPicker` become dead code once `ConcurrentMatchPlay` follows; delete them then, not before.

**Step 5 — correcting frames.** Services work; the model and schema do not change.

- `Services/IGameService.cs`, `GameService.cs`: `EditFrameAsync(gameId, frameNumber, breakBonus, ballCount)` that rewrites one completed frame and recomputes running totals; allow `ResetFrameAsync` on frame 9 of a just-completed game (reopen to `InProgress`). Tests in `tests/NinetyNine.Services.Tests`.
- New `Shared/ScoreSheet.razor` + `.css`; edit banner and Save / Cancel in `Play.razor`; "Undo frame 9" on the completion state.
- Impact review per the project's model rule: statistics and ratings read completed games, so reopening one must be checked against whatever fires on completion.

**Step 6 — surviving the phone going to sleep.**

- New `wwwroot/js/play-session.js` (same-origin, CSP-safe): screen wake lock while visible; mirror the in-flight buffer to `sessionStorage`; reload on a rejected circuit.
- `Pages/Games/Play.razor`: restore the buffer in `OnAfterRenderAsync`.
- `wwwroot/css/app.css`, `Components/App.razor`: banner variant of `.nn-reconnect` when the play page is present.

**Step 7 — the start screen.**

- `Pages/Matches/NewMatch.razor` + `.css`: resume card; solo card prefilled from the most recent game; roster form behind "Play with others"; drop table number from solo.
- `Services/IGameService.cs`: a "most recent game for player" read, if one does not already exist.

Separately, and not part of the scoring work: add `padding: var(--bs-btn-padding-y) var(--bs-btn-padding-x)` to `.btn` and define `.visually-hidden` in `wwwroot/css/app.css` (section 5, items 1-2). Two declarations fix a dozen screens.

---

## Regenerating the wireframes

Sources are `.drawio` files beside the exported SVGs. Labels are plain text (no `html=1`), so the SVGs contain native `<text>` and no `foreignObject`.

```bash
cd docs/design/ux-review-2026-12/wireframes
for f in A-phone-scoring A-laptop-scoring A-states B-phone-scoring B-laptop-scoring start-phone; do
  drawio -x -f svg -o "$f.svg" "$f.drawio"
done
```

All six were exported with the `drawio` CLI and opened as PNG renders to confirm they drew correctly.
