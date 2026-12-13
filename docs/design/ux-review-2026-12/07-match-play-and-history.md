# 07 — Match play, leaderboard, history (second pass)

Date: 2026-12-12. Scope: `Pages/Matches/*`, `Pages/Stats/Leaderboard.razor`, `Pages/Games/List.razor`,
`Pages/Games/Details.razor`. Review and design only; nothing under `src/`, `tests/` or `scripts/` was changed.

Method: code read plus a headless-chromium session against `http://localhost:5099` signed in as `carey`,
at 390x844 and 1280x900. Screenshots are in `screenshots/review/pass2-match/`. Two matches were used:
the existing 2-player match `9f8086d4…` (untouched) and a new 4-player match `a3b0d6ad…`
(carey, carey_b [Efren], george, tom) created for this review and scored for a few innings. No game, match or
account was deleted.

Evidence tags: **[live]** = observed in the running app; **[code]** = read from source, not exercised.

---

## 1. Functional defects (fix before any layout work)

| ID | Sev | Defect | Evidence |
| --- | --- | --- | --- |
| F-1 | 4 | **A match game is listed as a solo game and opens the solo scorer.** `/games` and the `/play` resume list link every in-progress game to `/games/{id}/play`. For a concurrent-match game that screen records the frame through `IGameService` and never calls `FinishInningAsync`, so the player's card advances while the seat does not. Its "Abandon game" deletes the `Game` document that `Match.GameIds` still references; from then on `FinishInningAsync` returns `GameNotFound` for every inning and the match cannot be finished or scored. | Desync [live], §1.1: carey's card moved to frame 3 while the match still showed tom shooting frame 1. `p-F1-match-game-in-solo-scorer.png`, `p-F1-match-after-solo-side-door.png`. `List.razor:65-67,117-119`; `MatchService.cs:287-294`; `GameService.cs:193-206`; `Game` has no `MatchId`. Abandon path is [code] (deleting was out of bounds). |
| F-2 | 4 | **Race-to / best-of matches cannot be played on one device.** Each game of a sequential match is owned by its shooter (`StartNewGameAsync(nextBreakerId, …)`), and `Matches/Play` sends the user to `/games/{id}/play`, whose ownership guard shows "Game not found" for a game owned by anyone else. The signed-in player can score only their own half of every round. There is also no way back: the solo summary offers "Play again" and "Progress", not "Back to the match", and the match only advances when somebody re-opens `/matches/{id}/play`. | Guard [live]: carey opening carey_b's match game gets "Game not found". `Games/Play.razor:309`, `:177`; `Matches/Play.razor:101,191-195`; `MatchService.cs:160`. Full race-to walk-through not performed. |
| F-3 | 3 | **Match play accepts a frame the model forbids.** "Ball on the break" with no ball tapped commits as 1 point. `FrameEntry.Problem` rejects it and the solo screen disables Finish; match play uses the bare-count overload and has no check. | [live] george, frame 1 of match `a3b0d6ad…`, recorded 1. `ConcurrentMatchPlay.razor:346-350`. |
| F-4 | 3 | **A half-entered inning is lost on reload, phone lock or circuit drop.** No localStorage mirror, no wake lock (the root lacks `data-nn-play`, so `play-session.js` ignores the page), no keyboard. | [live] three balls tapped for tom, reload, rack empty. `ConcurrentMatchPlay.razor:158-160`. |
| F-5 | 3 | **No undo and no edit.** `CanUndo` is deliberately false. A wrong Finish is permanent from this screen. The only correction path is the frame's owner signing in on their own account and editing through the solo screen (F-1's side door). | [code] `ConcurrentMatchPlay.razor:78-83`. [live] no Undo control rendered. |
| F-6 | 3 | **Editing a match game after the match is over leaves the winner stale.** `GameService.EditFrameAsync` knows nothing about matches; `Match.WinnerPlayerId` is computed once in `FinishInningAsync`. | [code] `GameService.cs:167-191`; `MatchService.cs:301-306`. |
| F-7 | 3 | **Record and rotate are two UI-driven calls with no recovery.** If `RecordFrameAsync` succeeds and `FinishInningAsync` fails, the message says "try again"; trying again records the *same* player's next frame. | [code] `ConcurrentMatchPlay.razor:348-363`. |
| F-8 | 3 | **No participant check on match play or match detail.** `ConcurrentMatchPlay` never compares the viewer with `Match.PlayerIds`, and neither `RecordFrameAsync` nor `FinishInningAsync` takes a caller id. Any signed-in player who has the match URL gets the live scoring screen with Finish enabled, and the detail page with every card. Flagged for the account/sign-in reviewer; it constrains the service design in §3.6. | [live] signed in as eli (not in the match): scoring screen rendered, Finish enabled (not pressed); `/matches/{id}` rendered in full. Anonymous requests get the sign-in page. `ConcurrentMatchPlay.razor:170-209`; `Detail.razor:1-4`. |
| F-9 | 2 | **Sequential matches drop the Efren flag.** `CreateMatchAsync` has no Efren parameter and follow-on games are created with the default. The setup form still shows the per-player Efren boxes when "Race to" is selected. | [code] `NewMatch.razor:583-600` passes no Efren flag; `IMatchService.cs:20-30`; `MatchService.cs:160`. |
| F-10 | 2 | **A tie is decided silently by seat order.** Tie-break 2 is earliest `CompletedAt`; under strict rotation that is always the lower seat, and seat 0 is the match creator. The result screen prints "Winner: X" with no mention that totals were level. Whether that rule is right is the owner's / pool reviewer's call; that it is hidden is a UI defect. | [code] `MatchService.cs:357-370`; `ConcurrentMatchPlay.razor:35-38`. |

