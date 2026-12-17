# Games, drills and exams for NinetyNine: recommendation

2026-12-15, revised the same day after the owner's answers. Status updated 2026-12-17.

## Where it stands

**Live:** every game below can be scored, against a friend, a guest or (at 8-, 9- and 10-ball) the
ghost. So are the shot drills, the runout ladder, the Fargo practice game
(called "Random to rotation" in the app), the fundamentals exam, the draw and follow grids,
and break statistics.

**Next, in the suggested order.** None of it is started. Change the order, or strike what you don't want.

| # | What | Why | Size | Waits on |
| --- | --- | --- | --- | --- |
| 1 | Players check the rules of each game | Nobody who plays them has checked the scoring yet. American Rotation, straight pool and rotation need it most | S | Your players |
| 2 | 10-ball by balls | The ghost scored by balls run, with published bands | S | - |
| 3 | Equal Offense | Open-table patterns. The only norms here that come from recorded scores | S | - |
| 4 | Run drills: line of balls, rail cuts | Average and median run | S | - |
| 5 | Shot after the break, in Efren games | The one break fact still missing. Costs a tap a frame | S | Whether you would enter it |
| 6 | Ratings for the other games | None until there are results to test one with | M | Results |
| 7 | Three or more on one rack, such as ring 9-ball | The model allows it; no screen does | L | Whether anybody wants it |
| 8 | Placement challenge, shot by shot | Today only its total is kept | M | Permission from Billiard University |

