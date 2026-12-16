# One model for every game, drill and exam

2026-12-15. Design only; nothing is built. This replaces the storage recommendation in
[05-model-fit.md](05-model-fit.md), which assumed that real scoring for other games was not coming.
It is. Rules referred to here come from [04-game-rules-matrix.md](04-game-rules-matrix.md).

Owner decisions this rests on (2026-12-15):

- The app serves every player, so **all table sizes work for every game, drill and exam**.
- 99 is played in strict rotation.
- Real scoring is coming for all pocket billiards games, including One Pocket, American Rotation and
  9-Ball Banks.

## 1. The design in brief

1. **`PlaySession`** is the container for everything that is not a 99 game: a match, a ghost race, a
   drill or an exam. It holds the seats, the table, the options and one or more parts.
2. **`Rack` and `Turn` become the scoring base** for every game and every drill played by the rack.
3. **A turn holds an ordered list of `TableEvent`s**: what fell, who it counts for, what was spotted,
   what was fouled. Scores are worked out from events, not typed in.
4. **Each game is a `RuleSet`**, and one engine replays events against it. Screens ask the engine
   what is on the table and whose shot it is.
5. **Shot drills with no rack** store `Attempt`s on the session part.
6. **99 stays where it is** in `Game` and `Frame`, and is read as racks through `RackProjection`.

![General model](diagrams/general-model.svg)

Source: [diagrams/general-model.mmd](diagrams/general-model.mmd).

## 2. Why the current `Rack` and `Turn` are not enough

`Turn` has one `Points` number credited to the seat that shot, and a list of ball numbers. That
mis-scores three of the games asked for:

| Game | What happens | Why a turn total fails |
| --- | --- | --- |
| One Pocket | A ball in your opponent's pocket counts for them | Points go to a seat that did not shoot |
| One Pocket, banks | A foul spots a ball back, or leaves you owing one | Nothing records spotted or owed balls |
| American Rotation | Balls from a foul go to the other player; balls from a missed call go to whoever shoots next | Credit is decided after the ball falls |

Other gaps: one break per rack (re-breaks are real in 8-ball and straight pool), one target for both
players, no push-out or pass, and no reason for losing a rack.

**Nothing writes racks today**, so these types can change without a migration. That stops being true
when the first game ships, which is why the model has to hold all the games before the first screen
is built.

## 3. Events

An event is recorded only if it changes the score or what may happen next. This is not a shot log: a
miss is the turn ending, and needs no event.

| Event | Used by | Notes |
| --- | --- | --- |
| `BallScored` | All | Ball number, or a count where balls are interchangeable. Credited seat. Points come from the rule set. |
| `BallSpotted` | One Pocket, banks, straight pool, early 9 or 10 | Back on the table, with the reason |
| `Foul` | All | Type: standard, scratch, breaking, ball off the table |
| `SafetyCalled` | 8-ball, straight pool, American Rotation | Only where calling one changes the result |
| `PushOut`, `Passed` | 9-ball, 10-ball, American Rotation, 61 | Explains why the same seat shoots again |
| `BreakResult` | All with a break | Legal, illegal, re-break chosen, balls down |
| `GroupTaken` | 8-ball | Solids or stripes |
| `PocketChosen` | One Pocket | Which corner belongs to whom |
| `Reracked` | Straight pool; stalemates in One Pocket and banks | Keeps one run in one turn |
| `Conceded` | All | Rack or match, by option |

Consequences:

- **Derived, never stored:** running score, owed balls, fouls in a row, balls on the table, ball in
  hand, next seat. Storing them would allow two answers. A finished rack or part also stores its
  result, so lists and statistics need not replay it; the engine can always rebuild it.
- **Undo removes the last event; editing replaces one and replays.** If an edit makes a later event
  impossible, the engine names that event and refuses. It does not guess.
- **Straight pool is one `Rack` per game** with `Reracked` events, so a 40-ball run is one turn.
  American Rotation is one `Rack` per rack, because the break changes hands each time.
