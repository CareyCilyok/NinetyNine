# Solo scoring games and break tracking

Research note, 2026-12-15. Every claim is either sourced, marked **inferred** (my reasoning or
arithmetic), or marked **not verified**. Rules are in my own words.

## 1. Conclusions

1. **The standard 99 game already is the 9-ball ghost, scored by balls.** The published 99 rules
   give ball in hand after the break and require the lowest ball first
   ([PDF in this repo](../../Play99_Rules_and_Scoresheets.pdf)). A 9-ball ghost rack is the same
   task with a win/lose result. Report "ghost racks won" from existing frames; do not build a
   separate 9-ball ghost game. This assumes the owner plays 99 in rotation (question 1).
2. **Build the Fargo practice game first.** It is the only candidate that trains a decision 99 never
   asks for: when to commit to rotation. It costs two numbers per rack.
3. **Build the 10-ball ghost second, scored by balls.** It is the cheapest to build and has
   published bands, but it is 99 with one more ball.
4. **Equal Offense is third, straight-pool runs fourth.** Both train open-table patterns. Equal
   Offense has the only norms here that come from a population of recorded scores.
5. **For breaks, add one field: the number of balls made.** Scratch is already stored. Offer "shot
   on the lowest ball" as an opt-in. I found no published benchmark for that fact.

## 2. Ranking

Gain is judged for someone who already plays 99 regularly. The ranking is **inferred**.

| Rank | Game | Maximum | What it adds to 99 | Shape compared with 99 |
| --- | --- | --- | --- | --- |
| 1 | Fargo practice game | 300 | Risk judgment, cluster work, pattern planning | 10 racks, one inning each; points depend on phase |
| 2 | 10-ball ghost, by balls | 100 | One more ball, a tighter rack, published bands | Nearly identical |
| 3 | Equal Offense | 200 | Open-table patterns, a first 14.1 break shot, percentile norms | 10 innings, one number each |
| 4 | Straight-pool runs | None | Long concentration, key-ball and break-ball play | Different: a list of runs, no fixed length |
| 5 | Hopkins Q Skills | 200 a session | Playing the break as it lies | 10 racks; needs penalties and negative scores |
| 6 | Progressive ghost | None (a level) | A difficulty that adjusts itself | Win/lose per rack plus a moving level |
| 7 | Extended ghost | 100 | Pressure on the last ball | 5 racks with a doubling rule |
| 8 | Bowlliards | 300 | A second try; familiar scoring | 10 frames, two innings each, carry-forward scoring |
| - | 9-ball ghost | Race or rack count | **Little.** Derive it from 99 | Same task |
| - | 8-ball ghost | Race or rack count | Group choice and the 8 | Win/lose only |
| - | Six and Out | Race to 10 | Committing to pockets in advance | Win/lose only |

**Adds little beyond 99:** the 9-ball ghost, clearly. The 10-ball ghost is close to the line; its
case rests on low cost and the bands. Q Skills overlaps heavily with Fargo, so build one of the two.

## 3. The games

Session lengths are **inferred**: 2 minutes to rack and break plus 25 seconds per ball. No source
gives a duration. Tap counts are also **inferred** and exclude the "done" tap.

### 3.1 Fargo practice game

Not the FargoRate rating system.

- **Originator:** Mike Page. Jewett names him as the inventor and says the game grew out of Equal
  Offense and Q Skills.