### 1.1 How F-1 was reproduced

1. Match `a3b0d6ad…` (4 players), four innings recorded on the match screen: carey 4, carey_b 0, george 1; tom to shoot frame 1.
2. Opened carey's card directly at `/games/91519bb1…/play` — the URL `/games` and the `/play` resume list produce for it.
   The solo scorer rendered it as an ordinary game ("Frame 2 of 9", total 4), with nothing saying it belongs to a match.
3. Tapped the 3-ball, pressed Finish. Solo screen: "Frame 3 of 9", total 5.
4. Back on `/matches/a3b0d6ad…/play`: still "TOM'S TURN · Frame 1 of 9"; the waiting list shows carey at
   **frame 3/9** and everyone else at 2/9. carey has shot an inning out of turn and the match does not know.

The match is left in that state on purpose as a specimen (see §8).

---

## 2. Critique of the current match screens

### 2.1 Concurrent match play, phone 390x844

![current phone](../../../screenshots/review/pass2-match/p-match-play-viewport.png)

Measured positions [live]: callout 160-340, Finish 283-327, rack 373-797, the shooter's own card starts at 816,
"Up next" starts at 1083.

- **Whose turn**: an 11px uppercase eyebrow ("CAREY'S TURN"). The largest text on the screen is the page title
  "Group match in progress", which carries no information. After Finish the screen is visually identical except
  for that eyebrow; an Efren player gets "EFREN · CAREY_B" in the same slot, which drops the word "turn".
- **Totals**: none in the first viewport. The shooter's total is at y≈1000, the other players' at 1083+.
  Nobody at the table can see the match score without scrolling past the rack.
- **Finish is above the rack** (y=283, rack 373-797): the thumb goes down to tap balls, then back up to commit.
  The solo screen moved this to the bottom for that reason.
- **The shell is still on screen**: the hamburger (top) and the four-tab bar (bottom) take ~130px that the solo
  scorer gives to the rack; the tab bar sits directly under "Clear / Break & run".
- **"Up next" reorders every inning** and labels rows "SEAT 2". Seat numbers mean nothing to players, and a
  list whose rows move is the opposite of the solo screen's "nothing moves" rule. The shooter is absent from
  the list, so there is no single place that shows all players in a fixed order.
- **Hand-off**: none. Finish swaps the card instantly. The only guard against charging the next player is the
  `_committing` flag. There is no confirmation of what was just saved and no undo.
- **"Break & run" sets the break bonus** (`ConcurrentMatchPlay.razor:304-309`); the solo screen's "All nine"
  deliberately does not. Same label position, different scoring.

### 2.2 Concurrent match play, laptop 1280x900

![current laptop](../../../screenshots/review/pass2-match/d-match-play-viewport.png)

The old nine-column `ScoreCardGrid`: the active cell walks left to right, the Finish button is in the callout
above it, "Up next" starts at y=737 and the second waiting player is below the fold with four players.
No keyboard. The callout shows decorative 1-ball and 9-ball images next to the Finish button that look like
controls and are not.

### 2.3 Match end

`ConcurrentMatchPlay.razor:31-52`: "Match complete", "Winner: X", a name/total list, "View match details",
"Back to profile". No frame-by-frame comparison, no margin, no rematch, no statement of a tie (F-10). The
sequential variant (`Matches/Play.razor:27-50`) shows round wins only.

