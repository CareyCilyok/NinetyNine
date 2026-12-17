# Practice activities: how they fit the model

> **Partly superseded on 2026-12-15 by [06-general-model.md](06-general-model.md).** This review
> assumed real scoring for other games was not coming. It is, so rack-scored activities use `Rack` and
> `Turn`, not a separate practice store. Sections 1, 3 and 9 are replaced. The findings about existing
> code (sections 2, 5 and 7), drill definitions (4) and privacy (6) still stand.

Review of the code at commit `8280e8c`, 2026-12-15. Nothing under `src/` or `tests/` was changed.

"Verified" below means I read the code at the cited line, or ran it. Everything else is marked as
inference or is a proposal. The seven result shapes are taken from the review brief. I have not
checked them against Dr. Dave's material.

## 1. Recommendation

1. **Add a third aggregate, `PracticeSession`, in its own collection `practice_sessions`.** It holds
   typed entries and points at a versioned `DrillDefinition`. Definitions are data in the
   repository. Shapes 1 to 6 go here.
2. **Put break facts (shape 7) on `Frame`**, as nullable fields. They describe a 99 frame and belong
   with it.
3. **Leave `Game`, `Rack`, `Turn`, `Match` and `GameDiscipline` alone** for shapes 1 to 6.
4. **Build the make/miss screen first.** It covers shape 3 and a simple version of shape 2 (rack won
   or lost, race to N), and it does not touch the live scoring screen.
5. **Before any new field goes on `Game` or `Frame`, ship one release that tolerates unknown
   fields.** Today a rollback after such a change would make the affected games unreadable (section 7).

![Proposed practice model](diagrams/practice-model.svg)

Source: [diagrams/practice-model.mmd](diagrams/practice-model.mmd).

### The strongest argument against a third aggregate

`Rack`/`Turn` was built so that new kinds of play would not need another aggregate. It is
persistable, indexed and registered in DI, and nothing uses it yet. A ghost race in 9-ball is a
series of 9-ball racks. If practice racks go into `PracticeSession` and real 9-ball matches later go
into `racks`, "my break-and-run rate at 9-ball" has to read two stores.

I still recommend the third aggregate, for three reasons:

- `Rack` covers two of the six shapes well (1 and 2). Shapes 3, 4 and 5 would store drill attempts
  as turns whose `BallsPocketed` and `EndReason` mean nothing.
- `Rack` has no parent record. `Rack.MatchId` is its only link and both of its indexes start with
  it (`NinetyNineIndexes.cs:369-382`). Solo racks need a session document anyway to hold the
  player, drill, state and result. Once that exists, embedding the racks is simpler than joining.
- The split-store cost is recoverable. A one-way projection from practice racks to `Rack` follows
  the pattern `RackProjection` already sets for `Game`.

**What would change my mind:** if real 8-, 9- or 10-ball scoring is planned for the next release or
two, build the rack scorer on `Rack`/`Turn` first. Shapes 1 and 2 should then store racks there,
with the session holding their ids.

## 2. What each shape needs

| Shape | `Game`/`Frame` | `Rack`/`Turn` | Verdict |
| --- | --- | --- | --- |
| 1. Rack-scored solo | No | Facts fit, total does not | New (`RackEntry`) |
| 2. Race against the ghost | No | Fits, apart from the race itself | New (`RackEntry`, or `AttemptEntry` for won/lost only) |
| 3. N of M | No | Only by misuse | New (`AttemptEntry`, `TallyEntry`) |
| 4. Progressive | No | No field for level | New (`AttemptEntry.Level`) |
| 5. Zone or target | No | No field for zone | New (`AttemptEntry.ZoneKey`) |
| 6. Multi-drill exam | No | No parent record | New (`PracticePart`) |
| 7. Break facts in 99 | Extend `Frame` | Not applicable | Nullable fields on `Frame` |

### Why `Game`/`Frame` is out for shapes 1 to 6

Verified. The limits are invariants, not defaults:

- Nine frames exactly: `Game.cs:116` creates them, `Game.cs:153` and `:203` finish on the ninth,
  and `Game.cs:298` rejects any other count.