- **Optional facts for statistics** (kick, bank, a safety that was not called) can be added later as
  event detail. They never affect the score and are never required.

## 4. Rule sets

A `RuleSet` describes a game by answering fixed questions: which balls are racked, what each is worth,
what a score is, the target and whether it applies to the rack or the session, the break, fouls,
spotting and calling. Parts that differ in behavior, such as credit in American Rotation, are small C#
classes with tests. I would not build a rules language.

| Game | Balls | Score | Target, by default | Default rules |
| --- | --- | --- | --- | --- |
| 8-ball | 15 | Racks | Race, per seat | WPA |
| 9-ball | 9 | Racks | Race, per seat | WPA |
| 10-ball | 10 | Racks | Race, per seat | WPA |
| One Pocket | 15 | Balls in your pocket, then racks | 8 a rack, per seat (9-7 and so on) | OnePocket.org |
| 9-Ball Banks | 9 | Banked balls, then racks | 5 a rack | WPA |
| Full-rack banks | 15 | Banked balls, then racks | 8 a rack | WPA |
| American Rotation | 15 | 1 point for 1 to 10, 2 for 11 to 15 | Points across racks, per seat | Inventor's rules, with the 2014 change |
| Straight pool | 15, then 14 | Balls, less foul penalties | Points, per seat | WPA |
| Rotation (61) | 15 | Ball number | 61 a rack | BCA, from a secondary source |
| 99, Efren 99 | 9 | Owner's rules | None: nine frames | Owner |

**Options per session**, with the rule set supplying the defaults: alternate or winner breaks, call
shot or not, 8 on the break, 9 on the break, where ball in hand applies, three-foul rule, how far a
player may go negative, and whether a rack may be conceded. The options used are stored with the
session, so changing a default never rewrites an old result.

**Enum changes.** Append `AmericanRotation` and `NineBallBanks` to `GameDiscipline`. Keep `Rotation`
as the game to 61 and show it as "Rotation (61)". `BankPool` becomes full-rack banks. Banks is one
rule class with two settings, but two entries, because scores to 5 and to 8 do not belong in one
statistic.

**Corrections to make in the same change**, from 04: the 99 "target" of 99 is a maximum; a third foul
in straight pool costs 16 in total, not 15; `Rack` allows only one break; several comments are out of
date. `CLAUDE.md` should say enum members must never be *renamed*, since they are stored by name.

## 5. Seats

- A seat is an account, a guest name or the ghost. A solo game has one seat, or two with the ghost.
- **The ghost wins every rack you do not run.** So a ghost race is an ordinary 9-ball session and
  needs no separate scoring. Ghost sessions never count toward ratings or head-to-head records.
- Targets and starting scores are per seat, which covers race handicaps and One Pocket spots.
- Teams share a score through `Seat.Team`. `Turn.PlayerId` says who shot.
- Every service call takes the caller's player id, and the caller must hold a seat.

## 6. Tables

**Rule: no activity is ever blocked by table size.** Size affects what may be compared, not what may
be played.

| Today | Change |
| --- | --- |
| Only `Game` stores a size | `PlaySession.Table` stores it for every other activity |
| 6, 7, 8, 9 and 10 ft | Add Pro 8 (oversized 8), 12 ft, and Other with a short description |
| Pocket size not recorded | Optional: tight, standard or loose. Never required |
| Size labels written out in six places | One shared label and one shared picker |
| Picker order follows the enum | An explicit order. Enum values are whole feet, so Pro 8 cannot sort between 8 and 9 |

**Comparison rules**

- Trends, personal bests, averages and drill levels are shown **per size**, starting with the size the
  player used last. "All sizes" is available for counts, such as racks played.
- Head-to-head results count across sizes, since both players were on the same table.
- Nothing is multiplied by a difficulty factor. Billiard University publishes one and says itself not
  to take its numbers literally.
- A size of Unknown is kept and shown as its own group, never merged.