### 2.4 Sequential dispatcher (`Matches/Play.razor`)

Besides F-2: the page is a static card saying "Continue scoring this game … come back here for the next game",
which makes the user the state machine. Creating the next game happens as a side effect of a GET render
(`:191-195`). The scoreboard shows round wins with no label ("carey 0 / carey_b 0"); a pushed round leaves it
at 0-0 with no explanation. "Abandon match" is a one-tap ghost button with no confirmation (`:108-112`).

### 2.5 Match detail (`/matches/{id}`)

- An in-progress match has **no "Continue match" link**; this page is the only match link on the profile.
- Concurrent matches label each player's card "Game 1 … carey broke". They are not games 1-4, they are four
  cards of one match.
- Frames are "F1 4" chips: no running total, no ball set, no break marker.
- Status renders the raw enum ("InProgress").
- The title for four players is a comma list in an `h1`; the header scoreboard repeats the same names.

### 2.6 "Play with others" on `/play`

- The fold opens to an 808px form whose submit button is at y≈1683 on a phone.
- The Format radio group only appears for exactly two players; it changes meaning (and breaks Efren, F-9)
  without saying so.
- "1–4 players total": a one-player "match" is a solo game with extra steps; the solo button is above.
- The break order is the row order; nothing says so, and rows cannot be reordered.

---

## 3. Migration design

### 3.1 Principles carried over from the solo screen

1. One screen, nothing scrolls on a phone, no control moves between innings.
2. The rack and the commit bar are identical to solo: same `FrameRack`, same commit bar markup and classes,
   same keyboard, same localStorage mirror, same `FrameEntry` path.
3. The only new region is a **match board** that replaces the single `ScoreStrip` row. Players are listed in
   seat order and never reorder.
4. The shooter's name is the largest text on the screen and is repeated on the Finish button.

### 3.2 Components

| Component | Change |
| --- | --- |
| `Shared/FrameRack.razor` | Reused unchanged. |
| `Shared/ScoreStrip.razor` | Add `Compact` (bool). Compact renders the nine cells at 1.5rem high with the frame score only (no frame number, no running total), not focusable; the active cell keeps `--active`. Add `ReadOnly` (bool) so the full strip can be shown without edit buttons on the result/detail pages. |
| **New** `Shared/MatchBoard.razor` | One row per player in seat order. Row = seat colour bar, name, Efren mark, compact strip, total. Exactly one row is *expanded* to the full `ScoreStrip` (default: the shooter). Tapping a collapsed row's header expands it instead (to read or correct that player's card); tapping it again, or committing, returns to the shooter. Parameters: `Players` (seat, name, `Game`, isEfren), `ShooterSeat`, `ExpandedSeat`, `PendingPoints`, `EditingFrame`, `Disabled`, `AllExpanded` (laptop/result), `OnRowSelected(seat)`, `OnFrameSelected(seat, frame)`. |
| **New** `Pages/Matches/MatchPlay.razor` (replaces `ConcurrentMatchPlay.razor`) | Hosts top bar, `MatchBoard`, notice line, `FrameRack`, commit bar. Root carries `data-nn-play` so `play-session.js` (keyboard, wake lock) applies with no JS change. Shares the grid CSS with `Games/Play.razor.css` — move the `.nn-play*` layout rules to a non-isolated stylesheet (`wwwroot/css/play.css`) or duplicate the 60 lines; do not fork the look. |
| `Shared/TurnCalloutCard`, `ScoreCardGrid`, `FrameCell`, `BallPicker` | Deleted once `Games/Details` moves to `ScoreStrip ReadOnly` (§6). |

Extract the entry state from `Games/Play.razor` (`_breakBonus/_balls/_breakScratch`, `Entry`, `ApplyEntry`,
`Serialize/TryParseEntry`, persist/clear, `EntryOf`) into a small class (`Web/Services/FrameEntryBuffer.cs`)
before writing the second consumer. Two copies of the scratch rules is how F-3 and the "Break & run" divergence
happened.

### 3.3 Phone layout (390 wide, any height ≥ 640)

![match play, phone](wireframes/M-phone-match-play.svg)

Grid rows, top to bottom (same template as `.nn-play`, `auto auto auto minmax(0,1fr) auto`):