- `Frame.ValidateFrame` limits the frame number to 1–9, ball points to 0–10, the total to 11 and
  ball numbers to 1–9 (`Frame.cs:71-83`). A 10- or 15-ball rack cannot be stored.
- The 9 always counts 2 (`FrameEntry.cs:28`).
- There is one entry per frame, so a second inning has nowhere to go.

It would also leak. Statistics, ratings and leaderboards all read the whole `games` collection
(section 5), so a practice `Game` would need a filter in every one of those places.

### Where `Rack`/`Turn` fits and where it stops

**Shape 2 fits well.** One turn per rack: `EndReason` is `RackCleared` for a run-out and `Miss`
otherwise. Seat 1 can stand for the ghost, because `ValidateRack` accepts a `WinningSeat` that never
shot (`Rack.cs:101-136`). The target N and the race state have no home.

**Shape 1 partly fits.** Balls, points, fouls, break and several innings per rack are all there.
What is missing:

- Scores that depend on later racks. `Rack.ScoreForSeat` sums one rack (`Rack.cs:82`), while a
  strike or spare needs the next deliveries. This has to be a fold over the whole session.
- The fixed number of racks, the per-rack cap, and whether the rack starts with a break or with ball
  in hand. `DisciplineRules` has `RacksPerGame` but nothing for the others (`DisciplineRules.cs:110-119`).
- `Rack.Discipline` cannot be null and defaults to `Standard99` (`Rack.cs:48`). A practice rack
  saved without setting it would claim to be 99.

**Shapes 3 to 5 only fit by misuse.** A make could be a turn with `Points = 1`, but side, distance,
level and zone have no field.

**Shape 6 does not fit.** Nothing groups several drills.

### Problems in the existing code to know about

I ran `RackProjection.FromGame` on a frame with three balls and a scratch on the break. The
projected turn had no balls, no foul, and an end reason of `RackCleared`.

- **The projection is no longer lossless.** It leaves `BallsPocketed` empty on the grounds that the
  balls were never recorded (`RackProjection.cs:75-79`). Since 2026-12-12 they are. The scratch is
  dropped too.
- **Every finished 99 frame projects as a cleared rack** (`RackProjection.cs:81-83`), so
  `Turn.RetainedTable` is true for all of them. Any run-out statistic built on racks would report
  100% for 99 players. Fix this before anything reads racks for statistics. Nothing does today.
- The comment in `Rack.cs:26-30` says the type has no class map, repository or collection. It has
  all three.
- `CLAUDE.md` says match-play frames do not store the ball set. `MatchService.RecordInningAsync`
  now does (`MatchService.cs:444`).

## 3. The proposed aggregate

`PracticeSession` is one document per sitting, owned by one player.

| Part | Holds | Notes |
| --- | --- | --- |
| `PracticeSession` | Player, optional venue, table size, drill id and version, state, times, result | `VenueId` is nullable. `Game` requires one, so `/play` creates a "My practice table" (`NewMatch.razor:361-371`). Drills should not repeat that. |
| `PracticePart` | One drill's entries and result | A single drill has one part, an exam has one per drill. This makes exams a list, not a separate type. |
| `PracticeEntry` | What happened at the table | Three kinds, below. |
| `PracticeResult` | Score, maximum, figures by split, optional derived rating | Written at completion. It can be recomputed from the entries. |

The entry kinds:

- **`AttemptEntry`**: made or missed, plus optional split key, level and zone key. Shapes 3, 4, 5,
  and the won/lost version of shape 2.
- **`TallyEntry`**: "7 of 10 from the left", typed in afterwards. It is separate so that we do not
  invent an order for attempts nobody recorded. `BallsPocketed == null` makes the same distinction
  today.
- **`RackEntry`**: break facts and a list of innings, each with balls made and an end reason. It
  can reuse the `TurnEndReason` enum. Shapes 1 and 2.

Implementation points:

- **Scoring is a pure function**: `DrillScorer.Score(definition, entries)` returns a result. The
  screen uses it for the running score and the service uses it at completion, so the two cannot
  disagree. `FrameEntry` plays this role for 99.
