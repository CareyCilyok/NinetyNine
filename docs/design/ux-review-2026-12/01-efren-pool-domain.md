# UX review 2026-12 — 01: Pool-domain review of the 99 scoring flow

Reviewer: Efren (pool-domain SME). Scope: recording a solo game of 99 for practice, at the table, on a phone or a laptop beside the table. Review only; nothing under `src/` or `tests/` was changed.

Sources: `Play.razor`, `TurnCalloutCard.razor`, `ScoreCardGrid.razor`, `FrameCell.razor`, `FrameRack.razor`, `BallPicker.razor`, `PoolBall.razor`, `Frame.cs`, `Game.cs`, `GameService.cs`, `StatisticsService.cs`, `PlayerStats.cs`, `App.razor`, `README.md`, `About.razor`, `docs/Play99_Rules_and_Scoresheets.pdf`, the screenshots in `screenshots/current/`, and one new full-height phone capture of the live app, `screenshots/review/efren/phone-scoring-full.png` (390 wide, taken against the running Development build).

Where something is inferred rather than verified, the text says so.

---

## 0. Before anything else: which rulebook is canonical?

The app does not score the game the way the PDF in the repo does. It scores the house rules in `README.md`. Those are a deliberate rewrite of the PDF, and the two disagree in five places that change the score. The team's memory note says the app's scoring "is the official P&B rule". It isn't. The PDF *is* the Pool & Billiard Magazine sheet, and it says something different.

| Topic | PDF (P&B "Play 99", p.1) | README house rules / app |
|---|---|---|
| Break bonus | "awarded 2 'Break Bonus' points" | 1 point (`README.md:47-49`, `Frame.cs:17-20`, `About.razor`) |
| Ball count | "A maximum of 9 'Ball Count' points", one per ball | max 10; "The 9-ball has a value of 2" (`README.md:57-60`, `Frame.cs:22-27`) |
| 9 on a legal break | "counted as 9 'Ball Count' points" (full credit for the rack) | 2 points, play on (`README.md:43-44, 62-65`) |
| 9 on a scratch break | "only counted as one point" | 2 points (`README.md:43-44`) |
| 9 pocketed early (combo/carom) | inning ends: "complete the inning by legally scoring the nine ball… at any point" | "does not end the frame… continues" (`README.md:62-65`) |
| Racking | inning ball rotates: rack N has ball N on the spot; rack 9 has the 9 on the spot and the 1 in the middle | "1-ball on the foot spot, the 9-ball in the center" every frame (`README.md:27-30`) |

Both systems max out at 11 per frame and 99 per game, so the invariants hold either way. They give different numbers on ordinary frames, though. I computed both for typical frames:

```
scenario                                         PDF  App  diff
Dry break, miss on 1st shot                        0    0  +0
1 on break, miss next                              3    2  -1
2 on break, run 3, miss                            7    6  -1
1 on break, run out                               11   11  +0
Dry break, run out                                 9   10  +1
Scratch break w/ 2, run 3, miss                    5    5  +0
9 on legal break (+1 other)                       11    4  -7
Scratch break, 9 drops, then miss                  1    2  +1
```

They also pay for different things. The PDF pays an extra point for a good break. The house rules pay an extra point for getting the 9. For a practising player that changes what the score rewards. And if the owner ever wants to compare against P&B-published 99 scores, the numbers won't line up.

**Owner question Q1:** Are the README house rules canonical, or should the app follow the PDF? I've assumed the README for the rest of this review because the code, About page and README all agree on it. Whichever answer, the "official P&B rule" claim in `memory/scoring_rule.md` should be corrected. Rules text in the app should say "house rules, adapted from P&B Play 99" if they stay as they are.

**Owner question Q2 (racking):** The callout shows the frame-number ball next to the 9 (`TurnCalloutCard.razor:58-64`). That is the PDF's rotating inning-ball rack. The README racks the 1 on the spot every frame. So today the UI quietly shows a racking cue from a rule the owner doesn't use, and it hides that cue on phones (`TurnCalloutCard.razor.css:189-190`). Pick one. If rotation is the rule, say it in words ("Rack 3: 3 on the spot, 9 in the middle"; frame 9: "9 on the spot, 1 in the middle") and show it on the phone, because you need it right when you're racking. If the 1 always goes on the spot, drop the cue.

---

## 1. A real practice session, step by step

Timings are my estimates from playing this game, not measurements. A rack of 99 solo runs about 1.5–4 minutes, so a full game takes 20–35 minutes.