| Region | Height | Content |
| --- | --- | --- |
| Top bar | 3.25rem | Left: **shooter name** (h1, `--nn-text-xl`) + "Frame 3 of 9" + Efren tag. Right: shooter's total `21/99`. Far right: `⋯` (Match details, Abandon match…). A 4px seat-colour bar on the left edge. |
| Match board | 2 players: 4rem + 1 × 2rem = 6rem. 3: 8rem. 4: 10rem | Expanded row (full strip, 4rem) for the shooter; collapsed rows (2rem) for the others: `name · E · compact strip · total`. "next" tag on the following shooter. |
| Notice | 2rem reserved | Error, "Editing george · frame 2", or the saved line: "carey +4 → 21 · Undo". |
| Rack | `minmax(0,1fr)` | `FrameRack`, unchanged. Needs ~23rem minimum (break bar, scratch, 3 ball rows at 4rem, Clear/All nine). |
| Commit bar | 3.75rem | `[Undo carey]` `[Finish carey_b · frame 3   +6 → 21]` |

Budget at four players: 3.25 + 10 + 2 + 23 + 3.75 = 42rem = 672px. That fits an 844px viewport with 170px
to spare and just fits a 667px one (iPhone SE / Safari with toolbars). The app shell's tab bar and hamburger
must be hidden on this route exactly as on the solo scorer; with them present four players do not fit.
Below 640px tall, collapse the board to the shooter's row plus a single "3 others · leader george 34" line
that expands as an overlay.

Why not four full strips: 4 × 4rem = 16rem pushes the rack under its minimum on a 667px viewport. Why not
totals only: the frame-by-frame comparison is the thing players look at between innings, and the compact
strip costs 2rem.

### 3.4 Laptop layout (≥ 1024px)

![match play, laptop](wireframes/M-laptop-match-play.svg)

Two columns, the solo template (`minmax(0,1fr) 25rem`):

- **Left**: top bar; `MatchBoard` with `AllExpanded` — every player gets the full 5.5rem strip
  (4 players = 22rem), every finished frame on every strip is an edit button; the shooter's row is outlined;
  notice line; side facts (leader and margin, frames left, key hints).
- **Right, fixed 25rem**: rack and commit bar, exactly as solo. Never moves, never scrolls.
- Keys: the solo set (`1-9 B S A C Enter`) via `data-nn-key`; nothing new. Do not add a key that changes the
  shooter.

### 3.5 Hand-off between players

No blocking interstitial for concurrent play. Thirty-six "Ready" taps in a four-player match is a tax, and
in practice one person usually keeps score. Instead make the change of shooter impossible to miss and cheap to
reverse:

1. Top bar and Finish button both carry the shooter's name; the top bar's seat-colour bar and the board row
   highlight move together (150ms; none under `prefers-reduced-motion`).
2. The notice line shows what was just saved **for whom** for 8s with an Undo: "carey +4 → 21 · Undo".
3. Finish is disabled for 400ms after the shooter changes, in addition to the `_committing` guard, so a
   double tap cannot land on the next player.
4. The half-entered rack is keyed to the game and frame (§3.8), so a restored entry can never be applied to a
   different player.

For sequential matches the device genuinely changes hands once per nine frames. Keep the existing
"Hand the device to X" screen, but render it inside `MatchPlay` (interactive, no form post) between games.

### 3.6 Service changes (`IMatchService`)

The core change: **stop treating `Match.CurrentPlayerSeat` as independent state.** In strict rotation the
shooter is a pure function of the games: the incomplete game with the lowest `(CurrentFrameNumber, seat)`.
Compute it (`MatchService.ActiveSeat(match, games)`), keep writing the field as a cache for queries. Then a
partial failure cannot desync (F-7), undo needs no inverse rotation (F-5), and a frame recorded through any
other door self-corrects (F-1).

```csharp
// Records the shooter's frame and advances the match. One call, replaces
// GameService.RecordFrameAsync + FinishInningAsync from the UI.
// Errors: MatchNotFound, NotAuthorized (byPlayerId not in PlayerIds), MatchNotInProgress,
//         StaleTurn (gameId/frameNumber is not the active seat's current frame), InvalidEntry.
Task<ServiceResult<MatchDetail>> RecordInningAsync(
    Guid matchId, Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId, CancellationToken ct = default);

// Reopens the most recently recorded inning (the predecessor of the active (frame, seat)).
// Returns the detail plus the entry that was there so the rack can be refilled.
Task<ServiceResult<InningUndo>> UndoInningAsync(Guid matchId, Guid byPlayerId, CancellationToken ct = default);

// Rewrites a finished frame of ANY card in the match. Any participant may do it while the match is
// in progress; after completion it recomputes WinnerPlayerId (F-6).
Task<ServiceResult<MatchDetail>> EditInningAsync(
    Guid matchId, Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId, CancellationToken ct = default);

// For /games and /play: which of these games belong to a match.
Task<IReadOnlyDictionary<Guid, Guid>> GetMatchIdsForGamesAsync(IReadOnlyCollection<Guid> gameIds, CancellationToken ct = default);
```

