# Efren, pass 2 — the rebuilt solo screen and match play

Reviewer: Efren (pool-domain SME). Date: 2026-12-12. Review only; nothing under `src/`, `tests/` or
`scripts/` was changed.

Settled and not reopened: break bonus 1, each ball 1, the 9 worth 2, 11 per frame, 99 per game;
standard scratch-on-break forfeits the bonus only and the inning continues; Efren scratch-on-break is
0/0/0 and the frame is over.

**How this was checked.** I drove the live app (Development, :5099) in headless Chromium over CDP,
same technique as `scripts/ux-smoke.mjs`, with a throwaway driver in my scratchpad. Three real games
were created as `carey`: one standard (`cbd3a18a-…`, nine frames, final 39) and two Efren
(`9ca36ca1-…`, `ef739585-…`, left in progress). Results were read back from the score strip after
each commit. Anything marked **(code)** was read in source, not exercised. Line numbers for
`Games/Play.razor` are from the current `master` (`66c6347`).

---

## 1. The solo screen, played

The short version: the rebuild is right. Total and all nine frames visible, a fixed rack, Finish at
the thumb, break first, the 9 labelled ×2, edit any frame any time. Every frame I walked scored
correctly under the owner's rules. What's left is two Efren holes that let you record a frame that
can't happen, a double-tap that eats frames, and a break-ball entry that is half a trap.

### 1.1 Frames walked (standard game)

| Frame played | Taps | Recorded | Correct? | Notes |
| --- | --- | --- | --- | --- |
| Dry break, missed the 1 | 1 (Finish) | 0 | yes | "Finish frame 1 · no score → 0". As cheap as it should be. |
| Ball on the break (the 3), then ran 1-2-4-5 | 7 (B, 3, 1, 2, 4, 5, Finish) | +6 | yes | After B, Finish reads "Tap the ball made on the break" until a ball is selected. See 1.3. |
| Scratch on the break with the 6 down, then 1, 2 | 5 (S, 6, 1, 2, Finish) | +3 | yes | Bonus forfeited, 6 kept, inning continues. B is disabled while S is on. Matches the owner's rule. |
| Dry break, 1, 2→9 combo, 2, 3, missed the 4 | 5 (1, 9, 2, 3, Finish) | +5 | yes | Inning continued after the early 9. See 1.4. |
| Break and run | 3 (B, All nine, Finish) | +11 | yes | |
| Dry break, ran all nine | 2 (All nine, Finish) | +10 | yes | |
| Scratch, then B tapped | — | B disabled | yes | You can't claim a bonus on a scratch break. Good. |
| B ticked, nothing else, Finish | blocked | — | yes | Finish disabled; Clear then Finish records 0. |

Order of play: nothing on this screen makes you enter things out of order. Break row is first,
balls are next, Finish is last. Nothing moves between frames. On a phone (`06-phone-scoring.png`)
everything fits without scrolling.

Each tap is still a Blazor Server round trip (`Play.razor:412-416` → `PersistEntryAsync`). Locally
it's instant; on pool-hall wifi it isn't. I can't measure that from here. The localStorage mirror
(`Play.razor:692-706`) means a dropped circuit doesn't lose the frame, which was the big one.

### 1.2 Efren game — **two ways to record a frame that cannot happen, and a double tap that eats frames**

| Action | Taps | Result |
| --- | --- | --- |
| Scratch on the break | 1 | Frame committed 0/0/0 immediately. Correct. |
| Dry break, ran 1-4 | 5 | +4. Correct. |

**(c) Is 0/0/0 reachable in one tap without mis-tap risk?** One tap, yes. Without risk, no.

1. **Double tap commits two frames at zero. Verified.** S, then S again 350 ms later: frames 2 *and*
   3 recorded at 0 (game `ef739585-…`, strip `1 1 | 2 0 | 3 0`). The `_committing` guard
   (`Play.razor:448`, `:470`) only covers the round trip. Once frame 2 is saved, frame 3's Scratch
   is live in the same spot and takes the second tap. A chalky thumb under a table light does this.
   The same mechanism applies to **Finish in either mode**: an empty entry is valid ("no score"), so
   a bounced Finish commits the next frame as 0 **(code: `Play.razor:222-226`, guard released at
   `:499`)**. Undo goes back one frame per tap, so recovery is two Undos and a re-entry.
   *Fix:* ignore commit-type taps for ~800 ms after a commit, or until the toast has rendered.