| Step | What the player knows | What they want to record | Device touch? |
|---|---|---|---|
| Rack (30–45 s) | Frame number (if they remember it). Under PDF racking, which ball goes on the spot. | Nothing | Maybe a glance: "which rack am I on?" This is the most common question at the table. |
| Break | Balls made on the break, whether the cue ball scratched, whether the 9 went | Break balls, scratch | **Natural pause #1.** With standard ball in hand they walk around to place the cue ball anyway. Under Efren they're reading the leave. |
| Run (0–9 shots) | Each ball as it drops | Nothing. Nobody touches a phone mid-run. | No |
| Inning ends: miss, foul, or rack cleared | Exactly which ball they failed on, and what is still on the table | Outcome | **Natural pause #2.** This is the one touch that has to happen. The balls left on the table are the record, so they look at the table, then at the device. |
| Re-rack | Running total. "Am I on pace?" | Nothing | Glance at the total |

What that adds up to:
- **One touch per rack is the target, and one optional touch after the break.** The device spends 90%+ of the time on the rail, in a pocket, or on a laptop three steps away. Each touch should take about 5 seconds, no longer than a pencil mark on the paper sheet.
- **The phone will have gone to sleep between touches.** `App.razor:35-47` says so: "The trigger in practice is… the phone locking… a player comes back after a rack, well past the stock DisconnectedCircuitRetentionPeriod." So in practice, most racks open with a reconnect spinner or a reload. That is friction on every frame, and any taps already made in a half-entered frame are lost (`Play.razor:153-156`).
- **Chalk, one hand, a cue in the other.** Large, fixed targets low on the screen. Nothing that needs precision or two hands.
- **Dim room, bright table.** Your eyes are adjusted to the slate, and you identify balls by colour first, number second.
- **Laptop three steps away.** You have to read it from standing distance and hit it with one finger or one key without sitting down.

---

## 2. What the app does today, judged against that

### What already works (keep it)
- **Fixed 3x3 rack on the phone** (`FrameRack.razor:19-28, 69-103`). Ball 1 is always top-left and the 9 is always bottom-right, so muscle memory works. This is the right input surface.
- **"x2" badge on the 9** (`FrameRack.razor:83-89`), so the house rule is visible where you enter it.
- **Pending points on the commit button** ("Finish frame 1 · no score", `TurnCalloutCard.razor:85-93, 126-127`). A zero frame is allowed, which is correct: a dry break followed by a miss is a real zero (`Play.razor:96-99`).
- **Double-tap guard** on commit (`Play.razor:162-165`).
- **Completed frames persist server-side immediately**, so a dead phone loses at most the current frame.
- **Break & run as a one-tap perfect frame** (`Play.razor:304-309`).

### Wrong, from a player's view

**W1. "Scratch break" ends the frame. A scratch on the break does not.**
README (`README.md:39-42`) and the PDF both say: "Scratching on the break does NOT end the player's frame." The button calls `HandleFinishFrame()` straight away (`Play.razor:322-329`). On the phone it is the first big control on the screen, above the rack (`06-phone-scoring.png`). It is labelled with the thing that *just happened*, so a player who scratches on the break will tap it right then, as the PDF/README order of play suggests. That commits the frame with only the break balls and throws away the rest of the inning. The only way back is Undo, which wipes the frame (see W4). The visible label gives no hint that it advances the frame; only the aria-label says "and advance" (`TurnCalloutCard.razor:77-83`).
- Fix: make scratch-on-break a *state of the break*, a toggle next to "Pocketed on the break" that blocks the bonus. Don't make it a commit action.
- Efren complication (**Q3**): under "no ball in hand after the break", a scratch on the break leaves no cue-ball position to play from. `memory/efren_mode.md` says the owner settled this as "frame ends at 0/0/0". The code now keeps the break balls and ends the frame (`Play.razor:314-329`, changed in 4918318). Those disagree. Which is the rule? Either way, ending the frame is only right *in Efren mode*. In standard mode the player takes ball in hand and keeps shooting.

**W2. The break bonus can be recorded with no ball made on the break.**
"Pocketed on the break" is an independent toggle (`FrameRack.razor:48-66`). The model accepts `BreakBonus=1, BallCount=0` (`Frame.cs:54-65`). That is an impossible frame, because a ball made on the break is in the ball count by definition. It happens whenever someone ticks the break bar and forgets to tap the ball. The bonus should be *derived* (at least one ball on the break and no scratch), not entered separately. See section 3.

**W3. The commit button is at the top of the phone screen.**
"Finish frame" sits above the rack (`06-phone-scoring.png`). The flow runs top to bottom as commit → break → balls → actions, which is backwards from how a frame unfolds and from how a one-handed thumb reaches. The adjacent "Scratch break" button, which also commits, is the easiest thing to fat-finger into. Commit belongs at the bottom, after the inputs, in the thumb zone, away from any other committing control. (The UI reviewer owns the layout detail; the order-of-play point is mine.)