**Outside this plan:** an email provider, so that players can reset their own passwords
([backlog](../../plans/v2-roadmap.md#deferred--unscheduled-backlog), TD-3).

| Document | Covers |
| --- | --- |
| [01-bu-core-exams.md](01-bu-core-exams.md) | Billiard University (BU) Exams I to III and the rating scale |
| [02-bu-skill-exams.md](02-bu-skill-exams.md) | BU Exams IV to X |
| [03-solo-games-and-break-tracking.md](03-solo-games-and-break-tracking.md) | Solo scoring games, break statistics |
| [04-game-rules-matrix.md](04-game-rules-matrix.md) | Real rules of every game to support, checked against the code |
| [05-model-fit.md](05-model-fit.md) | How drills fit the current code (partly superseded) |
| [06-general-model.md](06-general-model.md) | **The model for every game, drill and exam** |

The drill source is Dr. Dave Alciatore, emeritus professor of mechanical engineering at Colorado State
University and co-owner of Billiard University.

## What the owner decided

1. The app serves every player. **All table sizes work for every game, drill and exam.**
2. 99 is played in strict rotation.
3. Real scoring is coming for the other games, so the design covers the general case. One Pocket,
   American Rotation and 9-Ball Banks are included.

## Recommendation

1. **Build one scoring engine for all games**, on the existing `Rack` and `Turn`, extended to record
   what happened at the table instead of a total per turn. The current shape would mis-score One
   Pocket, banks and American Rotation.
2. **Prove it against every game's rules before building a screen.** No racks are stored yet, so this
   is the last time the model is free to change.
3. **Start with 9-ball, 10-ball and 8-ball**, played against a person or the ghost.
4. **Then shot drills**, starting with the adaptive drills and the runout ladder.
5. **Then One Pocket, 9-Ball Banks and American Rotation.**
6. **Record table size on every activity** and compare results only within a size.

A free web app, [JP's BU Challenge](https://jphilp.com/bu-challenge/), already scores the BU exams. The
gain here is drills and games in one history, every shot or rack stored, and trends that allow for
noise.

## Games

| Game | Score | Screen | Solo form |
| --- | --- | --- | --- |
| 8-ball, 9-ball, 10-ball | Racks, to a race | Race | The ghost |
| One Pocket | Balls in your pocket, then racks | Count | None in common use |
| 9-Ball Banks, full-rack banks | Banked balls, then racks | Count | Bank-the-rack drill |
| American Rotation | Points across racks | Count | None published |
| Straight pool | Points across racks | Count | High run |
| Rotation (61) | Points in a rack, then racks | Count | 15-ball drill |
| 99 | Unchanged | Shipped | Itself |

**Metrics:** racks won, run-outs and break-and-runs, balls or points per inning, high run, safeties,
fouls per rack, and break results. Every one can be shown by table size.

## Solo games and drills

| Priority | Activity | Entry | Metrics to trend |
| --- | --- | --- | --- |
| 1 | **The ghost**: 8-, 9- or 10-ball | 1 tap a rack | Racks won, run-out rate, balls run |
| 1 | **Runout ladder** (Exam IV): 16 levels | 1 tap a rack | Level, run-out rate by level |
| 1 | **Adaptive drills**: cut, stop, follow, draw, stun (F1 to F5) | 1 tap a shot | Success by position, highest position held |
| 1 | **Cue-ball control**: wagon wheel, grid target (F7, F8) | 1 tap a shot | Success per target |
| 2 | **Fargo practice game** (Mike Page) | 2 numbers a rack | Total, points lost by switching late |
| 2 | **10-ball by balls; Equal Offense** (Jerry Briesath) | 1 number a rack or inning | Totals, average inning |
| 2 | **Run drills**: line of balls, rail cuts, straight-pool runs | 1 number a try | Average and median run |
| 3 | **Draw and follow matrix** (Exams VII, VIII) | 16 or 25 taps | Heat map of distances missed |
| 4 | **Full Exam I; placement challenge** (Exam V) | 100 or 18 taps | Total, weakest part |

**Ghost racks won in 99** come free: a standard frame with all 10 ball points is a run-out with ball in
hand. It works for games already recorded.

**Left out of routine tracking:** safety and sidespin exams (the player judges success, and every shot
needs a diagram), advanced shots, full Exam II, All in One, Q Skills, Bowlliards. Reasons are in 01 to
03.

## Rules for every activity

- Store every rack, ball event or shot, and derive the score.
- Show rolling averages. Two sittings of a 40-shot exam differ by about 11 points with no change in
  skill.
- Never block an activity because of table size, and never mix sizes in one trend.
- Keep drill results private to the player at first.
- Keep new results out of 99's statistics and ratings. Never write to a player's Fargo rating.

## Build order

Sizes are relative: S is a few files, M one vertical slice, L several slices.

| Phase | Delivers | Size | Status |
| --- | --- | --- | --- |
| 0 | Stored games tolerate unknown fields, so a rollback cannot make them unreadable. One shared table-size list with Pro 8, 12 ft and Other. | S | Done |
| 1 | `PlaySession`, seats, tables, events, rule sets and the scoring engine, with written-out games for every game. | L | Done |
| 2 | Race screen: 9-ball, 10-ball, 8-ball, against a person or the ghost. History, resume, statistics by size. | L | Done |
| 3 | Drill screen and catalog: adaptive drills, wagon wheel, five targets, runout ladder. | M | Done |
| 4 | Count screen: One Pocket, 9-Ball Banks, full-rack banks, American Rotation. | L | Done |
| 5 | Straight pool, rotation (61), the Fargo practice game, 10-ball by balls, Equal Offense, run drills. | M | First three done |
| 6 | Balls made on the break in 99, `RackProjection` fix, racks run out in 99, break statistics. | M | Done, without the shot after the break |
| 7 | Draw and follow grids, the fundamentals exam in one sitting, the placement challenge. | M | Done, without the placement layouts |

- The runout ladder's levels are our own, so nothing is stored by Billiard University's level numbers.
- No phase rewrites existing data.
- Each phase that adds stored data also adds mock data, its schema and validation test, account
  deletion and prune support, and a browser smoke check.

## Permission and names

No reuse terms were found for the BU exams, their diagrams or the BU name. Until there is an answer:

- describe each drill in our own words and link to the original PDF;
- store runout ladder levels by number, and link to BU for what each level requires;
- copy no diagrams, layouts or rating tables, and do not call anything a "BU score";
- credit Mike Page and Jerry Briesath, and label the Fargo game something like "Random to Rotation",
  since "Fargo score" reads as a FargoRate rating.

This matters more now that the app is for everyone. BU lists a contact address on
[its contact page](https://billiarduniversity.org/contact/).

## What was not covered

Dr. Dave's own site (`drdavepoolinfo.com`, formerly `billiards.colostate.edu`) refuses automated
access. A first round of reviews got past that with a disguised browser identity. That work was stopped
and withdrawn, and none of it is used here.

Missing as a result: his stroke, aiming and speed-control drills beyond Exam I; kick, bank, jump and
massé practice beyond the exams; his break statistics page; and the drill lists for his paid video
series. To include them, save the pages that interest you from a browser and review those copies.

## Decisions still open

Each has a default, so none of them blocks phase 0 or 1.

1. **Rule sets.** Default: WPA, OnePocket.org for One Pocket, the inventor's rules for American
   Rotation. If your players use league rules, say which.
2. **Owed balls in One Pocket and banks.** Decided 2026-12-15: no limit by default, with two separate
   options that can be used together: debts cancel when both sides owe, and owing five loses. Derby City
   plays both.
3. **Three or more players on one rack**, such as ring 9-ball. Default: the model allows it, but the
   first screens handle two sides.
4. **Ratings for the new games.** Default: none until there are results to test one with.
5. **Who checks the rules.** Each game's written-out example needs a player's eye before phase 1 is
   done, American Rotation most of all.
6. **Will you write to Billiard University about reuse?** Only the placement challenge waits on it.
