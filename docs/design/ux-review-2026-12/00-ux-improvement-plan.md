# UX improvement plan — December 2026

Merged from four parallel reviews. Priority one is recording a solo game of 99 at the table,
on a phone or a laptop. Everything else follows.

| Review | Document |
| --- | --- |
| Pool domain (Efren) | [01-efren-pool-domain.md](01-efren-pool-domain.md) |
| HCD: features, journey, navigation | [02-hcd-feature-review.md](02-hcd-feature-review.md) |
| UI: scoring-screen critique and redesign | [03-ui-scoring-redesign.md](03-ui-scoring-redesign.md) |
| Accessibility (WCAG 2.2 AA, measured) | [04-accessibility-audit.md](04-accessibility-audit.md) |

Diagrams: [journey map](journey-solo-practice.svg), [navigation, current vs proposed](ia-current-vs-proposed.svg),
wireframes under [wireframes/](wireframes/) (`A-*` is the recommended design, `B-*` the alternative).

## Status (2026-12-12)

Implemented and deployed the same day, in this order:

| Commit | Phases | What |
| --- | --- | --- |
| `1767c6c` | 0 | Venue authorisation, laptop picker, ball colours, scratch-break rules (DEF-022…025) |
| `de1fa65` | 1, 2, 3, 5, part of 6 | The scoring screen rebuilt as layout A; edit any frame; restore after a lock; ball sets stored |
| `447eea7` | 4 | Resume list, one-tap practice, "play with others" behind a fold |
| `d5f38dc` | 6 | Progress section on My Stats |
| `a434fd9` | 7 | Page titles, phone tab bar and Menu page, sidebar and reconnect-dialog accessibility |

Defaults taken for the open questions below, all reversible: (1) any finished frame of
your own game can be edited at any time, including after the game is complete; (2) an
abandoned game is deleted, so it never reaches statistics; (3) the screen says "Frame";
(4) the ball set and break scratch are stored per frame, but not an end reason or the
balls made on the break; (5) "missed on N" entry was not built.

Not done on the day (the second review pass has since run — see below): migrating
`Matches/ConcurrentMatchPlay` to the new rack layout; a high-contrast "table mode"; and
the remaining accessibility items in [04](04-accessibility-audit.md) outside the scoring
flow. The screen wake lock is coded but only takes effect over HTTPS (TD-2).

## Second pass (2026-12-12, evening)

Five reviewers covered what the first pass skipped and re-checked the rebuilt screen.

| Review | Document |
| --- | --- |
| Social features | [05-social-features.md](05-social-features.md) |
| Account and identity | [06-account-and-identity.md](06-account-and-identity.md) |
| Match play, leaderboard, history | [07-match-play-and-history.md](07-match-play-and-history.md), wireframes `wireframes/M-*.svg` |
| Accessibility, pass 2 | [08-accessibility-pass-2.md](08-accessibility-pass-2.md) |
| Pool domain, pass 2 | [09-efren-pass-2.md](09-efren-pass-2.md) |

### Fixed straight away (DEF-026 … DEF-029, and DEF-030 hidden)

- An Efren scratch frame could be saved with points; a bounced tap could commit two frames.
- Match games leaked into the solo resume list, solo scoring and "Abandon game".
- The match scoring page did not check the viewer was one of the players.
- Race-to / best-of cannot be played on one device, so those formats are no longer offered.
- The Menu page gained Settings and Sign out.

### Backlog from the second pass, in suggested order

**A. Account (06)** — items 1–6 are DONE (DEF-031 … 033 and the list under them in
`docs/defects.md`); item 7, the edit-profile restructure, remains.
1. There is no change-password page, and reset cannot work without email, so no password
   can ever be changed. Build change-password, and a way for the owner to reset a tester's.
2. `/verify-email` returns 500: `VerifyEmail.razor` and `AuthEndpoints.cs:112` both claim the route.
3. `Login.razor` navigates to an unvalidated `ReturnUrl` (open redirect).
4. Forgot-password and resend-verification always say "link sent"; add a "this site can
   send mail" flag and tell the truth. Replacement copy for 31 messages is in 06 §7.
5. Wrong messages: a taken email reads "Email or display name is invalid"; a taken name on
   profile edit reads "Failed to save profile". The password hint says "symbol" but only
   `!@#$%^&*` count. Display-name sign-in is case-sensitive with no `autocapitalize="none"`.
6. Sign a new player in after registering and land on `/play`.
7. Edit profile is ~3,200 px on a phone; privacy controls sit far from their fields.

**B. Match play (07, 09)** — DONE 2026-12-13 for alternating-innings matches (steps 2–6 of
the plan in 07; see the note at the end of `docs/defects.md`). Left: sequential matches
(DEF-030), the detail pages, the tie rule (question 1), and making "who goes first" a real
choice. Original item: migrate `ConcurrentMatchPlay` to `ScoreStrip` + `FrameRack` +
commit bar with a "match board" (nine-step plan in 07). That brings ball sets, undo, edit,
restore-after-lock and the keyboard, and closes eight accessibility findings. With it:
`RecordInningAsync` in `MatchService` that derives the seat and checks the caller
(closes the open half of DEF-029), make "who goes first" real, and settle ties (owner
question 1 below).