2. **Undo of an Efren scratch frame leaves the scratch flag on with the balls live. Verified.**
   After Undo the frame comes back with S pressed, B disabled, balls enabled, Finish enabled. I
   tapped 1 and 2 and Finish: frame 3 stored **+2 with `BreakScratch=true`** in an Efren game. Under
   rule 3 that frame is 0. The same hole exists through **edit**. Open a finished Efren frame from
   the strip and S sets scratch without committing (`Play.razor:458-463`), but the balls stay
   tappable. Frame 1 saved as scratch plus the 5 = 1 point.
   Root cause: `FrameEntry.Problem` (`FrameEntry.cs:42-56`) has no idea what variant it is, and
   neither `Game.CompleteCurrentFrame(FrameEntry)` (`Game.cs:225-237`) nor `EditCompletedFrame`
   (`Game.cs:246-268`) checks `IsEfrenVariant`. *Fix:* the model rejects
   `IsEfrenVariant && BreakScratch && BallsPocketed.Count > 0`. In the UI, while scratch is on in an
   Efren entry, disable the balls and show one control, "Not a scratch", that clears it.

3. **Recovering from a mis-tap is not obvious.** After Undo, tapping S again doesn't toggle it off.
   In Efren mode it **re-commits the frame at 0** (`Play.razor:458-463`). The only way out is Clear.
   That's a trap: the button that caused the problem looks like the button that undoes it.

4. **Placement.** In Efren mode the Scratch control commits the frame, but it sits in the break row
   next to the B toggle and looks like a toggle (`FrameRack.razor:49-87`; screenshot). In standard
   mode the same control *is* a toggle. One spot on the screen, two behaviours, depending on a flag
   set at game start. The small "frame over" caption is the only cue. Either leave it where it is
   and make the post-commit toast say "Frame 3: scratch on the break, 0 · **Undo**" (the toast
   currently offers Edit, which opens the frame with the scratch still on), or keep the toggle
   semantics in both modes and let Finish commit. I'd do the first: one tap is right for a frame
   that's over, as long as the undo is one obvious tap away.

### 1.3 (a) Break balls: "tick the bar, then also tap that ball" — natural or a trap?

Half a trap. The guard `FinishBlockedLabel` (`Play.razor:393-395`) only fires when B is ticked and
**no** ball is selected. A player who taps B, then taps the balls from the *run* (1, 2, 4, 5) and
forgets the 3 that fell on the break, gets Finish enabled after the first ball and is short one
point. The rack *shows* the 3 unticked, so a player who reads the table ("what's gone?") gets it
right. A player who reads his memory of the inning ("I made 1, 2, 4, 5") doesn't. Both kinds exist.
I'd bet the second is more common, because the break feels like its own event.

**Does knowing which ball(s) fell matter for practice?** Not much which ball; more how many, and
whether the 9 went.
- *How many* separates a break that spreads the rack from one that cuts a wing ball in. That's
  the useful break stat after "ball on the break %" and "scratch %".
- *9 on the break* is a break stat today buried in the ball count.
- *Which* ball (1 in the side vs. a wing ball in the corner) tells a serious player whether his
  break is controlled. That's a nice-to-have.
- The bigger payoff: with break balls separated, you get **balls run after the break**, which is
  the actual run-out skill and the number this app can't produce now.

*Fix (pleasant, not must):* make the break row its own step. Balls tapped while the break bar is
lit are break balls and render with a distinct mark. The bonus is derived (`break set non-empty &&
!scratch`), so the B toggle and the double entry both go away. Same tap count as today for a ball
on the break; one fewer for a dry break if "Dry" is the default. That needs a `BreakBalls` field,
which is a Model change and triggers the impact review in `CLAUDE.md`.

### 1.4 (b) An early 9 — does the inning continue, and does the screen mis-score?

What the screen does: it never ends a frame on its own. Finish is always manual. You can tap the 9
and keep tapping balls (frame 4 above: 1, 9, 2, 3 = +5).

That matches the app's written rule. `README.md` under "Pocketing the 9-ball": a 9 on the break or
as a combination "does not end the frame … the player continues". The owner kept the app's rules.
The screen allows exactly that, and it would equally allow a player who stops at the 9 to stop.
**No mis-score, so no owner question.** The one shape it couldn't record is a re-spotted 9 made a
second time (the ball set holds the 9 once). Neither ruleset spots it, and the 11-point cap rules it
out.

### 1.5 What it lets you record that can't happen / can't record what can