- **Embed everything.** A session is at most a few hundred small entries and is always read whole.
  One document keeps each write atomic.
- **Set the BSON discriminators explicitly** (`rack`, `attempt`, `tally`), so that renaming a C#
  class does not break stored data. Set `SetIgnoreExtraElements(true)` from the first release.
- **Guard against stale writes.** Repositories replace the whole document with no version check
  (`GameRepository.cs:75-84`). The append call should carry the entry count the client last saw, put
  it in the update filter, and return a `StaleSession` error on a mismatch.
- **Every service call takes the caller's player id.** `IGameService.RecordFrameAsync` does not; only
  the page checks ownership (`Play.razor:355`). Do not copy that.
- **Indexes**: `playerId + startedAt` descending, and `playerId + drillId + completedAt` descending.

## 4. Drill definitions as data

Adding a drill should be one catalog entry and no new page. A definition needs:

| Field | Purpose |
| --- | --- |
| `id`, `version` | Stable slug and integer. Sessions store both. |
| `name`, `instructions`, `sourceUrl` | Our own wording plus a link to the original. |
| `shape` | `racks`, `attempts`, `progressive`, `zones` or `exam`. Selects the screen. |
| `stop` | Fixed count, race to N, or open-ended. |
| `splits` | Keys, labels and attempts per split, for example left and right. |
| `rack` | Balls in the rack, innings per rack, break or ball in hand, cap per rack. |
| `ladder` | Lowest, highest and starting level, step on a make and on a miss, and whether the result is the highest, final or average level. |
| `zones` | Key, label and points for each zone. |
| `scoring` | A named rule plus its parameters. |
| `maxScore` | Declared, and checked against the computed value by a test. Null if open-ended. |
| `parts` | Exams only: part key, drill id and version, weight, maximum. |
| `rating` | Optional: scale name, bands or a linear formula, and an `isEstimate` flag. |

A made-up example:

```json
{
  "id": "example-straight-in",
  "version": 1,
  "name": "Straight-in, two sides",
  "shape": "attempts",
  "stop": { "kind": "fixedCount", "count": 20 },
  "splits": [
    { "key": "left", "label": "Left", "attempts": 10 },
    { "key": "right", "label": "Right", "attempts": 10 }
  ],
  "scoring": { "rule": "pointPerMake" },
  "maxScore": 20
}
```

**Not everything is data.** `scoring.rule` picks from a closed set written in C#: point per make,
points per ball, points by zone, level result, race, and ten-pin bonus for strikes and spares. A
drill that uses an existing rule is data. A new rule is code and tests. I would not add an
expression language to avoid that.

**Exams.** The total is the weighted sum of the part results. The derived rating is a lookup on that
total, stored with the scale name and the definition version. A part refers to an ordinary drill, so
the same drill can also be practised alone.

**Where the catalog lives.** A JSON file in the Services project, as an embedded resource, with a
JSON Schema and a validation test. The record types go in `NinetyNine.Model`. Note that the existing
`mock-*.json` files are not loaded at runtime (the Services project file embeds nothing), so the
resource loading is new. I would not put the catalog in MongoDB: nobody needs to edit it on the live
site, and git gives review and history for free.

**Versioning rule.** Any change that affects a score gets a new version, and old versions stay in
the file. Trends compare sessions of the same version only.

## 5. Screens

One route, `/practice/{id}/play`, that picks the input panel from the definition's shape. An exam is
a wrapper that steps through its parts using the same panels.

### What can be reused