**C. Scoring screen follow-ups (08, 09)**
1. Keyboard shortcuts fire from anywhere on the page (WCAG 2.1.4, Level A): scope them to
   focus inside the rack and add an off switch.
2. Finish uses `disabled` while saving, which drops keyboard focus; the reason Finish is
   blocked is never announced. Use `aria-disabled`, restore focus, mirror the reason into
   the status line. Undo and Cancel-edit should also write to the status line.
3. Progress: "runs stop most on" names the 1 ball for nearly everyone — make it the share
   of frames that reached ball N and ended there; exclude Efren scratches; add run-out rate.
4. The break-bonus trap: ticking the bonus but tapping only the run's balls leaves the
   break ball out. Needs either "balls made on the break" as its own input (Model change,
   owner question 3) or a prompt.
5. At 400 % zoom (320x256) the rack overlaps and cannot scroll.

**D. Social (05)** — polls never close (`ClosePollAsync` has no caller and takes no actor),
an empty vote counts for option 0, member-removal polls can never bind; block has no UI;
"Browse public communities" is always empty for a blank search; the Global community shows
0 members; notification links open the wrong Friends tab; community venue links go to the
edit page. Recommendation: fix or hide polls, add Add friend / Invite / Block to profiles.

**E. Forms and shell accessibility (08)** — field errors have no `aria-describedby` link and
no error summary on any of the eight forms; the phone drawer has no focus management
(remove the hamburger below 768 px now that the tab bar and `/menu` exist); input borders
are 1.4:1; small checkboxes.

**F. History and leaderboard (07)** — History stops at 50 games with no paging; game details
could show the ball set and a "correct a frame" link; the leaderboard has no minimum-games
rule and does not mark the viewer's row.

### Questions for the owner from the second pass

1. A tie in a head-to-head game: one more frame each until someone leads, a draw, or keep
   the current tie-break (which favours whoever shot first)?
2. Does anyone play "race to N rounds" of 99? If not, drop sequential matches.
3. May each frame also store which balls fell on the break and why the inning ended?
4. Are games and stats meant to be visible to every signed-in player? Today they are not
   covered by the per-field privacy settings.

## Decisions the owner made during the review (2026-12-12)

1. **The app keeps its own scoring rules**: break bonus 1, 9-ball worth 2, max 11 per frame, 99 per
   game. These differ from the P&B rules in `docs/Play99_Rules_and_Scoresheets.pdf` (bonus 2, every
   ball 1, a 9 on a legal break worth the full rack). The PDF is not the scoring authority.
2. **Scratch on the break, standard game**: does not end the inning. The break bonus is forfeited;
   balls pocketed on the break are kept; the player shoots on.
3. **Scratch on the break, Efren variant**: the frame is over at 0/0/0.

## What the reviews agree on

Three or four reviewers independently reported each of these:

- **The laptop scoring screen is broken.** The ball picker is clipped by the score grid; most balls
  and the Done button cannot be clicked at 1024, 1280 or 1920 wide. Cause: `transform` on
  `.frame-cell-active` (`FrameCell.razor.css:283`). The smoke test never opens the picker, so it passes.
- **On the phone, the commit controls are above the rack and the total is off screen.** 407 px of
  chrome sits above the first control; on a phone with browser toolbars the 7-8-9 row is below the fold.
- **"Scratch break" is wrong in both modes** (see decisions 2 and 3). It ends the frame in a standard
  game and keeps the balls in an Efren game. `HandleScratchOnBreak` never checks the variant.
- **A half-entered frame is lost when the phone locks.** Taps live in server memory until Finish.
- **Mistakes are expensive.** Undo reaches one frame back and erases it; frame 9 completes the game
  and nothing can be edited afterwards.
- **Unselected balls are grey discs.** Two causes: a dim filter, and (on the phone) shared SVG
  gradient IDs that resolve into the hidden desktop grid (`PoolBall.razor:105-106`).

## Plan

Each phase ships on its own. After any `.razor` or `.razor.css` change run `./scripts/ux-shots.sh`
and `node scripts/ux-smoke.mjs`.

### Phase 0 — defects (small, do first)

| # | Fix | Where | Source |
| --- | --- | --- | --- |
| 0.1 | **Venue authorisation.** Any signed-in player can edit or delete any venue, and saving nulls `CreatedByPlayerId` / `CommunityId` because the form model omits them and the repository replaces the document. Verified in code by the lead; not exercised. | `Venues/Edit.razor:3,357-360,457-464`, `VenueService.cs:31-42`, `VenueRepository.cs:42-47` | HCD R9 |
| 0.2 | Laptop picker: remove the `transform` from `.frame-cell-active`; add a 1280-wide picker assertion to `ux-smoke.mjs`. | `FrameCell.razor.css:45,283` | UI step 0, A11y S-02 |
| 0.3 | Phone balls: unique gradient IDs per `PoolBall` instance. | `PoolBall.razor:105-106` | A11y S-01 |
| 0.4 | Scratch on the break, per decisions 2 and 3. **Standard:** scratching is the same score as not ticking "ball on the break", so the button stops committing; either remove it or make it a toggle that clears the bonus and leaves the frame open. **Efren:** one action, "Scratch — frame over (0)", with an undo. | `Play.razor:322-329`, `TurnCalloutCard.razor` | Efren 2, owner |