**W4. Correcting a mistake is destructive and only reaches one frame back.**
Undo only targets `CurrentFrameNumber - 1` (`Play.razor:264-265, 378`), and `ResetFrameAsync` *wipes* the frame (`GameService.cs:87`, `Frame.cs:87-96`). If you discover in frame 6 that frame 3 is wrong, you have to destroy frames 5, 4 and 3 and re-enter all three from memory. On paper you cross out one box. The app has to be at least as forgiving as a pencil: edit any completed frame in place, with its old values pre-filled.

**W5. Frame 9 is irreversible.**
Committing frame 9 completes the game (`Game.cs:203-207`). `ResetFrameAsync` refuses a game that isn't in progress (`GameService.cs:77-79`), and Details is read-only. The last tap of a 30-minute session, when you're tired and the room is closing, is the one with no undo. Add a review step: after frame 9, show the full sheet with "Confirm game" and per-frame edit. Or allow edits to a completed game for a grace period. **Q4:** should a completed practice game stay editable?

**W6. You can't see the running total on the phone without scrolling.**
At 390x844 the Total/Avg strip is below the fold, and the frame strip shows 6 of 9 chips (`phone-scoring-full.png`; `ScoreCardGrid.razor:149-225`). "What am I on?" is the second most common question at the table, after "which rack is this". On the paper sheet the running total is in every box. On the phone it should be in the header, large.

**W7. The ball identity you tap is thrown away.**
The UI makes you tap *which* balls went in, then `Play.razor:345` collapses the set to an integer, and `Frame` stores only `BallCount` (`Frame.cs:27`). You do the work of identifying balls and the app keeps none of it. That rules out every useful stat in section 4. Worse, `BallCount` can't even tell you whether the 9 went: a 7 could be seven balls, or six balls plus the 9.

### Awkward

**A1. Desktop/laptop layout is the worst surface for a laptop beside the table.** The active cell walks across nine 85px columns. Labels are 9px (`FrameCell.razor.css:136`). The ball picker is a popover with 44px balls (`BallPicker.razor:81`). `FrameRack.razor:19-24` already calls this out ("muscle memory is structurally impossible"), but the fix was only applied below 768px. From three steps away you can't read it or hit it. The rack layout plus a big total should be the scoring surface at every width, with the 9-column sheet shown beside it as the read-out. Add keyboard input for the laptop: `1`–`9` toggles balls, `B` marks a break ball, `Enter` finishes, `Backspace`/`U` edits the last frame. A chalky knuckle on a key beats a trackpad.

**A2. Taps go over the network, one by one.** Every ball toggle is a Blazor Server round trip. In a pool hall with bad wifi the screen lags behind the finger, and an impatient second tap *un*-selects the ball. That's an inference from the architecture, not something I saw. Worth testing on throttled network.

**A3. Fouls mid-inning aren't represented.** House rule: balls made on a foul shot don't count, and the frame ends (`README.md:67-69`). The obvious way to record ("tap what's gone from the table") then over-counts, because the foul ball is gone but doesn't score. With no foul outcome, the UI can't prompt for it.

**A4. A 9 on the break, or a 9 early, has no affordance.** Under the house rules it's simple: tap the 9 and keep going. But nothing tells a player who knows the PDF that it isn't full credit. If Q1 lands on the PDF, this becomes a real rule the UI has to implement (9 on a legal break = full rack).

**A5. There's no pause or abandon.** `GameState.Paused` exists (`Game.cs:4-10`) but nothing sets it. A practice game cut short (phone call, closing time, the table wanted for league) sits "In progress" forever. Stats ignore it (`StatisticsService.cs:29`) but still count it in `GamesPlayed`. **Q5:** does an abandoned practice game's per-frame data count toward averages? I'd say the frames count toward per-frame stats and the game doesn't count toward game stats.

**A6. Starting a practice game takes too much setup.** The start page leads with a 1–4 player form, then venue, table size and table number (`02-phone-play.png`, `21-desktop-play.png`). Venue starts at "– Select venue –". Solo practice at your usual room is the owner's main case. It needs a single "Practice again: [last venue] · [last table size] · [Efren on/off]" button.

### Terminology