- **Sources:** Bob Jewett, *Billiards Digest*, May 2000
  ([2000.pdf](https://www.sfbilliards.com/articles/2000.pdf)) and January 2010
  ([2010.pdf](https://www.sfbilliards.com/articles/2010.pdf)).
- **Rules:** rack 15 in any order and break hard. A scratch or jumped ball on the break costs
  nothing; balls made on the break are spotted. Take ball in hand anywhere. Shoot any called ball
  for 1 point. At a moment you choose, flip a coin on the rail; from then on shoot in numerical
  order for 2 points each. Extra balls on a legal called shot count. A miss, a foul or a cleared
  rack ends the inning. Play 10 racks.
- **Maximum:** 30 per rack, 300 per game.
- **Bands, per 10 racks:** D below 60, C 60-100, B 100-130, A 130-160, AA 160-220, Pro above 220.
  Posted in a [practice-games list](https://angleofreflection.wordpress.com/the-drills/practice-games/)
  and an [AzBilliards thread](https://forums.azbilliards.com/goto/post?id=6680556). Who set them is
  not verified.
- **Norm:** 20 players in an early online event averaged 100 in the first set and 110 by the third
  (Jewett 2000).
- **Entry:** balls before the switch, balls after it. Two taps on number pads.
- **Trend:** total, balls before the switch, balls made in rotation, and points lost by switching
  late. The last is computable: a cleared rack with the switch at ball *k* gave up *k* points.
- **Length:** about 45 minutes.

### 3.2 The ghost

**Common rules.** Break, take ball in hand, run the rack; a miss gives the ghost the rack. Sources:
Jewett 2010; [PoolDawg](https://www.pooldawg.com/article/playing-the-ghost/); the
[AZB Ghost Challenge](https://forums.azbilliards.com/threads/2025-azb-ghost-challenge-official-thread.571683/).
No originator is named in anything I read.

**Where sources disagree:**

| Point | Versions | Suggested default |
| --- | --- | --- |
| Scratch on the break | PoolDawg: lose the rack, or spot the balls and continue. AZB: no penalty | No penalty. It matches how the app treats a 99 scratch |
| Early money ball | AZB: counts as a win | Follow AZB for 9- and 10-ball |
| Harder version | AZB "Pro": no ball in hand, and a break scratch loses | Matches the app's Efren variant; offer it as a flag |
| Set length | Race to 7 (AZB) or a fixed 10 racks (PoolDawg) | Fixed racks. Every session is then comparable |

**10-ball ghost, by balls.**

- **Rules:** 10 racks, 1 point per ball, rotation, ball in hand after the break. Balls on the break
  count unless you scratch, in which case they are spotted. A miss ends the rack.
  [Thread](https://forums.azbilliards.com/threads/10-ball-ghost-speed-rating-system.35069/).
- **Origin:** a poster there credits the scale to Joe Tucker's booklet. I did not see the booklet.
- **Bands, out of 100:** D+ 30-35, C 36-40, C+ 41-45, B 46-50, B+ 51-55, A 56-60, A+ 61-65,
  A++ 66-70, Pro 71 and up. A search excerpt of
  [another thread](https://forums.azbilliards.com/threads/10-ball-ghost.19257/page-3) shows a
  different chart (D from 20, Pro from 75). I prefer the first because the practice-games list in
  3.1 repeats it. Both are opinion, not measured norms.
- **Entry:** the same ball rack as 99, with ten balls. One tap if only a count is wanted.
- **Trend:** total, racks cleared, and the ball the run ended on.
- **Length:** about 40 minutes.

**9-ball ghost.** Jewett describes a scored form with 1 point per ball and 2 for the 9. Apart from
the break bonus, that is 99's scoring. Forum estimates of the FargoRate rating that breaks even with
it run from about 640 to 700, depending on the table
([thread](https://forums.azbilliards.com/threads/does-the-9-ball-ghost-have-an-approximate-fargo-rate.514364/)).
Treat these as opinion.

**8-ball ghost.** Clear your group and then the 8. In the AZB rules, the 8 on the break is spotted.
I found no published rating drill for it. Entry is one tap, win or lose.

**Progressive ghost** (Jewett 2010). Remove the lowest balls after the break so that *n* remain.
Move the level up a third of a step after a win and down a third after a loss. The level settles
where you win about half. Entry is one tap, and the level itself is the trend. Software handles the
bookkeeping better than Jewett's coin on the rail. It could be a setting on the 10-ball ghost.

**Extended ghost** ([Sharivari, 2021](https://forums.azbilliards.com/threads/i-found-my-perfect-training-game.531110/)).
Five 9-ball racks, 1 point per ball, +1 for declining ball in hand, doubled for a full run, maximum
100. You may remove balls after the break, and removed balls do not score. The A-to-D table is an
image I could not read.

### 3.3 Equal Offense

- **Originator:** Jerry Briesath; introduced in the 1977 BCA rule book (Jewett 2010).
- **Rules:** rack 15 and break open. Balls made on the break are spotted and a break scratch is
  free. Start with ball in hand behind the head string and shoot any called ball. After 14 balls,
  rerack them and continue as in straight pool. The inning ends on a miss, a foul or the 20th ball.
  Play 10 innings. Sources: [snooker.org FAQ](https://www.snooker.org/Doc/FAQ.shtml) and
  [Jewett's forum answers](https://forums.azbilliards.com/threads/rules-clarification-bowliards-equal-offense.240200/),
  which cite the BCA book.
- **Disagreement:** some posters in that thread leave break balls down or allow ball in hand
  anywhere. I trust Jewett, because he cites the rule book and the FAQ agrees. The FAQ lists ball in
  hand anywhere as a beginner option.
- **Maximum:** 20 per inning, 200 per game.
- **Bands:** Jewett's 9-foot suggestions are 20 beginner, 50 intermediate, 80 advanced, 100 top
  room player, 120 top city player, 140 semi-pro. A
  [percentile chart](https://thepoolscene.com/posts/billiard-instructional-practice-games) credited
  to Tarl Roger Kudrick of Internet Equal Offense puts the median at 71, the 75th percentile at 98
  and the 95th at 136. Those were players who chose to enter, so the median is probably above that
  of all players (**inferred**).
- **Entry:** one number, 0-20, per inning.
- **Trend:** total, average inning, count of 20s, and innings of 3 or fewer.
- **Length:** about 50 minutes at the median score.

### 3.4 Straight-pool runs

- **Source:** [WPA rules, section 7](https://wpapool.com/wp-content/uploads/2025/09/2025.09.15-WPA-Rules.pdf),
  effective 2025-09-15. No originator was identified.
- **Rules:** 1 point per called ball. After 14 balls, rerack without the apex ball and continue from
  the fifteenth. Section 7.8 covers a ball left in the rack area.
- **Solo adaptation:** the 2006 Derby City challenge let the player set up a break shot and shoot
  until a miss or scratch (Jewett, June 2006,
  [2006.pdf](https://www.sfbilliards.com/articles/2006.pdf)). Use that. The WPA opening break is
  built for an opponent.
- **Benchmarks:** at that event the average chance of clearing a rack was 55% in the preliminaries
  and 60% in the finals. Jewett equates 50% with one miss in 21 shots and 60% with one in 28.
  Forum high-run bands vary too much by table to use.
- **Entry:** the run length, once per run. A "+14" button helps on long runs.
- **Trend:** average and median run, and rack-clearance rate. Show the high run, but do not trend
  it: it can only rise, and it rewards the number of attempts (**inferred**).
- **Length:** open-ended. Record a fixed number of attempts, such as 10, to make sessions comparable.

### 3.5 Hopkins Q Skills

- **Originator:** Allen Hopkins.
- **Source:** [rules posted in 2006](https://forums.azbilliards.com/threads/official-rules-for-the-hopkins-q-skill-challenge.45710/).
  The thread title calls them official; I found no copy published by Hopkins.
- **Rules:** rack 15 and break from the head spot. Play the table **as it lies**. Balls made on a
  clean break count 1 each. Shoot any called ball for 1 point until five remain, then shoot those in
  rotation for 2 each. A miss ends the rack.
- **Penalties:** -1 for a break scratch, -2 if the cue ball leaves the table, -1 for a miscued break
  that is replayed, and -1 for each of three ways to buy a better cue ball position.
- **Maximum:** 20 per rack, 200 per 10-rack session.
- **Disagreement on rating length:** the 2006 post uses 50 racks and a
  [2004 post](https://forums.azbilliards.com/threads/im-so-sick-of-9-ball.8575) uses 100. The bands
  scale exactly, so the points per rack are the same. I would follow the later version.
- **Bands, average per 10 racks (inferred by dividing by 5):** recreational to 30, intermediate to
  60, advanced to 90, developing pro to 120, semi-pro to 160, pro to 180, touring pro to 200.
- **Unresolved:** posters dispute whether balls made on a scratched break count. The written rule
  says they stay down and score nothing.
- **Entry:** balls made and a penalty count. Two or three taps.
- **Trend:** session average, racks reaching the rotation phase, penalties per session.
- **Length:** about 45 minutes a session; a 50-rack rating is five sessions.

### 3.6 Bowlliards

- **Originator:** not verified.
- **Rules:** rack 10 and break. Balls made on the break are spotted and the break carries no foul.
  Start with ball in hand behind the head string and shoot any called ball. You get two tries per
  frame to clear ten balls, and ten frames, scored as ten-pin bowling. Sources:
  [Virtual Pool 4 rules](https://vponline.celeris.com/support/rules/id/22) and Jewett's answers in
  the thread cited in 3.3. [Wikipedia](https://en.wikipedia.org/wiki/Bowlliards) does not say where
  the ball in hand applies, so I trust the first two.
- **Maximum:** 300, by standard bowling arithmetic.
- **Bands:** none found that I would use.
- **Entry:** one or two numbers per frame.
- **Trend:** total, strike rate, and spare conversion. Average first-try balls is the better skill
  measure, because bowling bonuses magnify luck in the order of frames (**inferred**).
- **Length:** about 55 minutes.

### 3.7 Also found

- **Six and Out:** six balls, with a pocket assigned to each before the first shot; race to 10
  against the ghost ([source](https://thepoolscene.com/posts/billiard-instructional-practice-games)).
  A good drill, but thin as a tracked game.
- **15-ball ghost by ball in hand:** 10 racks of rotation, scored by how many times you need ball in
  hand; lower is better ([BeiberLvr, 2013](https://forums.azbilliards.com/threads/15-ball-ghost-rating-drill.346016/)).
  Its author revised the bands within the thread.
- **American Rotation:** search excerpts describe a two-player game. I found no solo format.
- **Playing Ability Test (PAT):** Jewett describes it as a graded European drill set. It is an exam,
  not a game, so it is outside this note.

**A limit all of these share:** they measure offense only, and the table strongly affects the score
(Jewett 2010). Record the table with every session and compare only like with like.

## 4. Break tracking

### 4.1 Published benchmarks

All are professional or open-event 9-ball. I found **no amateur break data**.

| Source | Breaks | Ball made, no foul | Foul or scratch | Dry | Balls per break |
| --- | --- | --- | --- | --- | --- |
| [Sands Regent 1987](https://www.sfbilliards.com/accustats/V3_N03.pdf) | Not stated | 56% | 10% | - | - |
| Glass City 1987 (same issue) | Not stated | 57% | 11% | - | - |
| [Rack and Grill 2021](https://forums.azbilliards.com/threads/break-stats-9-ball-shootout-at-rack-and-grill-ii-in-augusta-ga-february-2021.527298/) | 307 | 78% | 6% | 10% | 1.6 |
| [Derby City, January 2026](https://forums.azbilliards.com/goto/post?id=8357009) | 241 | 60% | 12% | 27% | 1.0 |
| [Florida Open, August 2026](https://forums.azbilliards.com/threads/break-stats-2026-florida-open-9-ball-august-2026.589172/) | 214 | 87% | 3% | 9% | 1.3 |

The 2021 row omits 21 breaks (7%) that made a ball but broke that event's three-ball rule. The 1987
figures come from Accu-Stats; the later ones are stream tallies by the forum poster AtLarge.

**What the table shows:**

- The success rate runs from 60% to 87% among strong players. Conditions and field strength differ
  between events, so there is no single target rate.
- After a successful break the breaker won 62% to 76% of games; after an unsuccessful one, 22% to
  38%. Better players also break better, so not all of that gap is caused by the break.
- 99 racks differ from tournament racks: the published rules change the head ball each inning. Do
  not show a professional rate as a goal. Compare the player with their own history.

**Shot on the lowest ball, and cue ball position:** no benchmark found. A
[paper on 9-ball breaks](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC8357984/) measured cue ball end
position and ball spread, according to a search excerpt. The site returned a browser check instead of
the article, so I stopped there. Its findings are not verified.

### 4.2 What to record

| Fact | Already stored in 99? | Extra taps | Recommendation |
| --- | --- | --- | --- |
| Balls made on the break (0, 1, 2, 3+) | Only yes/no, as the bonus | 0-1 | **Add for everyone** |
| Scratch | Yes, `Frame.BreakScratch` | 0 | Report it |
| Dry break | Only where entry detail exists: no bonus, no scratch | 0 | Derive it |
| Open shot on the lowest ball, before ball in hand | No | 1 | **Opt-in; on by default in Efren games** |
| Cue ball in the middle of the table | No | 1 | Leave out at first |
| Which balls dropped, break speed, break position | No | 2 or more | Leave out |

**Why the count matters:** the bonus cannot separate one ball from three, and a scratch forfeits it,
so a break that made two balls and scratched looks like a dry scratch.

**Why the shot is opt-in:** standard 99 gives ball in hand, so the answer never affects the score and
players will stop entering it. It still matters to anyone training a 9-ball break. The model-fit note
([05-model-fit.md](05-model-fit.md)) would ask in Efren games only. I would also allow it in standard
games for a player who turns it on.

**Why not cue ball position:** a shot on the lowest ball is the outcome that position is meant to
produce, and it is easier to judge honestly.

**Interaction:** the existing break control can step through 0, 1, 2 and 3+. A one-ball break then
costs the same single tap as today, and a dry break costs none.

### 4.3 Reporting

- Show successful-break rate, scratch rate, dry rate and average balls per break.
- Use a rolling window of about 100 breaks, or 11 games. At a true rate of 60%, one nine-break game
  has a standard error of about 16 points; 100 breaks bring it to about 5 (**inferred**, binomial).
  A per-game break percentage would be noise.
- Show average points after a successful break beside points after a dry one. Exclude balls made on
  the break and the bonus, or the comparison is circular.
- Store unknown as null. Past games have no count and must not appear as zero.

## 5. Names

I found no trademark records for these names in one web search. **That is not a clearance**; nobody
has checked the USPTO database.

| Name | Concern | Safer label |
| --- | --- | --- |
| Fargo | Easily confused with the FargoRate rating system, so a "Fargo score" would mislead even without a trademark issue | "Random to Rotation", credited to Mike Page |
| Q Skills | Tied to Allen Hopkins by name | "Ten and Five", credited to Hopkins |
| Bowlliards | Used generically by several sources; ownership not verified | "Ten-Frame Pool" |
| Equal Offense | Listed in the BCA rule book; ownership not verified | Keep, with credit to Jerry Briesath |
| Ghost | Common usage | Keep |

Write the in-app rules in our own words and link to the source. Check the rating charts with their
authors before publishing them in the app.

## 6. Sources that did not work

| Source | Result |
| --- | --- |
| drdavepoolinfo.com, billiards.colostate.edu, drdavebilliards.com, pro9.co.uk, bowlliards.net, web.archive.org | Not requested, as instructed. Some appeared in search results; nothing here relies on them |
| pmc.ncbi.nlm.nih.gov | Refused automated access (browser check) |
| infohost.nmt.edu (Q Skills scorecard) | Timed out |
| pool.fojavi.com (Fargo score sheet) | Host no longer resolves |
| playpool.com (early Fargo results) | Page not found |
| ieotour.com (Internet Equal Offense) | Now an unrelated business |

**Gaps:** amateur break rates; any benchmark for a shot after the break; a first-hand copy of the Q
Skills rules; the BCA text for Equal Offense and Bowlliards; who set the Fargo bands; an 8-ball ghost
rating drill; trademark status.

## 7. Questions for the owner

1. Do you play 99 strictly in rotation, and does an early 9 end the frame? The "99 already is the
   ghost" conclusion depends on both.
2. Is the aim a new skill or a comparable rating? A new skill favors Fargo first; a rating favors the
   10-ball ghost or Equal Offense.
3. Would you enter the number of balls on every break? If not, the rest of section 4 is not worth
   building.
4. Do you want to record "shot on the lowest ball" in standard games, where it cannot affect the
   score?
5. Which table do you practise on, and does it change? Bands from 9-foot tables will flatter a
   smaller one.
6. Are renamed games with credit acceptable, or do you want to ask Mike Page and Allen Hopkins about
   using their names?