- `RecordInningAsync` calls `Game.RecordFrame(entry)` (the path `IGameService.RecordFrameAsync(FrameEntry)`
  already uses), so match frames store `BallsPocketed` and `BreakScratch` and F-3 is closed by
  `entry.Problem`.
- `StaleTurn` is what makes a second tab, a double tap or a restored old page harmless.
- For sequential matches `RecordInningAsync` does the same record, and when the game completes runs what
  `OnGameCompletedAsync` does today, passing the next shooter's Efren flag. That needs the flag stored on the
  match: add `Match.EfrenPlayerIds` (or per-seat setup). This is a Model change and triggers the impact
  review in `CLAUDE.md`; it is step 7 below, not step 1.
- `GetMatchIdsForGamesAsync` is a `matches.find({ gameIds: { $in: … } })` with an index on `gameIds`. This
  avoids adding `Game.MatchId` to the model for now.
- `GameService.EditFrameAsync` / `AbandonGameAsync` / `RecordFrameAsync` must refuse a game that belongs to
  an in-progress match (`GameInMatch`), or delegate to the match service. `GameService` cannot depend on
  `MatchService` (`MatchService` already depends on `IGameService`); do the check with `IMatchRepository`.
- `GetMatchDetailAsync` gains a viewer id and returns null for non-participants unless the match is visible
  to them (audience rule: other reviewer's lane).

### 3.7 Edit and undo across players

- **Undo** (commit bar, left): always the last recorded inning, labelled with its owner: "Undo carey".
  It reopens that frame with the stored balls in the rack; the shooter becomes that player again
  (derived, §3.6).
- **Edit** any finished frame of any player: phone — tap the player's row to expand it, then the frame;
  laptop — click the frame. The rack switches to edit mode exactly as solo (`Cancel` / `Save frame 2 · 7`),
  the notice reads "Editing george · frame 2", the top bar keeps showing the real shooter, and the live
  entry is stashed and restored (`_stashedEntry`, as in `Games/Play.razor:554`).
- **Efren**: `ScratchEndsFrame` follows the card being *entered or edited*, not the shooter. The Efren tag
  sits on the board row and the top bar. Editing an Efren player's frame while a standard player is the
  shooter must show the Efren scratch behaviour.
- Who may edit: any participant, while the match is in progress and on the result screen. That matches how
  the screen is used (one phone, one scorekeeper). Log `byPlayerId`.

### 3.8 Persistence

- Key: `m:{matchId:N}:{gameId:N}:{frame}` through the existing `nnPlay.save/load/clear`. Restore only if the
  key matches the active game and frame after load; otherwise clear it.
- Committed state needs nothing new: the match and games are already server state; a reload lands on the
  right shooter.
- Wake lock and keyboard come from `data-nn-play`.

### 3.9 Match end and ties

Result state of the same page (no navigation): the board with every row expanded and read-only-with-edit,
rows ordered by seat (not by rank — nothing moves), a rank badge and total on each row, the winner's row
outlined. Headline: "carey wins by 7" / "carey and tom tied at 61 — carey wins on perfect frames (2–1)" /
"Tied at 61" if the owner decides a full tie is a tie. Actions: **Rematch** (same players, same Efren flags,
break order rotated by one), "Match details", "Done". "Tap a frame to correct it" stays available and
recomputes the result.

Open question for the owner (rules, not UI): whether the seat-order tie-break (F-10) should exist at all.
`Match.WinnerPlayerId` is already nullable.

### 3.10 Entry points

- `/games` and the `/play` resume list: a match game shows "Match · vs carey_b, george" and links to
  `/matches/{matchId}/play`. Group the cards of one match into one row.
- `/matches/{id}`: "Continue match" button when in progress.

---

## 4. Implementation order

Smallest shippable step first. Steps 1-3 are defect fixes with no visual change.

| # | Step | Files | Closes |
| --- | --- | --- | --- |
| 1 | Route match games to the match. Add `IMatchRepository.GetByGameIdsAsync` + index on `gameIds`; `IMatchService.GetMatchIdsForGamesAsync`; use it for the links in the list and resume list; `Games/Play` redirects to `/matches/{id}/play` when its game is in an in-progress match; `GameService.AbandonGameAsync` refuses `GameInMatch`. | `Repository/Repositories/(I)MatchRepository.cs`, `NinetyNineDbContext.cs` (index), `Services/(I)MatchService.cs`, `Services/GameService.cs`, `Pages/Games/List.razor`, `Pages/Matches/NewMatch.razor`, `Pages/Games/Play.razor`, tests | F-1 |
| 2 | `RecordInningAsync` with derived active seat, participant check, `StaleTurn`, `FrameEntry`. `ConcurrentMatchPlay` calls it instead of the two calls, builds a `FrameEntry`, disables Finish on `Entry.Problem`. `FinishInningAsync` stays for now, marked obsolete. | `Services/(I)MatchService.cs`, `Pages/Matches/ConcurrentMatchPlay.razor`, `tests/NinetyNine.Services.Tests/MatchService*Tests.cs` | F-3, F-7, part of F-8; match frames now store balls |
| 3 | `UndoInningAsync`; wire the existing `TurnCalloutCard` Undo (`CanUndo`). | same + `ConcurrentMatchPlay.razor` | F-5 (undo half) |
| 4 | Extract `FrameEntryBuffer`; add `ScoreStrip.Compact` / `ReadOnly`; build `MatchBoard`; bUnit tests. Solo screen behaviour unchanged (run `ux-smoke.mjs`). | `Web/Services/FrameEntryBuffer.cs`, `Shared/ScoreStrip.razor(.css)`, `Shared/MatchBoard.razor(.css)`, `Pages/Games/Play.razor`, `tests/NinetyNine.Web.Tests` | — |
| 5 | `MatchPlay.razor` for concurrent matches: new layout phone + laptop, `data-nn-play`, localStorage mirror, hand-off notice, shell hidden. Switch `Matches/Play.razor` to it; delete `ConcurrentMatchPlay`. Extend `ux-smoke.mjs` with a two-player match (score, undo, reload mid-entry, finish). | `Pages/Matches/MatchPlay.razor(.css)`, `Pages/Matches/Play.razor`, shared play CSS, `scripts/ux-smoke.mjs`, `scripts/ux-shots.sh` | F-4, §2.1, §2.2 |
| 6 | `EditInningAsync` + edit-any-frame in `MatchBoard`; result state with winner recompute, tie wording, Rematch. | `Services/(I)MatchService.cs`, `MatchPlay.razor`, `MatchBoard.razor` | F-5, F-6, F-10 (display) |
| 7 | Sequential matches on `MatchPlay`: per-player Efren stored on `Match` (Model change → schema, exporter, snapshots, class map, tests per the impact-review rule), hand-off screen between games, next game created by `RecordInningAsync` not by a GET. Until this ships, **hide "Race to" / "Best of" in the setup form** (one-line change in `NewMatch.razor`), because F-2 makes them unplayable. | `Model/Match.cs`, `SeedData/mock-*.schema.json`, `MockDataExporter.cs`, `BsonConfiguration.cs`, `Services/MatchService.cs`, `Pages/Matches/Play.razor`, `NewMatch.razor` | F-2, F-9, §2.4 |
| 8 | `Matches/Detail` and `Games/Details` on `ScoreStrip ReadOnly` + ball rows; delete `TurnCalloutCard`, `ScoreCardGrid`, `FrameCell`, `BallPicker`. | `Pages/Matches/Detail.razor`, `Pages/Games/Details.razor`, `Shared/*` | §2.5, H-4 |
| 9 | Leaderboard and history items (§5, §6). | `Pages/Stats/Leaderboard.razor`, `Pages/Games/List.razor`, `Services/StatisticsService.cs` | L-*, H-* |

The "hide Race to / Best of" part of step 7 should ship with step 1.

---

## 5. Leaderboard (`/stats`)

See findings L-1 … L-8 in §7. Proposed shape:

- **Phone**: one 3rem row per player — rank, avatar, name, average (large), `best 87 · 14 games` (small) —
  instead of a three-line card each (20 cards rendered at 390px, table hidden — [live] DOM count).
- **Filters as links, not a POST form**: `/stats?scope=friends&efren=1`. A segmented control
  (All / Friends / community…) plus an Efren toggle, each an `<a>`; no Filter button; state survives refresh
  and can be shared.
- **Your row**: highlighted when in the list; when outside it, pinned under the list ("31 · carey · 52.4").
- **Columns say what they are**: "Average" with a caption "completed games only, minimum N games"; the
  minimum must exist (L-2) and be stated.
- **Empty states per cause**: no friends yet (link to Friends), no Efren games in this scope, load failed
  (retry) — not "No games played yet" for all three.

## 6. History and game details

- **Yes, Details should show which balls went in.** Under each frame cell of a read-only `ScoreStrip`, a
  3x3 dot grid (filled = pocketed, 9 marked), "B" for a break bonus, "S" for a break scratch. Frames with
  `BallsPocketed == null` show the score only, and one footnote says ball detail was not recorded for this
  game. Add two derived facts when every frame has a set: "9-ball made 6/9", "balls most often left: 7, 8".
  That is the data the practice player cannot get anywhere else. Laptop: nine columns. Phone: 3 rows of 3
  frames.
- **In-progress games**: the list does link straight to scoring (`List.razor:65-67`) — correct for solo, wrong
  for match games (F-1).
- **Completed games** go to Details, which has no "Correct a frame" link although `/games/{id}/play` supports
  editing a completed game. Add it.
- **Paging/filtering**: see H-1 … H-3.

---

## 7. Findings table

Severity 0-4 (4 = blocks the task or corrupts data). Effort S ≤ half a day, M ≤ 2 days, L more.

| ID | Route | Problem | Evidence | Sev | Effort |
| --- | --- | --- | --- | --- | --- |
| M-1 | `/matches/{id}/play` | Shooter identified only by an 11px eyebrow; page title is the largest text and says nothing | `p-match-play-viewport.png`; `ConcurrentMatchPlay.razor:65,213-222` | 3 | M (step 5) |
| M-2 | same, phone | No total — the shooter's or anyone's — in the first viewport; others' totals at y≥1083 | [live] metrics §2.1 | 3 | M |
| M-3 | same | Finish above the rack; app shell (hamburger, tab bar) left on screen | `p-match-play-viewport.png` | 3 | M |
| M-4 | same | "Up next" rows reorder every inning, labelled by seat number, shooter not in the list | `ConcurrentMatchPlay.razor:233-256`; [live] text dumps | 2 | M |
| M-5 | same | No feedback on what was saved for whom after Finish | [live] | 3 | S (step 3/5) |
| M-6 | same | "Break & run" sets the break bonus; solo "All nine" does not | `ConcurrentMatchPlay.razor:304-309` vs `Games/Play.razor:433-439` | 2 | S |
| M-7 | same, laptop | Old nine-column grid: active control moves each frame; no keyboard; decorative balls in the callout look like controls | `d-match-play-viewport.png` | 3 | M |
| M-8 | same | Efren shooter's eyebrow reads "EFREN · NAME" and drops "turn"; the only other Efren cue is the scratch label | [live] text dump "EFREN · CAREY_B" | 2 | S |
| M-9 | same | Result screen: no cards, no margin, no rematch, links to profile | `ConcurrentMatchPlay.razor:31-52` | 2 | M (step 6) |
| M-10 | same | Loading and error states are bare paragraphs; "corrupted Match/Game state" is shown to players | `:23,56-59` | 1 | S |
| M-11 | `/matches/{id}/play` (sequential) | Page is a static "go score, then come back" card; next game created during a GET | `Matches/Play.razor:91-105,191-195` | 3 | L (step 7) |
| M-12 | same | Round-win scoreboard unlabelled; pushes invisible | `Matches/Play.razor:79-89`; `MatchService.cs:418-420` | 2 | S |
| M-13 | same | "Abandon match" has no confirmation; concurrent matches have no abandon control at all | `Matches/Play.razor:108-112`; none in `ConcurrentMatchPlay` | 2 | S |
| M-14 | `/matches/{id}` | No "Continue match" for an in-progress match | `Detail.razor` (no link) | 3 | S |
| M-15 | same | Concurrent cards labelled "Game N … broke"; frames without running totals or balls; raw enum status | `Detail.razor:36,69-70,84-87` | 2 | S-M (step 8) |
| M-16 | `/play` fold | 808px form, submit at y≈1683 on a phone; break order implicit in row order; Format appears only at exactly two players | [live] form dump; `NewMatch.razor:194-222` | 2 | M |
| M-17 | `/play` fold | "1–4 players": a one-player match duplicates the solo button above | `NewMatch.razor:142` | 1 | S |
| L-1 | `/stats` | Filter is a POST form with a submit button: not linkable, refresh re-posts | `Leaderboard.razor:19-55` | 2 | S |
| L-2 | `/stats` | No minimum-games rule visible (or stated): ranking by average lets one good game top the board | `Leaderboard.razor:14,267`; `StatisticsService.cs:54-83` has no minimum and reads only the most recent 5000 games | 2 | S |
| L-3 | `/stats` | Viewer's own row not marked; no rank shown if outside the top 20; limit hard-coded | `Leaderboard.razor:103-153,267` | 2 | M |
| L-4 | `/stats` | One empty state for three causes; a load failure is swallowed and shown as "No games played yet" | `Leaderboard.razor:68-79,234-237` | 2 | S |
| L-5 | `/stats` phone | 20 stacked cards; rank, average and best need one row each, not a card | `p-stats.png` | 2 | S |
| L-6 | `/stats` | "Efren only" explained by a `title` tooltip — unreachable on touch | `Leaderboard.razor:45-46` | 1 | S |
| L-7 | `/stats` | Gold/silver/bronze row tint plus trophy on rank 1 only; rank 1-3 distinction is colour-only on rows | `Leaderboard.razor:106-131` | 1 | S |
| L-8 | `/stats` | Anonymous visitors get no filter and no explanation why | `Leaderboard.razor:17` | 1 | S |
| H-1 | `/games` | Hard limit of 50, no paging, no "older" link; game 51 is unreachable | `List.razor:173-174` | 3 | M |
| H-2 | `/games` | No filter (in progress / completed / Efren / venue / match) | `List.razor` | 2 | M |
| H-3 | `/games` | Stale in-progress games (7 months old) sit at full weight with no abandon action; the list is sorted by start time only | [live] list dump; `p-games-list.png` | 2 | S |
| H-4 | `/games/{id}` | Uses the old `ScoreCardGrid`; no ball detail although `Frame.BallsPocketed` is stored | `Details.razor:83-85` | 2 | M |
| H-5 | `/games/{id}` | No "Correct a frame" link to the edit-capable scorer | `Details.razor:139-142` | 2 | S |
| H-6 | `/games` | No Efren mark, no match mark on rows; total shown as "0 / 99" for a game with no frames | `List.razor:94-106,138-143` | 1 | S |
| H-7 | `/games/{id}` | Total score appears twice (header and first stat card); "Start new game" is the primary action on a history page | `Details.razor:68-71,90-95,141` | 1 | S |

---

## 8. Verification status and state left behind

Exercised live (390x844 unless noted): concurrent match play for 2 and 4 players, per-player Efren hand-off,
F-1, F-3, F-4, the non-participant half of F-8, the ownership guard behind F-2, match detail, `/stats`,
`/games`, `/games/{id}` (phone and 1280x900), the "Play with others" form.

Not exercised, read from code only:

- F-1 abandon path, F-6, F-7 (needs a fault between two calls), F-9, F-10 and every match-end / tie screen —
  no match was played to completion.
- A full race-to / best-of match (F-2 beyond the ownership guard), the hand-off interstitial, pushes.
- Leaderboard filters (friends / community / Efren only) and its empty states; anonymous `/stats`.
- `/games` with more than 50 games; the laptop table variants of `/games` and `/stats` were captured
  (`d-games.png`, `d-stats.png`) but not analysed beyond the code.
- The height budget in §3.3 is arithmetic from the solo CSS (`Games/Play.razor.css`), not a prototype. The
  23rem rack minimum in particular should be checked on a real 667px-tall phone before step 5 is committed.
- 3-player layout: not captured; it is the 4-player layout minus a row.

State left in the Development database:

- Match `a3b0d6ad-3aed-4c53-9e2b-64b917ffc731` (carey, carey_b [Efren], george, tom), in progress, created by
  this review. It is deliberately desynchronised (carey's card at frame 3, seat still on tom) and george's
  frame 1 is the invalid bonus-without-a-ball frame from F-3. Use it as a regression specimen or abandon it.
- **Mistake, corrected:** while reproducing F-1 the first time I used the wrong game id and recorded one frame
  (frame 4, 3-ball, +1) in `ef739585-f6bd-4055-a832-6d46ebdf75ce`, a solo Efren game of carey's started by
  someone else a few minutes earlier. I confirmed nothing else had changed, reverted it with the screen's own
  "Undo 4", and the game is back at frame 4 unplayed, total 1. If another reviewer saw that game jump to
  frame 5 and back around 02:34-02:38 UTC, that was this.
- Match `9f8086d4…` was viewed only.

Wireframes (Draw.io source + SVG export, both rendered and checked):
`wireframes/M-phone-match-play.drawio` / `.svg`, `wireframes/M-laptop-match-play.drawio` / `.svg`.
Regenerate: `drawio -x -f svg -o M-phone-match-play.svg M-phone-match-play.drawio` (same for laptop).