| Piece | Reuse | What I found |
| --- | --- | --- |
| Local-storage mirror (`nnPlay.save/load/clear`) | As is | Keys and values are opaque strings (`play-session.js:18-28`). |
| Screen wake lock | As is | Works on any page with `data-nn-play` (`play-session.js:30-32`). |
| Page layout (`play.css`, shell rules) | As is | Applies to any `.nn-play` page (`app.css:506-524`). |
| Feedback button | Mostly | A flag works. The snapshot will not include the session, because it only recognises game and match routes (`FeedbackService.cs:916-917`). |
| Keyboard | Small change | `data-nn-key` is generic, but only 1–9, B, S, C, A and Enter get through (`play-session.js:51`). |
| Commit bar | Extract first | It is markup inside `Play.razor:216-255`, not a component. |
| `ScoreStrip` | Change | Takes a `Game` (`ScoreStrip.razor:74`) and its grid is fixed at nine columns (`ScoreStrip.razor.css:6`). |
| `FrameRack` | Change | Nine balls (`FrameRack.razor:91`), "+1" on the break (`:68`), "×2" on the 9 (`:108-111`) and spoken point values (`:197`) are all fixed. |
| `PoolBall` | Small change | Balls above 9 are drawn in the 1 ball's yellow (`PoolBall.razor:97-98`). |
| `FrameEntryBuffer` | No | It is the 99 rules. A practice buffer should copy the pattern. |

So for rack-scored shapes, **the rack and strip are not reusable as they stand**. Even a 9-ball
ghost rack would show 99's point labels. The safe route is to extract a plain `BallRack` and have
`FrameRack` wrap it, then give `ScoreStrip` a list of cells in place of a `Game`. Both are used by
live scoring, so run `ux-smoke.mjs` after each step.

### What is missing

- **Attempts**: large Made and Missed buttons, a left/right switch, a running "6 of 9", undo, and a
  stepper for typing in a finished set.
- **Level**: the current level, and the next level for a make and for a miss. The player taps Made
  or Missed and the level moves by itself.
- **Zone**: one labelled button per zone with its points. Start with buttons. A tappable table
  drawing needs coordinates for every drill and is hard to make accessible.
- **Race**: the score against the ghost, with Won and Lost buttons.
- **Exam**: which part you are on, the total so far, and a way to stop and resume.

**Saving.** Commits on the 99 screen ignore taps for 800 ms after a save (`Play.razor:305`). That is
wrong for someone catching up on five makes. Keep attempts in the buffer and in local storage, and
write to the server when a set is finished. This is how balls within a frame work now.

## 6. Statistics, ratings, history, privacy and matches

**Keep practice out of 99 numbers.** A separate collection does this with no filters. Every 99
figure comes from `IGameRepository`: player stats (`StatisticsService.cs:27`), leaderboards (`:59`,
`:137`), best games (`:99`) and ratings (`:196`, `:206`).

**Derived ratings stay separate.** Show an exam rating with the exam, under its scale name, marked as
an estimate. Never write it to `Player.FargoRating`. That field holds the player's official number,
and its documentation says the app does not compute it (`Player.cs:99-117`).

**Leaderboards: none at first.** Results are self-reported and repeatable without limit, and table
size changes the difficulty. If wanted later, make them per drill version, among friends.

**History and resume.** `/games` and the resume lists on Home and `/play` read games only
(`Home.razor:291`, `NewMatch.razor:498`). Add unfinished practice sessions to the resume list in
phase 1, or a dropped session is lost from view. Completed sessions can go on the practice page.

**Progress page.** It could show:

- Per drill: last, best and recent trend, for the same version only.
- Left against right, where the drill has splits.
- Ghost racks won and lost, by rack size.
- Latest exam result with each part, so the weakest part stands out.
- Break facts from 99 (section 7).

Two details. `MyStats.razor:24` shows "No games yet" when the player has no 99 games, so a
practice-only player would see nothing. And the name `PracticeProgress` is already taken by the 99
progress calculation (`PracticeProgress.cs:23`), while `/play` calls a solo 99 game "practice". I
would call the new section "Drills" in the UI.

**Visibility.** 99 results have no privacy setting. Any signed-in player can open any game
(`Games/Details.razor:174-177`), and profiles show stats to every viewer (`Profile.razor:444-465`).
That is a poor default for drills, where the point is to work on weak shots. Make sessions
owner-only in the first release, enforced in the service. Add a `PracticeAudience` to
`ProfileVisibility` only when there is something to share. It should default to `Private`.

**Account deletion.** Games survive deletion because others' records refer to them. Practice
sessions have no such reason. `PlayerService.ExecuteDeleteAsync` (`PlayerService.cs:334-402`) and
`SitePruneService` (`:331-333`) should delete them. Backup and collection counts list collections
dynamically (`SiteMaintenanceService.cs:168`, `:211`), so they need no change.