### Phase 1 — the phone works at the table

UI steps 1 and 2 ([03](03-ui-scoring-redesign.md) §6). CSS plus about fifteen lines of markup.

- Sticky bottom commit bar, 56 px button, labelled with the result: "Finish frame 4  +6 → 28".
- Hide the venue card and both footers under 768 px; rack rows sized to the viewport instead of square.
- Un-dim unselected balls; `:active` press state; 3:1 tile borders.
- "Frame N saved · Undo" snackbar after every Finish.
- "Break & run" becomes "All nine" and stops setting the bonus itself.
- Phone landscape (844x390) must get the rack layout, not the desktop grid (A11y S-03).
- Text: Finish label to 16 px, `--nn-text-tertiary` to `#949ea6` (A11y S-07/S-08, computed not rendered).

### Phase 2 — survive the phone locking

- Mirror the in-progress frame to `sessionStorage` on every tap and restore it on load.
- Reload automatically when the circuit is rejected.
- Reconnect overlay as a real dialog: focus moves to its button, background inert (A11y R-01/R-02);
  a banner instead of a full-screen scrim on the scoring page.
- `inert` on the closed sidebar (14 hidden tab stops on a phone, A11y S-04).
- Screen wake lock: **blocked on TLS** (TD-2); the Wake Lock API needs HTTPS.

### Phase 3 — correcting a score

- Edit any completed frame of an in-progress game; recompute running totals.
- Undo frame 9: reopen a just-completed game.
- Services work (`GameService.EditFrameAsync`); no model or schema change. Check what fires on game
  completion (statistics, ratings) before allowing a reopen.

### Phase 4 — starting and resuming

- Home and Play show a "Resume" card for an in-progress game. Today in-progress games are reachable
  only through History.
- "Start same again": remembers venue, table size and variant. Solo is the default; the roster moves
  behind "Play with others".
- Abandon or delete a game.

### Phase 5 — the recommended layout (alternative A)

Wireframes: [phone](wireframes/A-phone-scoring.svg), [laptop](wireframes/A-laptop-scoring.svg),
[states](wireframes/A-states.svg).

- **Phone:** 60 px top bar with frame and total; 56 px nine-cell score strip, always visible; break
  bar; rack; commit bar. No page scroll.
- **Laptop (1024 px and up):** the nine-column grid becomes a read-only scoreboard; the same rack in a
  fixed 400 px entry panel; keys 1-9, B, Enter.
- Alternative B (count pad plus a 9 toggle) saves about two taps a frame but loses which balls went in.
  A was chosen because it keeps ball identity and reuses `FrameRack`.

### Phase 6 — data a practising player wants

Needs an owner decision (question 4 below) because it changes the Model and triggers the impact review.

- Store the ball set, the balls made on the break, and how the frame ended. Today the screen collects
  the ball set and stores an integer, so "missed on ball N", balls per break and 9-ball conversion
  cannot be computed, and a scratch break is indistinguishable from a dry break.
- Session summary after frame 9: total, delta against average and best, the nine-frame strip.
- A Progress page: trend, break-bonus rate, 9-ball rate, filters by venue, table size and variant.

### Phase 7 — the rest of the app

- **Buttons:** Bootstrap's CSS is not loaded, so `.btn` has no padding and `.visually-hidden` is
  undefined. Two declarations in `app.css` fix a dozen screens (UI §5).
- **Page titles:** the static `<title>` in `App.razor:9` overrides every page's title (A11y S-06).
- **Navigation:** Play / History / Progress / More as a phone tab bar; Notifications as a header bell
  (HCD R10, [diagram](ia-current-vs-proposed.svg)).
- **Not yet reviewed in depth:** Friends, Communities, Settings, Login/Register, Notifications, Browse
  players, profile edit, Leaderboard, and multi-player match play. The HCD review rated these
  "not reviewed"; they need a second pass before this phase is planned in detail.
- Remaining accessibility items: one status line per commit instead of two live regions, focus return
  after the picker closes, `.btn-sm` at 32 px, label-in-name mismatches ([04](04-accessibility-audit.md)).

## Open questions for the owner

1. Can a completed game be edited later, or only reopened straight after frame 9?
2. Do abandoned games count toward per-frame statistics?
3. Should the screen say "Frame" or "Rack"?
4. May the app store the ball set, break balls and end reason per frame (Model change)?
5. "Missed on N" entry (every ball below N is down by the rotation rule; about three taps a frame
   instead of six): wanted as an option alongside tap-each-ball?

## What was not verified

- No real phone, no real phone lock, no screen reader. Phone figures come from an emulated 390x664
  viewport; tap and load counts are derived from code.
- Replacement colours are computed, not rendered.
- The venue authorisation defect was read in code, not exercised.
- Frame-9 completion and undo behaviour were read in code only.