| On screen | Problem | Suggestion |
|---|---|---|
| "Scratch break" (a button that commits) | Correct term, wrong behaviour (W1) | A toggle: "Scratched on the break" |
| "Ball" column (`FrameCell.razor:99`), "Ball" stat (`ScoreCardGrid.razor:134`) | Shows *points* (the 9 counts 2), not balls. "Ball 10" reads as ten balls. | "Ball Count" in full where there's room (the house rulebook's own term), or "Pts" |
| "Your turn" / "Efren · your turn" (`Play.razor:103`) | In solo practice it's always your turn. Wasted space where the racking cue should go. | "Rack 3 of 9", plus the racking line from Q2, plus "Efren" as a tag |
| "Frame" | The house README says "frame", so it's the owner's word. American pool rooms say "rack" or "inning", and the PDF says "Inning (Rack)". | Owner's call (**Q6**). Low priority. |
| "Pocketed on the break" | Good | Keep |
| "Break & run" | Correct (break bonus plus all nine) | Keep. Add "Ran out" for a run-out after a dry break or a scratch break (scores 10 under house rules) |

### Paper vs app

Things the paper sheet does that the app doesn't:
- Shows all nine boxes with running totals at a glance on the device you're holding.
- Lets you fix any box at any time, including after the game.
- Takes a margin note ("missed 6, overcut to side"). `Frame.Notes` exists but `Play.razor:348` always passes `notes: null`.

Things the app does that paper doesn't:
- Live arithmetic including the 9-counts-2 rule.
- Pending-points preview.
- Perfect-frame and perfect-game detection.
- Persistence and history.

It should keep those and stop losing to paper on the first three.

---

## 3. Input model: tapping balls vs entering a count

Keep ball identity. But stop making the player tap every ball. The rules of 99 let you infer most of them.

The key fact: after the break you must hit the lowest ball first (`README.md:15-19`, PDF p.1). So **at the moment an inning ends on ball N, every ball lower than N is already off the table and counted.** Balls *higher* than N may also be gone (made on the break, slop, combos), but those are the exceptions.

Proposed entry, in the order a frame actually unfolds, in one touch at the end of the inning:

1. **Break row:** tap the balls made on the break (often 0–2 taps), plus an optional "Scratched" toggle. The break bonus is derived from this, so W2 can't happen.
2. **How it ended:** pick one.
   - "Missed on ⓝ": one tap on ball N. Pre-fills 1..N-1 as made.
   - "Fouled on ⓝ": same pre-fill. The UI notes that a ball made on the foul shot doesn't count.
   - "Ran out": fills every remaining ball.
3. **Exceptions:** tap any ball higher than N that also went in (slop, combo, an early 9). The existing 3x3 rack is exactly the right surface for this.
4. **Finish.**

Tap counts for typical frames:

| Frame | Today | Proposed |
|---|---|---|
| 1 on break (the 7), ran 1-2-3, missed the 4 | break bar + 4 balls + Finish = 6 | 7 + "missed 4" + Finish = 3 |
| Dry break, missed the 1 | Finish = 1 | "missed 1" + Finish = 2 (records *which* ball) |
| Break and run | Break & run + Finish = 2 | 2 |
| 2 on break, ran out | break bar + 9 balls + Finish = 11 (or Break & run + Finish = 2) | 2 break balls + "Ran out" + Finish = 4, and keeps which balls broke |

When a plain count is better: almost never in 99. A count gives you the score and nothing else, and the "missed on N" tap costs about the same as typing a number. The one exception is back-filling a game from a paper sheet after the fact, where only the numbers exist. Offer a "quick entry: Break Bonus / Ball Count" mode for that, on the edit screen only.