**Matches.** No link. A match refers to `Game` ids and derives its result from them.

## 7. Break facts on `Frame` (shape 7)

### The fields

- `BallsOnBreak` (`int?`): object balls that dropped on the break, whether or not they counted.
- `ShotAfterBreak` (nullable enum: clear, blocked).

Null means "not recorded", as with `BallsPocketed`. The scratch is already stored.

**`BreakBonus` is not enough.** It is 0 or 1, and 0 when the break scratches. A break that made two
balls and scratched is stored the same as a dry break with a scratch, apart from the balls kept in a
standard game. In an Efren game nothing is kept at all.

**"Shot available" only means something in an Efren game.** In standard 99 the player has ball in
hand after the break (`Game.cs:55-65`), so there is always a shot. Ask for it in Efren games only.

### Rules to enforce

- `BallsOnBreak` is 0 to 9.
- A break bonus needs `BallsOnBreak` to be null or at least 1.
- At least one ball on a break without a scratch means the bonus is earned.
- `BallsOnBreak` is at most the number of balls pocketed, except on an Efren scratch, where the ball
  set must be empty. `Frame` does not know the variant, so this goes in `FrameEntry.ProblemFor`.

### Do this first: tolerate unknown fields

The `Game` and `Frame` class maps do not ignore unknown elements (`BsonConfiguration.cs:143-165`,
`:247-260`). `Rack`, `Turn` and the feedback types do. I tested it with the project's own class maps
and driver 3.11.1: one extra field on a frame makes the whole `Game` fail to load.

So if a release adds `BallsOnBreak` and is then rolled back, every game saved in between becomes
unreadable. The pages and statistics that load those games would fail with it, including the
leaderboards, which read recent games across all players.

Add `SetIgnoreExtraElements(true)` to both maps and release that on its own, before the new fields.
It is then a safe version to roll back to. One limit remains: the older build would drop the new
fields from any game it saves, because saves replace the whole document.

### Impact review, following `CLAUDE.md`

| Area | Change |
| --- | --- |
| Model | `Frame` fields, `ValidateFrame`, `ResetFrame`. New optional members on `FrameEntry`, and its rules. |
| `Game` | Copy the facts in `CompleteCurrentFrame`, `EditCompletedFrame` and `ReopenLastCompletedFrame` (`Game.cs:225-294`). |
| Entry buffer | `Of`, `Apply`, `Clear`, `Serialize`, `TryParse`. If `Of` misses the new facts, editing a frame erases them silently. |
| Saved entries | `TryParse` accepts exactly three segments (`FrameEntryBuffer.cs:126`). Accept three or four, or a half-entered frame is lost at deploy. |
| BSON | Nullable fields need no mapping beyond the change above. Old frames read as null (tested for the existing nullable field). |
| Services | No signature changes in `GameService` or `MatchService`, which pass `FrameEntry` through. Fix `RackProjection` at the same time. |
| Screens | `FrameRack`, `Games/Play` and `MatchPlay`, which share the rack. |
| Statistics | `PracticeProgress`: average balls on the break, dry-break rate, shot-after-break rate for Efren. |
| Feedback | `FeedbackHalfFrame` and its two displays, if the snapshot should carry the new facts. |
| Mock data | `mock-games.json` stores frame scores only, so schema and exporter stay valid. Mock players will show no break facts unless you extend them. |
| Tests | Model, buffer, BSON round trip, projection, progress, `ux-smoke.mjs`. |

**Entry cost matters more than storage.** Every extra tap is paid nine times a game. I suggest the
existing "Ball on the break" bar stays as it is, with an optional count beside it.

## 8. Do drills belong in `GameDiscipline`?

**No.** The enum names games that carry a rating. Adding drills would:

- require a `DisciplineRules` entry for each one, since `For` throws on a missing member
  (`DisciplineRules.cs:222`), in a table with no fields for attempts, levels or zones;
- put a rating row on every profile for each drill marked playable (`StatisticsService.cs:223`);
- turn a catalog that should grow through data into a code change for each drill.