**Can record, can't happen:**
- Efren scratch with balls (1.2 #2). The only real one.

**Can happen, can't record:**
- **Why the inning ended**: miss, foul, ran out. Still not stored. It matters for Progress (1.6).
- **Balls pocketed on a foul shot.** They don't count and the frame ends (`README.md`, "Fouls"). The
  right entry is "don't tap them". A player recording "what's gone from the table" over-counts.
  No prompt, no foul outcome. Same as pass 1 (A3), still open.
- **Which balls fell on the break** (1.3).

Neither of the last two can be invented; they need fields. Both sit under the owner's earlier
question about storing the end reason and break balls.

### 1.6 Progress stats — is "lowest ball not pocketed" where the run stopped?

**The definition is right for rotation.** After the break you must contact the lowest ball first,
so when an inning ends on ball N, every lower ball is already down. The lowest ball still up is the
ball you were on. A carom or combo that drops a *higher* ball out of order doesn't change that.
Under the owner's rules an early 9 doesn't either, because the inning continues
(`PracticeProgress.cs:60-65`).

**What it gets wrong:**
1. **Efren scratch on the break counts as "stopped on the 1."** A 0/0/0 frame has an empty ball set,
   so `lowestLeft = 1` (`PracticeProgress.cs:63`). That's a break failure, not a miss on the 1.
   Exclude `BreakScratch` frames in Efren games, or bucket them as "Break".
2. **No end reason**, so "stopped on the 4" lumps a missed 4, a scratch while shooting the 4, and an
   illegally pocketed 4 together. The ball is right; the cause is unknown.
3. **Raw counts point at the 1 for nearly everybody, so "Most often stopped on" (`:41-44`) tells a
   player nothing.** Every frame faces the 1; only the good ones reach the 7. With a flat 12% miss
   rate per ball, the stop shares run
   `[0.120, 0.106, 0.093, 0.082, 0.072, 0.063, 0.056, 0.049, 0.043]` for balls 1-9, 31.6% run-outs
   (computed: `(1-p)^(n-1)·p`). Give that player a real hole at 20% on the 6 and the 6 scores 0.106.
   It still loses to the 1. The number a player needs is the **conditional** one: of the frames
   that got to ball N, what share ended there. That's
   `stoppedOn[N] / (stoppedOn[N] + frames that got past N)`, computable from data already stored.
4. **Frames recorded in concurrent matches have no ball set** (see 2.4). They drop out of every
   ball-set figure. The `FramesWithBallSet` denominator is honest about it, at least.

**What a practising player looks at each week:**
1. **Average game total, last 5-10, with the trend.** There (`RecentAverage`, `Trend`, bar chart).
2. **Run-out rate**: share of frames where all nine went (10 or 11). **Not there.**
   `StoppedOn` explicitly drops those frames (`PracticeProgress.cs:20-21, 64`), and nothing counts
   them. Of the three, this is the one I'd add.
3. **Ball on the break %.** There (`BreakBallRate`). Scratch-break % is there too and worth keeping.

"9-ball made %" is mostly a duplicate of run-out rate under these rules. "Most often stopped on"
should become the per-ball conditional rate, or go.

---

## 2. Match play, from a player's chair

### 2.1 How 99 is actually played against somebody

The app's own README describes it: "Play is divided into Nine Frames (racks) for each player … The
incoming player then begins their frame with a new rack and play rotates after each frame ends …
Each player racks for themself." That's **alternating frames on one table**. A shoots his frame 1,
B shoots her frame 1, and so on. Both scorecards are disjoint and the totals are compared at the
end. It's competitive ghost: no defence, no shared rack.

So:
- **`Concurrent` / alternating innings is the real format.** For two players it should be the
  default and the obvious choice, not one of three equal radio buttons (`NewMatch.razor:201-231`).
- **Sequential "race to N rounds" / "best of N" is not a format I know of for 99.** A round is 18
  frames, call it 45-60 minutes on one table. Race to 5 is at least five rounds, so four-plus hours,
  and a push replays a whole round. On one table, B sits in a chair for half an hour while A shoots
  nine racks. The only place sequential makes sense is **two tables at once** (league-night
  style: each shoots nine on his own table, compare totals). There it needs two devices, each
  signed in as its own player. If people want more than one game, they'll play "two out of three"
  alternating-frame games. Nobody plays a race to 5. I'd fold sequential into "N alternating
  games" and drop race/best-of rounds, unless the owner knows a room that plays it.
- **Points on the wire is how a pool player handicaps a points game**, not stakes text. "I'll give
  you 15" means B starts at 15. That's the natural weight for 99 and it's absent. Nice later.

### 2.2 Who breaks, who racks — the app has the wrong question

**In 99 everyone breaks every one of his own racks.** There's no "who breaks" decision. What a lag
or a flip decides is **who shoots first**. In an alternating points game, shooting **second** is the
edge in frame 9: you know exactly what you need, like having the hammer in curling. The lag winner
should pick the order.

What the app does:
- Concurrent: the creator is always seat 0 and always shoots first. The roster is built creator-first
  (`NewMatch.razor:544`) and `CurrentPlayerSeat = 0` (`MatchService.cs` in
  `CreateConcurrentMatchAsync`). The "Lag for break / Coin flip / Agreed" choice
  (`NewMatch.razor:467-472`) is stored and **changes nothing**. Who won the lag is never asked.
  *Fix:* replace "Break method" with "Who shoots first?" (pick a player). Keep "how decided" as
  optional metadata if anyone cares.
- Sequential: "Hand the device to X — X breaks the next game" (`Matches/Play.razor:56-60`), "Game
  2: X breaks" (`:95`). Wrong words for 99. It's "X's game".

**Racking:** each racks for himself per the README. The app doesn't need to say anything. A line on
the hand-off screen ("Tom — rack and break, frame 4") does no harm.

### 2.3 Ties

- **Concurrent** (`SelectConcurrentWinner`, `MatchService.cs`): total, then most 11-frames, then
  **earliest `CompletedAt`**. In alternating play the player in seat 0 finishes frame 9 first *by
  construction*. So the last tie-break always goes to whoever shot first, which today is always the
  creator. That's not a tie-break, it's a coin weighted toward whoever held the phone. Perfect frames
  as the first tie-break is defensible but unusual. A pool room settles a tie in a points game with
  **one more frame each, sudden death**, or calls it a draw. The model can't express either: a Game
  is exactly nine frames, and a Match has a single `WinnerPlayerId`. **Owner question.**
- **Sequential**: equal totals is a "push" and the round is replayed (`MatchService.cs`,
  `TallySequentialWins`; `NewMatch.razor:229-231`). Consistent, but replaying 18 frames to break a
  tie is a lot of pool. "Push" is gambling talk for a bet returned. Players will understand it. On
  the result screen, "tie" reads better.

### 2.4 The concurrent screen is still the old screen

`ConcurrentMatchPlay.razor:84-104` renders `TurnCalloutCard` + `ScoreCardGrid`, **not** `FrameRack`.
Everything fixed on the solo screen is still broken here, and this is the screen two people use at
a bar table:
- Laptop picker clipping and commit-above-rack layout, per the round-1 findings **(code; not
  re-rendered this pass)**.
- Frames are saved as bare counts: `RecordFrameAsync(gameId, frame, breakBonus, ballPoints)`
  (`ConcurrentMatchPlay.razor:346-350`), the `int, int` overload (`GameService.cs:37-59`). No ball
  set, no scratch flag. Match frames can't be edited by ball later, and they feed nothing in Progress.
- No "break bonus needs a ball" check: `PendingPoints` is just `bonus + balls`
  (`ConcurrentMatchPlay.razor:284`), so B alone can commit 1 point **(code)**.
- The Efren scratch commits the inning (`:320-334`) but stores no scratch flag. A double-tap there
  hits the same mechanism as 1.2 #1 and charges the next player's frame **(code)**. That's worse than
  solo, because it's someone else's score.
- No undo. The comment at `:79-83` says why: there's no `RewindInningAsync`. In a two-player game
  the most common correction is "wait, that was my 6, not yours". Without undo, a wrong commit
  stands, or gets fixed later through edit **(not checked whether edit is reachable for the other
  player's game from this screen)**.

### 2.5 Sequential matches: you can probably score only the creator's games — **(code, not exercised)**

`Matches/Play.razor:101` sends you to `/games/{id}/play` for the current game. `Games/Play.razor:309`
lets you in only if `game.PlayerId == _playerId`; anyone else gets "Game not found". In a
sequential match, game 2 belongs to the opponent. So "Hand the device to Tom" hands Tom a phone
signed in as Carey, and Tom's game shows "Game not found". I didn't create a sequential match to
prove it. The code path is short and unambiguous. Also, `Games/Play` knows nothing about matches
(no `MatchId` on `Game`, no match reference in the page). When frame 9 is done it offers "Play
again" (a new **solo** game) and "Progress", not "Back to the match". The match only advances when
someone reopens the match page, which is when `OnGameCompletedAsync` runs
(`Matches/Play.razor:195-210`).

### 2.6 What two players at a bar table want from the phone between frames

1. **Big hand-off:** "Tom — frame 4", with both totals side by side ("Carey 27 · Tom 31"). The
   current "Up next" cards (`ConcurrentMatchPlay.razor:106-140`) are close, but they say "Seat 2".
2. **The live entry surface for the incoming shooter**: the `FrameRack` screen, not the grid.
3. **In the last frame, the target:** "Tom needs 9 to tie, 10 to win." That's the most-asked question
   at the table in any points game, and the app has every number it needs.
4. **One-tap undo of the last frame**, whoever shot it.
5. A way to fix the *other* player's frame when he says you scored it wrong.
6. Screen stays awake during the match (inferred need; I didn't check for a wake lock).

### 2.7 Terminology a player wouldn't use

| App says | Where | Player says |
| --- | --- | --- |
| "Seat 2" | `ConcurrentMatchPlay.razor:120-121` | The player's name. Seats are for card games. |
| "Lag for break" | `NewMatch.razor:469` | "Lag for order" / "Who shoots first?" — every player breaks his own racks in 99. |
| "X breaks the next game" | `Matches/Play.razor:57-60, 95` | "X's game" / "X shoots". |
| "Group match in progress" | `ConcurrentMatchPlay.razor:65` | "3-player game", or just the names. |
| "Alternating innings" | `NewMatch.razor:432`, `:67` | "Alternating frames". The README's unit is the frame; "inning" in 99 is the same thing, so this is minor. |
| "Race to N" counting *rounds* | `NewMatch.razor:222-224` | A race counts games. Using it for 18-frame rounds will confuse anyone who plays. |
| "Push" | `NewMatch.razor:230` | "Tie". "Push" is fine in an action room. |

---

## 3. Ranked list

### Solo

**Must change**
1. Efren: reject scratch + balls in the model (`Game.CompleteCurrentFrame`, `EditCompletedFrame`). In
   the UI, while an Efren entry has scratch on, lock the balls and offer "Not a scratch". Verified
   mis-record through Undo and through edit (1.2 #2).
2. Debounce commits (~800 ms after a save) for both Finish and the Efren Scratch. Verified: two
   frames at 0 from one bounced tap (1.2 #1).
3. Progress: exclude Efren scratch frames from "stopped on", or bucket them as "Break" (1.6 #1).

**Would make it pleasant**
4. Add run-out rate (frames with all nine) to Progress. Replace "most often stopped on" with the
   per-ball conditional rate (1.6).
5. Efren scratch toast: "Frame N: scratch, 0 · Undo" with real Undo, not Edit (1.2 #4).
6. Break step: balls tapped under a lit break bar are break balls. The bonus is derived and the
   double entry goes away. Model change (1.3).

**Nice later**
7. End reason (miss / foul / ran out) per frame, and a foul prompt so foul-shot balls aren't
   counted (1.5).
8. Break stats from #6: balls per break, 9 on the break, balls run after the break.

### Match play

**Must change**
1. Concurrent screen onto `FrameRack` + `FrameEntry`: ball sets, scratch flag, the break-ball guard,
   debounce (2.4).
2. Undo of the last inning in concurrent play, which needs `RewindInningAsync` (2.4).
3. Sequential: confirm and fix the ownership block on the opponent's game, and route a finished game
   back to its match (2.5). Or drop sequential (2.1).
4. "Who shoots first?" in place of a break method that changes nothing. Creator-always-first is
   wrong (2.2).

**Would make it pleasant**
5. Hand-off screen with names and both totals; "needs X to tie / Y to win" in frame 9 (2.6).
6. Tie handling that isn't "whoever shot first wins" (2.3, owner question).
7. Terminology fixes (2.7).

**Nice later**
8. Points on the wire as a handicap field (2.1).
9. "Two of three" alternating games, if anyone asks, in place of race/best-of rounds.

---

## 4. Questions only the owner can answer

1. **A tie in a head-to-head 99 game: one more frame each until someone's ahead, a draw, or keep the
   current tie-break?** The current chain is 11-frames, then whoever finished first, which in
   alternating play is always the player who shot first.
2. **Does anyone actually play "race to N rounds" of 99 (two full nine-frame games per round)?**
   If not, sequential matches can become "N alternating-frame games" and the ownership/hand-off
   problems in 2.5 go away with them.
3. **May the frame record which balls fell on the break (and why the inning ended)?** That's a Model
   change. It fixes the break-ball double entry and gives "balls run after the break" and honest
   "stopped on" figures.