**Optional two-touch mode.** Enter the break row right after the break (natural pause #1) and the rest at the end of the inning. This only works if the half-entered frame survives the phone locking. Today it doesn't (`Play.razor:153-156`, `App.razor:35-47`), so the in-progress frame would need to persist server-side or in local storage first. I'd make one touch the default and two touches an option.

**Screen sleep.** A Screen Wake Lock ("keep screen on during a game") helps when the phone is on the rail or a laptop is beside the table. It's actively bad in a pocket, where a lit screen takes pocket taps. So make it a toggle. The real fix for pocket users is that the frame state survives the reconnect and the page comes back in under a second.

---

## 4. What a practising player wants back from the data

What exists today: average game, best game, perfect games, perfect frames, games played (`PlayerStats.cs:6-14`), with an Efren filter.

| Stat | Why it matters for improvement | Captured today? | Needs |
|---|---|---|---|
| Average per frame, per game, and trend over sessions | The headline. Is the work paying off? | Partly (average game only, no trend) | Nothing new. Query and chart only. |
| Break success % (at least one ball on the break) | The break feeds every frame | Stored (`BreakBonus`) but conflated with scratches | Scratch flag |
| Balls per break | Break quality, not just yes/no | No | Break-ball set |
| Scratch-on-break % | Cue-ball control on the break. A different fix from dry breaks | **No.** A scratch break is stored identically to a dry break (`BreakBonus=0`) | Scratch flag |
| Balls run after the break | Pure run-out ability, separated from break luck | No | Break-ball set |
| Miss ball distribution ("I die on the 4 and the 7") | The single most actionable drill signal | No | End ball (derivable from a persisted ball set: lowest ball left) |
| 9-ball conversion | Closing out | **Not even derivable** (W7) | Ball set |
| Run-outs % | Bottom-line consistency | Yes (`BallCount==10`) | — |
| Frame-number fade (frames 7–9 vs 1–3) | Stamina and focus late in a set | Yes | — |
| Fouls per game | Discipline. Scratching on position shots | No | End reason |
| Pace (time per rack) | Rushing correlates with misses | Yes (`Frame.CompletedAt`) | — |
| Table size split | 7-ft vs 9-ft numbers aren't comparable | Yes (`Game.TableSize`) | — |

**Recommendation:** persist three additive fields per frame: the pocketed-ball set, the break-ball set (or a per-ball "on break" flag), and an end reason (miss / foul / ran out / scratch-break). The proposed input model in section 3 collects all three at no extra tap cost over today. The `Turn.TurnEndReason` concept already in the model was built for exactly this. Whether it lives on `Frame` (additive, nullable, cheap) or 99 moves onto `Rack`/`Turn` is an engineering call. Either way this is a **Model change that triggers the CLAUDE.md impact review** (schema, exporter, snapshots, BSON map, stats, UI, tests), and the owner has to approve it (**Q7**). Old games keep working; they just lack the new stats.

Is the extra input worth it at the table? With the "missed on N" model it costs nothing. You're replacing taps you already make. The only genuinely new input is the scratch toggle, and you only touch that on frames where you scratched.

---

## 5. Ranked

### Must change before he'd trust it for real practice
1. **Settle the rulebook (Q1, Q2, Q3).** The app, README and PDF disagree on scoring and racking. The Efren scratch rule disagrees between the memory note and the code.
2. **Fix "Scratch break" (W1).** Make it a break-state toggle, not a commit. In standard rules a scratch on the break doesn't end the frame.
3. **Non-destructive edit of any frame, including frame 9 / a completed game (W4, W5).** Today one fat-finger at the wrong moment is permanent, or costs re-entering three frames from memory.
4. **Derive the break bonus; block the impossible state (W2).**
5. **A half-entered frame survives a screen lock / reconnect.** Otherwise the "reconnecting" modal after every rack eats taps.
6. **Running total and rack number visible without scrolling on the phone (W6). Commit at the bottom, away from other actions (W3).**

### Would make it pleasant
7. "Missed on N / Fouled on N / Ran out" entry with exceptions (section 3). 3 taps for a typical frame instead of 6.
8. Persist the ball set, break balls and end reason (Q7). That unlocks the stats in section 4: break %, balls per break, scratch %, miss-ball distribution, 9 conversion.
9. The rack scoring surface at every width, plus keyboard shortcuts for a laptop beside the table (A1).
10. One-tap "Practice again" start with the last venue, table size and Efren setting (A6).
11. Optional keep-screen-awake toggle.
12. Terminology: "Ball Count" or "Pts", not "Ball". Racking line instead of "Your turn".

### Nice later
13. Quick per-frame note (voice dictation is fine). `Frame.Notes` already exists.
14. Pause / abandon with partial-frame stats (Q5).
15. Session view: several games in one evening, with trend and pace ("on pace for 74").
16. Count-only back-fill mode for importing old paper sheets.
17. Two-touch mode (break row right after the break), once item 5 is done.

---

## Owner questions

- **Q1.** README house rules or the PDF (P&B) rules? They differ on break bonus (1 vs 2), the 9's value, a 9 on the break (2 vs full rack), a 9 on a scratch break (2 vs 1), and whether an early 9 ends the frame.
- **Q2.** Racking: 1 on the spot every rack (README), or rotating inning ball (PDF)? The callout currently shows the PDF cue on desktop only.
- **Q3.** Efren + scratch on the break: 0/0/0 (memory note) or keep the break balls (current code)? Does the frame end, or does the player get ball in hand in the kitchen?
- **Q4.** Should a completed practice game stay editable, and for how long?
- **Q5.** Do frames from an abandoned game count toward per-frame stats?
- **Q6.** "Frame" vs "Rack" in the UI.
- **Q7.** Approve persisting the ball set, break balls and end reason per frame (a Model change; impact review required)?