Use a string slug. A definition may name the discipline it trains, for example `NineBall`, which the
projection to `Rack` would need. That refers to the enum without extending it.

**One correction to the stated rule.** The project notes say the enum's backing values are persisted
on ratings. The code does neither:

- Ratings are computed on request and not stored (`IStatisticsService.cs:67`).
- Enums are written to MongoDB as names (`BsonConfiguration.cs:45`), and a repository test asserts
  that a rack stores `"StraightPool"` (`RackPersistenceTests`).

Nothing in the app writes a `GameDiscipline` today. When something does, **renaming** a member will
break stored data and renumbering will not. Keep "append only", and add "never rename". The same
applies to every other stored enum, including the new ones proposed here.

## 9. Build order

Sizes are relative: S is a few files, M is one vertical slice, L is several slices.

| Phase | Delivers | Size | Data cost |
| --- | --- | --- | --- |
| 0. Safety | Unknown fields tolerated on `Game` and `Frame` | S | None |
| 1. Make/miss drills | Shape 3, and shape 2 as won/lost racks. Aggregate, repository, service, catalog with a few drills, one screen, resume, a Drills section on Progress | M to L | New empty collection, two indexes |
| 2. Break facts | Shape 7, and the `RackProjection` fix | M | No backfill possible |
| 3. Level and zone | Shapes 4 and 5. Two input panels and two scoring rules | M | None |
| 4. Rack-scored games | Shape 1, and shape 2 with balls and innings. `BallRack`, general `ScoreStrip`, balls 10–15, bonus scoring | L | None |
| 5. Exams | Shape 6. Parts, roll-up, derived rating | M | None |
| 6. Sharing | `PracticeAudience`, perhaps friends' boards | M | Old profiles read as private |

- **Phase 1 is the smallest useful slice.** It proves the aggregate, catalog and service without
  touching live scoring code. Most of its size is the plumbing that later phases reuse.
- **Phase 2 is independent** of the others and needs only phase 0. Do it first if break statistics
  matter more to you than drills.
- **Phase 4 is late on purpose.** It is the only phase that changes components live scoring uses.
- **Phase 5 can only include drills whose shapes exist**, so it follows 3, and follows 4 if an exam
  has rack-scored parts.

**Migration.** No existing document has to be rewritten in any phase. Break facts for past games
cannot be recovered, so those frames stay "not recorded", and rates must count recorded frames only.

**Phase 1 also has to include** the mock-data set (`mock-practice.json`, its schema, the exporter and
an entry in `MockDataSchemaValidationTests`), the deletion and prune changes from section 6, and a
browser smoke check for the new screen.

## 10. Not verified

- Dr. Dave's drills, their scoring, and whether seven shapes cover them all. The catalogue reviews
  should test this. The likeliest gap is a drill that scores both the pot and the cue-ball position
  in one attempt.
- The rights to reuse drill names, diagrams, exam names and rating tables. I assumed our own wording
  plus a link is safe, and that copied diagrams are not.
- How the screens behave. I read the code and did not run the app.
- Production data. I did not connect to any database. "`racks` is empty" follows from no code
  writing to it.

## 11. Decisions for the owner

1. **Is real 8-, 9- or 10-ball scoring coming soon?** If so, build the rack scorer on `Rack`/`Turn`
   first. If not, go with `PracticeSession`. I assume not.
2. **Drills or break facts first?** I recommend drills, after phase 0.
3. **Should drill results be private to the player at first?** I recommend yes.
4. **What may we copy from the source?** Names, diagrams and rating tables need an answer before the
   catalog is written. I recommend names, our own wording and a link, until you have permission for
   more.
5. **Should the app show a derived rating at all?** If yes, I recommend labelling it an estimate on
   its own scale and never mixing it with the player's Fargo rating.
6. **How much break detail will players enter nine times a game?** I recommend an optional ball count
   for everyone, and shot-after-break in Efren games only.
7. **Delete practice sessions with the account?** No. The owner decided on 2026-12-17 that deleting an account keeps
   everything played.
8. **What is the section called?** "Practice" already means solo 99. I suggest "Drills".