**Drill layouts.** Positions are stored in diamonds, which scale to any 2:1 table. A drill that uses a
fixed-size target, such as a letter-size sheet, says so, because it gets easier on a smaller table.
Where an exam's publisher limits a level to 9 ft tables, the app says the result would not be official
and still records it.

## 7. Drills and exams

| Kind | Stored as | Examples |
| --- | --- | --- |
| Rack drill | `Rack`s on a session part | Ghost, runout ladder, Fargo practice game, Equal Offense, straight-pool runs, 10-ball by balls |
| Shot drill | `Attempt`s on a session part | Adaptive cut, stop, follow, draw and stun; wagon wheel; draw matrix |
| Exam | One session with several parts | Exam I as one sitting |

- Ladders are a rule for the next level, applied to racks or to attempts.
- **Quick entry** is allowed for solo rack drills: "7 balls" is stored as one event with a count and no
  ball numbers. It is marked as a count, so statistics never claim to know which balls fell.
- Drill definitions, versions and scoring rules work as described in 05, section 4.
- Drill results are private to the player at first. Matches are visible as 99 matches are today.

## 8. Screens

| Screen | Covers | New? |
| --- | --- | --- |
| 99 frame card | 99, Efren 99 | Shipped, unchanged |
| Race | 8-ball, 9-ball, 10-ball, the ghost, runout ladder | New |
| Count | One Pocket, both banks games, straight pool, American Rotation, 61 | New |
| Attempts | Every shot drill, with ladders and grids | New |
| Quick count | Solo rack drills scored by a number | A mode of Count |

All four share the page layout, commit bar, undo, feedback button and restore after a dropped
connection. Race and Count share one ball tray, which is new: the present `FrameRack` has 99's nine
balls and point labels built in. Leave `FrameRack` alone until the tray has proved itself.

**Taps at the table** are the main risk. Aim: a run-out is one tap, a miss is one tap, and a One
Pocket inning with one ball is two. Anything a rule set does not need is not shown.

## 9. How it lives beside 99

- 99 games, matches, statistics and ratings are not migrated and keep working as they do.
- `RackProjection` is corrected: it drops ball sets and break scratches, and marks every finished
  frame as cleared. Then 99 can appear in statistics that read racks.
- **Ghost racks won in 99**: a standard frame with all 10 ball points is a run-out with ball in hand.
  That works for existing games.
- History and the resume list read two sources, `games` and `play_sessions`. This is the main cost of
  leaving 99 in place. It is cheaper and safer than rewriting live data.
- Ratings for new games wait. Show wins, losses and run-out rates first, split by size, and decide on
  a rating when there are results to test it with.

## 10. How we know the model is right

Before any screen is built, the engine has to score written-out games for every row in section 4,
checked by someone who plays them. These cases have to pass:

- One Pocket at 9-7: a foul at zero leaves a ball owed, the next ball repays it, and a ball in the
  opponent's pocket wins the rack for the opponent.
- 9-Ball Banks: an unbanked ball is spotted and does not count.
- American Rotation: balls from a missed call are credited after the incoming player decides.
- Straight pool: a run across two re-racks is one run, and a third foul costs 16.
- 8-ball: an early 8 loses; an illegal break is broken again by the other player.
- 9-ball: a push-out handed back, then a win on a combination.
- 10-ball: an early 10 is spotted.
- 99: the projection matches today's totals for every stored shape of frame.
- For every game: undoing back to empty and replaying gives the same score.

## 11. Not verified

- American Rotation's own site is gone. Its rules come from the inventor's patent application and his
  2014 forum posts. Have someone who plays it check the score sheet.
- 61 comes from a secondary account of the BCA rules.
- League rules (APA, BCAPL, VNEA) were not read. The options above should cover most differences, but
  APA's handicap scoring is a different system and is not planned.
- Snooker and three-cushion stay declared and unplayable. They are not pocket billiards in this sense
  and were not designed for, although snooker's points to the opponent would fit.
- That the production `racks` collection is empty follows from no code writing to it. Check it before
  changing the type.
