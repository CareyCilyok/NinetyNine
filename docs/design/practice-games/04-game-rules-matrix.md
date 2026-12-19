# 04 — Game rules matrix

Research for extending NinetyNine from 99 to pocket billiards in general. It checks
`src/NinetyNine.Model/DisciplineRules.cs`, `GameDiscipline.cs`, `Rack.cs` and `Turn.cs`
against published rules.

Labels used throughout:

- **[read]** — taken from a source fetched for this document, with the URL.
- **[inferred]** — my reasoning from the read rules, or from what a scorekeeper must do with them.
- **[not verified]** — from playing experience or general knowledge, not checked against a
  source in this session. Treat these as claims for a player to confirm, not facts.

Sources fetched (2026-12-15):

| Ref | Source | Status |
| --- | --- | --- |
| WPA | WPA *Rules of Play*, effective 2025-09-15, <https://wpapool.com/wp-content/uploads/2025/09/2025.09.15-WPA-Rules.pdf> (§ numbers below are WPA's) | read in full for §1, §3.13, §4–7, §12–13 |
| 1P.org | OnePocket.org *Official One Pocket Rules* (adopted 10-9-2021), <https://www.onepocket.org/rules/> | read, via a summarising fetch |
| AR | americanrotation.com, the American Rotation organisers' site | **dead**: 301 to an expired-domain parking page. Nothing read from it. |
| AR-pat | US patent application US20140243108A1, *Rotation games played on a pool table*, inventor Joseph E. Tucker, <https://patents.google.com/patent/US20140243108> | read (the inventor's own written rules, Examples 1–2) |
| AR-az | Joe Tucker's posts #5 and #7 (2 Nov 2014), AzBilliards thread *American Rotation Rules Change*, <https://forums.azbilliards.com/threads/american-rotation-rules-change.380576/> | read |
| DCC | Derby City Classic *2026 Rules & Disclaimers*, <https://www.derbycityclassic.com/pages/rules> (9-Ball Bank and One Pocket sections) | read |
| WP-rot | Wikipedia, *Rotation (pool)*, <https://en.wikipedia.org/wiki/Rotation_(pool)>, which cites the BCA *Official Rules and Records Book* (2006) pp. 60–62 | read; secondary — BCA book not seen |
| WP-tab | Wikipedia, *Billiard table*, <https://en.wikipedia.org/wiki/Billiard_table> | read; secondary, several figures tagged "citation needed" |
| PBS | probilliardseries.com banks rules PDF | **refused automated access** (HTTP 403). Not used. |

Search-result snippets (not page reads) were used only where marked, and never as the sole
basis of a [read] label.

Further sources are listed in the section that uses them.

---

## 1. Game by game

### 1.1 Ninety-Nine (owner's rules, settled)

Not researched; these are the owner's rules as recorded in `CLAUDE.md` and the
`scoring_rule` memory, and they are not up for review here.

- **Balls:** nine (1–9), rotation order, so order matters. Not call shot.
- **Score:** points. Each legally pocketed ball 1, the 9 counts 2, +1 break bonus for a ball on
  the break. Frame max 11, game (nine frames) max 99.
- **Rack end:** the shooter's inning ends on a miss or foul; the frame is over. Nobody "wins" a
  frame. The game is nine frames; players compare totals. A frame can end with balls left
  (that is the normal case).
- **Spotting / owing:** none. Scores cannot go negative.
- **Fouls:** scratch on the break forfeits the break bonus only (standard); in Efren the frame is
  over at 0/0/0.
- **Ball in hand after the break:** yes in Standard; no in Efren.
- **Handicap:** none defined in the app. [inferred] A handicap is naturally a point spot on the
  99 total.
- **Must record per frame:** break bonus, balls pocketed (set), break scratch. That is
  `FrameEntry`.
- **Multi-player:** concurrent 2–4 player alternating-innings matches already ship.
- **Solo form:** 99 is the solo form; it is competitive solitaire.

### 1.2 8-ball (WPA §4)

- **Balls [read]:** 15 object balls. Rack: 8 in the centre (first ball below the apex), one of
  each group on the two lower corners, rest random. Order within a group does not matter.
- **Call shot [read]:** yes, every shot except the break (§4.6, §1.7: ball and pocket if not
  obvious; "safety" may be called and balls pocketed on a called safety stay down).
- **Score [read]:** racks won. "Matches are to a given number of racks" is the WPA default for
  rack games; the race length is an event setting.
- **Rack end [read §4.8]:** the shooter wins by legally pocketing the 8 after clearing their
  group. The shooter **loses** if they pocket the 8 on a foul, before their group is cleared,
  in an uncalled pocket, or drive it off the table. So a rack is often *won by the player who
  did not make the last shot*, and is regularly won with balls left on the table.
- **No winner [read §4.11]:** stalemate → the original breaker re-breaks. The rack is void.
- **Spotting [read §4.7]:** only the 8, and only on the break. No other ball is ever spotted.
- **Owing / negative:** not applicable.
- **Fouls [read §4.9, §3.13]:** ball in hand anywhere. **8-ball has no three-foul rule** (§3.13:
  "Some games such as 8-Ball do not include this rule").
- **Break [read §4.3]:** cue ball behind the head string. Ball pocketed, no foul → breaker
  continues, table open. No ball and fewer than four balls to a rail → illegal break, incoming
  player chooses: accept, re-rack and break, or re-rack and have the offender re-break. **8 on
  a legal break is not a win**: breaker chooses spot the 8 and continue, or re-break. 8 on a
  foul break: opponent chooses spot-and-ball-in-hand-behind-the-line, or re-break. Object ball
  off the table on the break: foul, ball stays out (except the 8).
- **Open table [read §4.4]:** groups are set by the first legally pocketed *called* ball after
  the break, not by what fell on the break.
- **Who breaks next [read §1.3]:** alternate breaks in rack-scored disciplines. Winner-breaks is
  common elsewhere [not verified for any specific league]; make it a per-match option.
  **The app starts every race on winner breaks** (owner, 2026-12-18); alternating is the option.
- **App defaults that are not the WPA's** (owner, 2026-12-18: rooms rarely play the WPA way): winner breaks; in
  8-ball the 8 on a legal break wins, and the 8 with a scratch on the break loses. Unchanged because they already match rooms: the 9 on the break wins, and
  ball in hand is behind the line only after a foul on the break, anywhere after any other.
- **League divergence [not verified]:** APA, BCAPL/CSI, VNEA and bar rules differ on 8 on the
  break (win vs. spot), slop vs. called, ball in hand anywhere vs. behind the line, and
  scratch-on-the-8. Default to WPA; expose break-8 outcome, call-shot and ball-in-hand
  placement as per-match options.
- **Must record per turn:** balls pocketed (by number), foul (yes/no), rack outcome
  (won/lost-by-foul-on-8). **Must record per rack:** breaker, group assignment once made,
  winner. Group assignment matters because it decides which balls are "legal" for later
  turns and, for statistics, which balls a player still had.
- **Optional for statistics:** safeties, kicks, banks, break-and-run, balls made on the break,
  illegal-break choice.
- **3+ players [not verified]:** not played as a free-for-all. Teams (scotch doubles,
  league team matches) are common: seats alternate within a team.
- **Solo form [not verified]:** "playing the ghost": break and run out; the ghost wins any rack
  you fail to run. Shares rack scoring with the ghost as seat 1 that never takes a turn.

### 1.3 9-ball (WPA §5)

- **Balls [read]:** 1–9 in a diamond, 1 at the apex, 9 in the centre on the foot spot. Strict
  rotation: the lowest ball must be contacted first.
- **Call shot [read]:** no. Any ball legally pocketed continues the inning; "slop" counts.
- **Score [read]:** racks won.
- **Rack end [read §5.5]:** legally pocketing the 9 on **any** shot, including the break and
  combinations, wins. Usually ends with balls left. Third consecutive foul loses the rack
  (§5.8). Stalemate → original breaker re-breaks (§5.9).
- **Spotting [read §5.6]:** only the 9, when pocketed on a foul or push-out or driven off the
  table.
- **Fouls [read §5.7, §3.13]:** ball in hand anywhere. Three consecutive fouls in one rack loses
  the rack, and only if the shooter was warned at the table after their second (§3.13).
- **Break [read §5.3, §5.4]:** cue ball behind the head string; with no ball pocketed, four
  balls to a rail or it is a foul; three balls must cross the head string ("three-ball break
  rule", Regulation 16) or it is an illegal break. **Push-out** is allowed on the shot after
  a legal break only; the opponent then chooses who shoots.
- **9 on the break [read §5.5]:** a win under WPA (legally pocketed on any shot). Some events
  spot it [not verified]. Per-match option.
- **"Golden break" [not verified]:** the term for winning on the break with the 9; some events
  pay a bonus. Statistic, not a rule.
- **Who breaks next [read §1.3]:** alternate. Winner-breaks is a per-match option.
- **Handicaps [not verified]:** race handicaps (7 vs 5), ball spots ("the 7 and the 8": the
  spotted player also wins by legally pocketing those), breaks given. APA 9-ball is points
  per ball with 9 = 2 — a different scoring shape, not a handicap of this one.
- **Must record:** balls pocketed per turn, foul, push-out (it changes who shoots next and
  suspends wrong-ball-first), rack winner, breaker, consecutive-foul count with warning state.
- **Optional:** safeties, kicks, break-and-run, balls on the break, golden break, dry break.
- **3+ players [not verified]:** "ring games": three or more in fixed rotation, ball in hand
  to the next player after a foul, each money ball paying from every other player. Real and
  common in action rooms.
- **Solo form:** ghost (as 8-ball). Also break-and-run percentage drills.

### 1.4 10-ball (WPA §6)

- **Balls [read]:** 1–10 in a triangle, 1 at the apex on the foot spot, 10 in the centre.
  Rotation.
- **Call shot [read §6.5]:** yes, ball and pocket, but **no "safety" call in 10-ball**.
- **Score:** racks won.
- **Rack end [read §6.7]:** legally pocketing the called 10 **when it is the only object ball
  left**. So, unlike 9-ball, a 10-ball rack always ends with the table empty (except loss by
  three fouls). An early 10 is spotted (§6.8).
- **Wrongfully pocketed balls [read §6.6]:** pocketing a ball without making the called shot,
  with no foul: the *opponent* chooses who shoots next. Balls stay down.
- **Fouls:** ball in hand anywhere; three consecutive fouls loses the rack (§6.10, with
  warning).
- **Break [read §6.3]:** four balls to a rail if nothing pocketed. 10 on the break is spotted
  (§6.8), not a win. Push-out after the break as 9-ball (§6.4).
- **Must record:** as 9-ball, plus *called shot made or not* (it decides who shoots next), and
  the 10-spotted event.
- **Optional:** as 9-ball.
- **3+ players / solo:** as 9-ball [not verified for ring 10-ball].

### 1.5 One Pocket (OnePocket.org rules; WPA §12)

- **Balls [read]:** 15 balls, triangle, apex on the foot spot, no set order (1P.org 2.1, WPA
  §12.2). **Ball numbers do not matter at all.** Any ball counts the same.
- **Pocket ownership [read]:** the breaker chooses one foot corner pocket; the opponent gets
  the other (1P.org 2.1, WPA §12.3). 1P.org: the breaker may change the choice on each of
  their breaks.
- **Call shot:** no. You own a pocket; you do not call balls or pockets. 1P.org §4: **you may not
  call a safety** at all.
- **Score [read]:** balls in your own pocket. First to eight legally pocketed in their own pocket
  wins the rack. Match: a given number of racks (WPA §12).
- **Opponent's pocket [read]:** a ball you put in the opponent's pocket **counts for the
  opponent** and does not continue your inning (1P.org 3.1, WPA §12.5). Side and head pockets
  are neutral: those balls are spotted at the end of the inning.
- **Rack end:** a player reaches their target. A rack ends with balls left. Three consecutive
  fouls lose the rack (1P.org §7, warning required; WPA §12.9). Simultaneous winning balls on
  one stroke → the shooter wins (1P.org 3.2, WPA §12.11).
- **Stalemate [read WPA §12.10]:** all 15 re-racked, lag for the next shot, **owed balls and
  positive partial scores carry over** into the new rack. A stalemate is not a void rack.
- **Fouls [read]:** a foul costs one ball: one of the fouler's scored balls is spotted
  (1P.org 6.2, WPA §12.8 "lose one point"). Ball in hand **behind the head string only**,
  after a scratch or cue ball off the table; after other fouls the incoming player shoots
  from where the cue ball lies (1P.org 6.3, 2.4).
- **Owing [read]:** with no scored ball to spot, the player **owes** one; owed balls are repaid
  from the first balls they score, before any count (1P.org 6.4, WPA §12.5). So a score is
  `scored − owed`, and it can be negative in effect.
- **Balls on a foul [read]:** balls in the shooter's own pocket on a foul are spotted; balls in
  the opponent's pocket on a non-scratch foul stay and count for the opponent (1P.org 6.2,
  WPA §12.5).
- **Spotting [read]:** foot spot and down the long string (1P.org 9.1). Spotting is done at the
  end of the inning; if a shooter clears the table short of target, everything owed is
  spotted at once and they keep shooting (1P.org 9.2, WPA §12.6).
- **Break [read]:** no special requirement under WPA §12.3. 1P.org 2.1: the cue ball or an object
  ball must reach a rail or a ball must drop, else a one-ball foul; a ball in the breaker's
  pocket counts (traditional) or forces a re-rack (option 2.3.2).
- **Who breaks next [read 1P.org 2.1]:** alternate, regardless of who won.
- **Derby City Classic differences [read DCC]:** a ball legally made in the breaker's pocket
  on the break forces a **re-rack and re-break** (the 1P.org option, made mandatory);
  mutual negatives cancel and **−5 loses the game**; a ball jumped off the table to deny a
  count is credited to the opponent; at three hours the leader on games plus ball count wins
  the match. Race to 3.
- **Handicaps [read 1P.org §1, 9.3]:** per-player ball targets ("9-7", "10-6"). When the two
  targets total more than 16, the higher-count player spots their first scored balls to
  bring the total back to 16. Race handicaps on racks also [not verified as to frequency].
- **Must record:** per turn, which pocket each pocketed ball went into (own / opponent's /
  neutral), fouls, scratches (they change where ball in hand is), balls spotted; per seat,
  owed balls and the pocket owned; per rack, each seat's target.
- **Optional:** safeties (as a statistic — not callable), kicks, banks, "moves".
- **3+ players [not verified]:** not normally. Scotch doubles exists.
- **Solo form [not verified]:** none standard; players drill moves and kicks instead.

**Built 2026-12-15:** when the targets add up to more than 16, as at 10-7, the engine spots the first
extra balls of the player who needs more. Banks refuses such a handicap: no rule for it was found.

### 1.6 Bank pool: 9-Ball Banks and full-rack banks (WPA §13; DCC)

- **Balls [read WPA §13.2]:** short rack (nine balls in a 9-ball diamond, **target 5**) or full
  rack (fifteen in a triangle, **target 8**). Ball numbers do not matter; no rotation.
- **Call shot [read]:** more than ball and pocket. WPA §13.5: the object ball, the **cushions in
  order**, and the pocket. DCC: the pocket and the **exact number of cushions**; short rails do
  not count. Cue ball must hit the called ball first; the called ball may not touch another
  ball. DCC: **kicks do not count** as a banked ball; combinations and caroms off another ball
  are illegal and spotted.
- **Score [read WPA §13.6]:** one per valid bank. Any other ball made on the shot does not count
  and is spotted after the turn.
- **Rack end:** first to the target. Ends with balls left. WPA: three fouls lose the rack
  (§13.10). DCC's bank section does not address three fouls [read: absent].
- **Fouls / owing [read WPA §13.6, §13.9; DCC]:** lose one ball (spotted from the fouler's
  scored balls); with none to spot, the player **owes** one, paid at the end of the next
  inning in which balls are available. Ball in hand behind the head string after a scratch or
  cue ball off the table; otherwise play the cue ball where it lies.
- **Negative limit [read DCC]:** when both players are negative, the negatives cancel until one
  returns to zero; **reaching −5 loses the game**. WPA has no limit. A secondary
  CSI-based source (bankpoolamsterdam.github.io, search snippet only, not read) says −3. So the
  limit is a per-match option, default "none" (WPA) or −5 (DCC) — see owner questions.
- **Stalemate [read WPA §13.11]:** re-rack; owed balls and partial scores carry over.
- **Break [read]:** WPA §13.3: four balls to a rail if nothing is pocketed, else opponent takes
  the table or demands a re-break; a ball made on a legal break continues the turn. DCC: the
  head ball must be hit first and an object ball must pass the side pockets or drop. Whether a
  break ball **scores** is not stated in either; by WPA §13.6 only a valid called bank scores,
  so break balls should be spotted [inferred, not verified].
- **Who breaks next [read DCC]:** **winner breaks** at DCC banks; WPA §1.3 says alternate. A
  per-match option with a real-world split.
- **Race [read DCC]:** race to 3 racks (final race to 4).
- **Do the two racks differ beyond count and target?** Under WPA §13, no [read]. Treat them as
  one discipline with a rack-size option, unless the owner wants separate ratings.
- **Must record:** per turn, each bank attempted with its call and whether valid, balls
  spotted, fouls, scratches (ball-in-hand placement); per seat, owed balls.
- **Optional:** rails per bank, cross-side / cross-corner, kick attempts (they never score).
- **3+ players [not verified]:** rare.
- **Solo form [not verified]:** "bank the rack" (five of nine without a miss) as a drill.

### 1.7 Straight pool, 14.1 continuous (WPA §7)

- **Balls [read]:** 15 in a triangle. After 14 are pocketed, play pauses, 14 are re-racked with
  the apex empty, the shooter continues (§7.2, §7.4). Ball numbers do not matter.
- **Call shot [read §7.5]:** yes. A called safety is allowed; balls pocketed on it are spotted.
- **Score [read §7.7]:** one point per legally pocketed called ball plus one for each extra ball
  on the same shot. The target is a **match** target set by the event (WPA does not fix one).
  **Scores may be negative** (§7.7).
- **Rack end:** racks have no winner. The game ends when a player reaches the target, which can
  happen mid-rack.
- **Spotting [read §7.6]:** everything pocketed on a foul or safety, or without a called ball
  made, and everything driven off the table.
- **Fouls [read §7.9–7.11]:** −1 per standard foul; the cue ball stays where it lies except after
  a scratch (in hand behind the head string). **Breaking foul −2**, and the opponent may demand
  re-breaks until one is legal (§7.3, §7.10). **Third consecutive standard foul: −1 for the
  foul, then −15 more (−16 on that foul), count reset, all 15 re-racked, the offender breaks
  under opening-break rules** (§7.11). Breaking fouls do not count toward the three.
- **Special racking [read §7.8]:** where the 15th ball and cue ball go at re-rack time is
  table state; the scorekeeper does not need it for the score.
- **Stalemate [read §7.12]:** lag for a new opening break; the score carries over.
- **Handicaps [not verified]:** per-player targets (e.g. 100 vs 75) are the norm.
- **Must record:** signed points per turn, foul type (standard / breaking / third), whether a
  safety was called (it decides whether balls count), the re-rack boundaries inside a run.
- **Optional:** high run, balls per inning, break-shot success, safeties.
- **3+ players [not verified]:** possible, rare.
- **Solo form [not verified as a published standard]:** high run, and "balls to N" timed
  practice. Same per-turn scoring with one seat.

### 1.8 Rotation, "61" (BCA rules via WP-rot)

- **Balls [read WP-rot, citing BCA]:** 1–15. Rack: 1 at the apex on the foot spot, 2 and 3 on
  the back corners, 15 in the centre, rest random.
- **Order:** the lowest-numbered ball must be **struck** first, including on the break. Balls
  need not be **pocketed** in order: any ball made legally counts. Strict rotation (pocket in
  order, out-of-order ball spotted, no foul) is a named variant [read WP-rot].
- **Call shot:** no. Flukes count [read].
- **Score [read]:** each ball scores its number; 1+…+15 = 120; with two players **61 wins the
  rack**, so the rack ends with balls left as soon as someone reaches 61. A 60–60 tie gives a
  bonus point to whoever last legally pocketed a ball. With more than two players, the rack
  ends when the leader cannot be caught (the target is not a constant).
- **Match:** racks won [inferred from "wins the frame"; BCA match format not seen].
- **Fouls [read]:** **no point penalty**. After a foul the incoming player chooses to shoot or to
  make the fouler shoot again, balls as they lie. Scratch: ball in hand **behind the head
  string**, with the same choice. Three consecutive fouls lose the frame. Object ball off the
  table is spotted. Illegally pocketed balls are spotted.
- **Safeties [read]:** a one-ball safety to the nearest cushion is limited to two per player per
  frame; a third is a foul. That is a per-seat, per-rack counter a scorekeeper must hold.
- **Break [read]:** open break required, and failing is a foul. The incoming player accepts with ball
  in hand **behind the head string** or demands a re-rack. The source is loose about who takes the new
  break, so the app offers both.
- **Other rule sets [search snippets only, not read]:** a "fifteen-ball" variant deducts 3 per
  foul; Filipino rules are said to have no three-foul rule. **Not verified.** Default to BCA.
- **Who breaks next:** not stated in the read source [not verified].
- **Must record:** balls pocketed by number per turn, fouls, scratches, the shoot/pass choice
  after a foul, nearest-cushion safeties per seat.
- **Optional:** runs, break-and-run (rare at 61).
- **3+ players / teams [read]:** supported by BCA: teams alternate, players alternate within a
  team; three consecutive fouls by one team member disqualifies that player for the frame.
- **Solo form [not verified]:** "15-ball rotation" self-rating drills exist (break, ball in hand,
  run in rotation, score by balls run). Shares the numbered-ball scoring.

### 1.9 American Rotation (inventor's rules, AR-pat and AR-az)

- **Balls [read AR-pat]:** 1–15. Rack: 15 at the apex on the foot spot, 2 and 3 behind it, 1
  centred behind them with 13 and 14 beside it, the rest in any order; **each breaker racks
  their own**.
- **Order:** lowest ball first [read AR-pat; consistent with WP-rot].
- **Call shot [read AR-pat]:** every shot, ball and pocket, or call **safe**. Banks, kicks,
  kisses, caroms and combinations are "not obvious" and must be called.
- **Score [read AR-pat]:** balls 1–10 one point, 11–15 two points, **20 per rack**. The match is
  **points to an agreed total across racks** (50 or 100 are typical; the patent allows any).
  Racks have no winner; they feed a running total. This is 14.1's shape with rotation rules.
- **Balls on a missed call, a safety or a push-out [read AR-pat]:** stay down, are not spotted,
  and the opponent may pass the next shot; **the balls are credited to whichever player takes
  the following shot.** So a ball's credit is decided *after* it falls, by a later choice.
- **Fouls [read AR-pat]:** balls pocketed on a foul stay down and **go to the non-fouling
  player**, who gets ball in hand. **No point deduction.**
- **Three fouls [read AR-pat]:** the opponent gets a free shot with ball in hand and the balls
  made count for them. It does **not** lose the rack or game. Fouls must be called before the
  next stroke. A player must be warned when on two (search snippet of a Pro9 reprint, not
  read — that site is excluded).
- **Spotting [read AR-pat]:** only balls driven off the table on a break. Any other ball off the
  table is a foul and is not spotted.
- **Break [read AR-pat, AR-az]:** opening break: at least three balls past the head string or
  pocketed, else the opponent may demand a re-break. Breaks alternate. **Since Nov 2014 the
  breaker gets cue ball in hand after every break, opening rack included** (AR-az; the patent
  text still has the older no-ball-in-hand opening rack). Push-out only on the first shot
  after the opening break [read AR-pat]; whether the 2014 change kept it is not verified.
- **Foul on the break [read AR-pat]:** the opponent receives the balls pocketed.
- **Handicaps [read AR-pat]:** only general handicapping (point schedules, spotting balls), no
  AR-specific values. Per-seat point targets are the natural form [inferred].
- **Must record:** per shot (not per turn): call or safe, ball(s) pocketed by number, whether the
  call was made, foul, pass decision, and so which seat each ball is credited to.
- **Optional:** runs, safeties, break-and-run.
- **3+ players:** not described [read AR-pat: written for two].
- **Solo form [not verified]:** none published.

### 1.10 Snooker and three-cushion (declared in the enum)

Not pocket billiards in the sense of this extension, and both need different tables (12 ft
snooker; 10 ft pocketless carom). Recorded only because they are in `GameDiscipline`.

- **Snooker [search snippets of WPBSA-derived rulebooks, not read]:** frames won; points by
  ball (red 1, colours 2–7); a foul awards **penalty points to the opponent**, minimum 4, up to
  7 by the balls concerned; reds are re-racked never, colours re-spotted until the reds are
  gone. Not verified here.
- **Three-cushion [not verified]:** one point per valid carom, game to a point distance with an
  innings count kept for averages; UMB distances (40, 50, sets to 15) not checked.
- **Recommendation [inferred]:** keep them declared and unplayable; do not let them drive the
  pocket-billiards screens. Snooker is the one discipline where foul points go to the other
  seat by *rule*, which the model also needs for One Pocket and American Rotation, so it is a
  useful test case.

---

## 2. Comparison matrix

Defaults are WPA unless the cell says otherwise. "BIH" = ball in hand; "kitchen" = behind the
head string. [r] read, [i] inferred, [nv] not verified.

| | 99 (owner) | 8-ball | 9-ball | 10-ball | One Pocket | 9-Ball Banks / full banks | 14.1 | 61 | American Rotation |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Balls racked | 1–9 | 1–15 | 1–9 | 1–10 | 15, any | 9 / 15, any | 15, then 14 | 1–15 | 1–15 |
| Order matters | yes | group, then 8 | lowest first | lowest first | no | no | no | lowest first (hit, not pocket) | lowest first |
| Call | no | ball + pocket, safe allowed [r] | no [r] | ball + pocket, **no safe call** [r] | no; safe cannot be called [r] | ball, cushions, pocket [r] | ball + pocket, safe allowed [r] | no [r] | ball + pocket or safe [r] |
| A score is | points (9 = 2, break +1) | racks | racks | racks | balls in own pocket | valid banks | points | points = ball number | points: 1–10 = 1, 11–15 = 2 |
| Target, scope | none; max 99 per game | race, per set | race, per set | race, per set | 8 per rack [r]; racks per set | 5 / 8 per rack [r]; race per set | N per **game**, crosses racks | 61 per rack (2 players) [r] | N per **game**, crosses racks [r] |
| Rack won with balls left | n/a | yes | yes | no (10 must be last) | yes | yes | n/a | yes | n/a |
| Won by non-shooter | n/a | yes (8 early / foul on 8) | yes (3 fouls) | yes (3 fouls) | yes (3 fouls; ball in opp's pocket) | yes (3 fouls; DCC −5) | n/a | yes (3 fouls) | n/a |
| Rack with no winner | always (frame) | stalemate, re-break [r] | stalemate [r] | stalemate [r] | stalemate, scores carry [r] | stalemate, scores carry [r] | always | stalemate [nv] | always |
| Balls spotted back | no | 8 on break only | 9 on foul/push/off table | early 10 | neutral pockets, fouls, penalties | non-valid banks, fouls, penalties | fouls, safeties, off table | off table, illegal | off table on break only |
| Owe / negative | no | no | no | no | owe [r]; DCC −5 loses [r] | owe [r]; DCC −5 loses [r] | negative [r] | no [r] | no [r] |
| Foul penalty | Efren break scratch ends frame | BIH anywhere | BIH anywhere | BIH anywhere | −1 ball; kitchen BIH on scratch only | −1 ball; kitchen BIH on scratch only | −1; −2 break; −16 third | none; opp's choice; kitchen BIH on scratch | balls to opponent + BIH |
| Three-foul rule | no | **no** [r] | loses rack, warned [r] | loses rack, warned [r] | loses rack, warned [r] | WPA loses rack; DCC silent | −15 extra, re-break [r] | loses frame [r] | free BIH shot only [r] |
| Break specials | +1 bonus; scratch rule | 4-rail; 8 on break spot or re-break; open table | 4-rail + 3 past head string; push-out; 9 wins | 4-rail; 10 spotted; push-out | pocket choice; ball in own pocket counts (option: re-rack) | 4-rail (DCC: head ball first) | 2 balls + cue to rail, −2 | open break | BIH after every break (since 2014) |
| Next breaker | n/a | alternate [r] | alternate [r] | alternate [r] | alternate [r] | WPA alternate; **DCC winner** [r] | n/a (one opening break) | [nv] | alternate [r] |
| Common handicap | point spot [i] | race [nv] | race, ball spots [nv] | race [nv] | per-seat ball counts 9-7 etc. [r] | race / counts [nv] | per-seat targets [nv] | race [nv] | per-seat points [i] |
| 3+ players | concurrent (shipped) | teams [nv] | ring games [nv] | ring [nv] | no [nv] | no [nv] | rare [nv] | yes, BCA rules [r] | no [r] |
| Solo form | itself | ghost [nv] | ghost [nv] | ghost [nv] | none [nv] | bank-the-rack drill [nv] | high run [nv] | 15-ball drill [nv] | none |

---

## 3. `DisciplineRules.cs` (and neighbours): wrong or missing

Line numbers are as of commit `8280e8c`.

### 3.1 `src/NinetyNine.Model/DisciplineRules.cs`

| Line(s) | Now | Problem | Correction |
| --- | --- | --- | --- |
| 9–10 | `ScoringUnit.Rack`: "8-ball, 9-ball, 10-ball, one-pocket" | Omits bank pool and 61, which are also racks-won. | Add bank pool and rotation (61). American Rotation is **not** `Rack`; it is `Inning` like 14.1. |
| 22–24 | `Frame`: "NinetyNine's nine frames behave the same way at the frame level" | Wrong. A snooker frame is many turns won by the higher score; a 99 frame is one player's one inning and is won by nobody. 99 is decided at the game level. | "A frame is point-scored and won on points (snooker). NinetyNine uses frames as nine single-inning scoring slots; the game, not the frame, is compared." |
| 34 | `WinningBall`: "Pocketing a specific ball ends and wins the rack (9-ball's 9, 8-ball's 8)" | Incomplete in a way that matters to a scorer: pocketing the 8 early or on a foul **loses** (WPA §4.8); an early 10 is **spotted** (§6.8); the 8 on the break is spotted or re-broken, not a win (§4.3e). | "Legally pocketing the winning ball, under the discipline's conditions, wins; illegally pocketing it may lose the rack (8-ball) or spot it (9-, 10-ball)." |
| 37 | `TargetWithinRack`: "(one-pocket's 8)" | Fine for one pocket; should name banks (5 or 8) and 61. | Add "bank pool's 5/8, rotation's 61". |
| 72 | `Safeties`: "the core statistic in one-pocket" | One pocket forbids **calling** a safety (1P.org §4); 10-ball has no safety call (WPA §6.5). Recording safeties there is a judged statistic, not a rules fact. | Say so: "a judged statistic in one pocket and 10-ball; a rules fact (balls stay/spot) in 8-ball, 14.1 and American Rotation." |
| 121–126 | `IsSingleTurnPerRack`: "a turn ends the whole unit as soon as it clears the table" | Wrong mechanism. A 99 frame ends at the first miss or foul, not only on clearing. | "Each rack holds exactly one turn by one seat." |
| 136, 144 | Standard99/Efren99 `DefaultPointTarget: 99` | 99 is the **maximum**, not a target. Nothing ends when 99 is reached except by running all nine racks perfectly. A UI that shows "first to 99" would be wrong. | `DefaultPointTarget: null`; carry the ceiling separately (`MaxScore: 99`) or not at all. |
| 139–145 | Efren99 identical to Standard99 | The one rule that differs (ball in hand after the break) is not in the table, so a screen cannot ask. | Add a ball-in-hand descriptor (see §4) with `AfterBreak = None` for Efren, `Anywhere` for Standard. |
| 147–153 | 8-ball | `UsesCallShot: true` is right for WPA, wrong for most bar and some league play [nv]. No group assignment. No three-foul (correct — keep it absent). | Make call-shot a match option defaulting to true. Add group tracking (§4). |
| 155–161 | 9-ball | No push-out. | Add `PushOut` recording. |
| 163–169 | 10-ball | No push-out; no record of "called shot missed but ball made" (opponent's option, §6.6). | Add `PushOut` and `CalledShot` recording. |
| 171–178 | One pocket | Target 8 and no call shot are right. Missing: which pocket each ball went in, owed balls, per-seat targets. `BreakAndRun` is near-meaningless here. | Add pocket-per-ball and owed-ball recording; drop `BreakAndRun` or keep it as "ran eight". |
| 180–187 | 14.1 | Target 100 is a fair default but WPA fixes none; per-seat targets are the norm [nv]. | Keep 100 as default; make the target per seat. Add foul-type recording (−1/−2/−16). |
| 189–195 | Bank pool, target 8 | **Wrong for 9-Ball Banks**, which the owner named: WPA §13.2 and DCC are 5 for nine balls, 8 for fifteen. `Scratches` missing (a scratch moves ball in hand to the kitchen; other fouls do not). | Target depends on rack size: 5 (nine balls, default) or 8 (fifteen). Add `Scratches`. Either a rack-size option or a new appended discipline `NineBallBanks`. |
| 197–203 | Rotation, target 61 | 61 is correct for two players (BCA via WP-rot); with three or more the target is "the leader cannot be caught", not a constant. `Scratches` missing (kitchen ball in hand). `DisplayName` "Rotation" is ambiguous now that American Rotation exists. | Rename display to "Rotation (61)". Note the 3+ rule. Add `Scratches`. |
| — | (absent) | **American Rotation** has no entry. Its shape: `ScoringUnit.Inning`, `NoRackWinner`, point target across racks (default 100), call shot, ball values 1/2. | Append `GameDiscipline.AmericanRotation = 11`. Do not reuse `Rotation = 8`; ratings are persisted by value. |
| — | (absent) | No ball-value table. 99 (9 = 2), 61 (face value), American Rotation (1/2), APA 9-ball (9 = 2) [nv] all differ, and "Points" vs "BallsPocketed" cannot be reconciled without it. | Add `Func<int, int> BallValue` or an array per discipline. |
| — | (absent) | No racked-ball set. A screen cannot draw the tray, and a scorer cannot tell when the table is empty, without knowing 9 vs 10 vs 15 balls. | Add `BallsRacked` (and re-rack size for 14.1). |
| 205–211, 213–218 | Snooker, three-cushion | Not checked against primary rules. Three-cushion target 25 [nv]. Snooker foul points go to the opponent, which the model cannot express (§4). | Leave unplayable; mark values unverified in the comment. |

### 3.2 `src/NinetyNine.Model/GameDiscipline.cs`

| Line | Now | Correction |
| --- | --- | --- |
| 50–54 | One-pocket: "Inning-based" | Its score is racks won; one-pocket is rack-scored with inning statistics. Say "rack-based, first to 8 in your pocket; heavily defensive". |
| 64 | Bank pool: "Rack- or point-based" | It is rack-based under WPA and DCC: first to 5 (nine balls) or 8 (fifteen); match is racks won. |
| 67 | Rotation: "pocket in ascending order" | **Wrong.** The lowest ball must be *struck* first; balls may be *pocketed* in any order (BCA via WP-rot). Pocketing in order is the "strict rotation" variant. Say "61: lowest ball first, each ball scores its number, 61 of 120 wins the rack." |

### 3.3 `src/NinetyNine.Model/Rack.cs` and `Turn.cs`

| File:line | Now | Correction |
| --- | --- | --- |
| Rack.cs:26–31 | "Not yet persisted … no repository, no BSON class map, and no collection" | Stale. `CLAUDE.md` records class maps, the `racks` collection, `IRackRepository` and indexes as done. |
| Rack.cs:82–83 | `ScoreForSeat` sums `Turn.Points` where `t.Seat == seat` | Wrong for One Pocket (balls in the opponent's pocket count for the opponent), American Rotation (foul and uncalled balls go to the other seat) and snooker (foul points to opponent). See §4.1. |
| Rack.cs:131–133 | at most one break turn, and it must be `BreakingSeat`'s | Rejects real racks: an illegal 8-ball break where the incoming player re-racks and breaks (WPA §4.3d(2)), 8 on a legal break followed by a re-break (§4.3e), a 14.1 breaking foul with demanded re-breaks (§7.3), the 14.1 third-foul re-break by the offender mid-game (§7.11). Allow several break turns, record each break's outcome, and let `BreakingSeat` be "the seat of the break that stood". |
| Turn.cs:107, 149–150 | "a third consecutive foul is −15" | **−16 on that turn**: −1 for the foul, then −15 (WPA §7.11). The −15 is *additional*. |
| Turn.cs:45–46 | `Conceded`: "Conceded the rack or frame" | WPA §1.12 makes a concession **lose the match**. If the app wants rack concession (common in casual play), say it is a house convention, and add a match-level concession. |
| Turn.cs:20–47 | `TurnEndReason` | No `LostRack` (8 early, 8 on a foul, three fouls, DCC −5) and no `PushOut` / `Passed` (the incoming player sent the table back: 9-/10-ball push-out, 10-ball wrong pocket, 61 and AR choices). `Foul` and `Safety` are exclusive, but a turn can end on an intentional foul that is also a safety (1P.org 6.6). |

---

## 4. Facts the `Rack` / `Turn` fields cannot hold today

Grouped by what breaks if it is missing.

### 4.1 Score correctness (a score is wrong without these)

1. **Credit to a seat other than the shooter.** One Pocket: a ball in the opponent's pocket
   counts for the opponent (WPA §12.5). American Rotation: balls on a foul go to the
   non-fouler; balls on a missed call or safety go to whoever takes the next shot (AR-pat).
   Snooker: foul points to the opponent. `Turn.Points` is a single number credited to
   `Turn.Seat`. Needs per-ball (or per-event) credit: `List<ScoreEvent { Ball, CreditedSeat,
   Points, Kind }>`.
2. **Which pocket a ball went in** (One Pocket own / opponent / neutral; called pocket in
   8-ball, 10-ball, 14.1, banks, AR). `BallsPocketed` is numbers only.
3. **Spotted balls.** Which balls came back up and why (foul, neutral pocket, non-valid bank,
   early 9/10, penalty payment). Needed to know what is on the table, when a 14.1 rack is
   exhausted, and when a one-pocket shooter has "cleared the table" short of 8.
4. **Owed balls per seat** (One Pocket, banks), carried across turns and repaid first; and the
   **negative limit** (DCC −5 loses). Not a turn fact; it is seat state in the rack.
5. **Per-seat targets.** One Pocket 9-7 and the "total over 16" rule (1P.org 9.3), 14.1
   100-to-75, per-seat races. `DisciplineRules.DefaultPointTarget` is one number for everyone
   and there is nothing on `Rack`.
6. **Foul type and its penalty.** 14.1: −1, −2 (breaking), −16 (third). `Turn.Fouls` is a count.
7. **Consecutive-foul count and warning state** across turns (WPA §3.13: no warning, no
   third foul). One Pocket and 14.1 reset rules differ.
8. **Push-out and pass decisions.** 9-ball, 10-ball, 61 and AR all let the incoming player
   send the table back. Without it, turn order looks like a seat shot twice.
9. **Called safety** where it changes scoring (14.1: balls on a safety are spotted; AR: they
   go to the next shooter; 8-ball: they stay). `EndReason = Safety` cannot say "called".
10. **Group assignment in 8-ball** (open table, then solids/stripes per seat). It decides which
    balls are legal and whether pocketing the 8 wins or loses.
11. **Break outcome and re-breaks** (illegal break and the incoming player's option; 8 on the
    break; 9 on the break win vs spot; golden break; 14.1 breaking foul). One `IsBreak` bool
    and one break turn per rack cannot hold any of these (Rack.cs:131–133).
12. **Runs across re-racks (14.1, American Rotation).** A `Turn` belongs to one `Rack`. A
    40-ball 14.1 run spans three racks. Either (a) a 14.1 game is one `Rack` with re-rack
    markers inside turns, or (b) turns are split at `RackExhausted` and stitched for run
    statistics. (a) is simpler and keeps "a turn is a visit" true. Decide before building.
13. **Partial scores that survive a re-rack** (One Pocket and banks stalemate, WPA §12.10,
    §13.11). The rack's score is not self-contained.
14. **Rack loss reason.** `WinningSeat` can be set to the non-shooter, but why (8 early, 3
    fouls, −5) is not held.

### 4.2 Table state the next shot depends on (needed to drive the screen, not the total)

15. **Ball-in-hand state for the incoming seat**: none / anywhere / kitchen. It differs by
    discipline (anywhere in 8/9/10; kitchen on a scratch only in 1P, banks, 14.1, 61) and by
    variant (Efren: none after the break; AR: after every break).
16. **Pocket ownership per seat** (One Pocket; breaker may change it each break, 1P.org 2.1).
17. **61 nearest-cushion safety count** (two per seat per frame, the third is a foul).
18. **Ball values and racked set** (see §3.1, absent from `DisciplineRules`).

### 4.3 Match level (outside `Rack`, but nothing holds them)

19. Race length per seat; alternate-break vs winner-breaks; rule-set options (call/slop, 8 on
    break, three-foul on/off, banks negative limit, 1P break-into-own-pocket re-rack).
20. Ghost seat (a seat with no player that wins any rack you fail to run).
21. Teams: seats that share a score while players alternate (`Turn.PlayerId` per turn helps;
    there is no seat→team mapping). 61's "three fouls disqualifies that team member" needs it.
22. Table size and pocket size the match was played on (§6).

### 4.4 Statistics only (nice to have)

23. Shot-level facts: kick, bank, combination, jump; safety success; balls on the break; dry
    break. `Turn` has no shot list. A per-shot list (item 1's `ScoreEvent` generalised to
    `Shot`) would hold all of these, and items 2, 8, 9 and 11 with them.

**[inferred] Design note.** Items 1, 2, 3, 8, 9, 11 and 23 are all per-shot facts. A
`List<Shot>` on `Turn` (call, balls with pocket and credited seat, spotted balls, foul type,
push/pass, safety-called) fixes most of §4.1 at once and leaves `Turn.Points` as a derived
total. Seat state (owed, consecutive fouls, group, pocket owned, ball-in-hand) is best derived
by replaying shots, not stored, so undo/edit stays a truncation, as it is for frames today.

---

## 5. Scoring screens: the smallest set

Three screens, plus the shipped one, all driven by `DisciplineRules` flags rather than a
discipline switch [inferred]:

| Screen | Games | Header | Body | Why it cannot merge further |
| --- | --- | --- | --- | --- |
| **A. Frame card** (shipped) | Standard 99, Efren 99 | running total vs 99 ceiling | nine-frame strip, `FrameRack` | One turn per rack, single owner; nothing else has that shape. |
| **B. Race screen** | 8-ball, 9-ball, 10-ball | racks won per seat vs race | numbered ball tray of the racked set; foul, push-out, safety, call; 8-ball adds a group picker | Score is racks; the per-turn entry only decides *who wins the rack*. |
| **C. Count screen** | One Pocket, 9-Ball Banks, full banks, 14.1, 61, American Rotation | points per seat vs per-seat target; target scope rack (1P, banks, 61) or game (14.1, AR) | ball tray in two modes: **count** (1P, banks, 14.1: balls interchangeable) or **numbered** (61, AR: face value / 1-2 value); foul with penalty and spot/owe; pocket picker (1P own/opp/neutral; banks call) | Score is signed points with spotting and owing; a race header cannot show it. |

B and C should share the ball-tray component; they differ in the header and in what a foul
does. A one-pocket-specific "pocket picker" is the only control C needs that no other game
uses, and banks' "rails called" is the second. If the owner wants **two** new screens maximum,
this is it; if one, B folds into C (racks won is a count with target = race) at the cost of
an awkward 8-ball group UI — not recommended.

---

## 6. Table sizes

### 6.1 Sizes in use

| Common name | Playing surface | Source |
| --- | --- | --- |
| 6 ft (home, pub) | not given | WP-tab (no figures) [nv] |
| 7 ft "bar box", coin-op | **varies by maker**: 76 × 38 in (WP-tab), 78 × 39 in and 80 × 40 in also quoted (search snippets) | [read WP-tab; others nv] |
| 7 × 3.5 ft UK/European blackball (smaller balls, tighter pockets) | not given | WP-tab |
| 8 ft home ("regular 8") | 88 × 44 in [nv] | not verified this session |
| 8 ft "Pro 8" / "big 8" / oversized 8 | 92 × 46 in (WPA tournament size, ±⅛ in) | WP-tab citing WPA |
| 8.5 ft | listed, no figures | WP-tab |
| 9 ft (tournament standard) | 100 × 50 in (WPA, ±⅛ in) | WP-tab citing WPA |
| 10 ft (old pocket billiard / some rooms) | 112 × 56 in [nv] | not verified |
| 12 ft snooker | 3569 × 1778 mm (WPBSA/IBSF) | WP-tab |
| 10 ft carom (three-cushion) | 2.84 × 1.42 m (UMB) | WP-tab |

All pool tables are 2:1 [read WP-tab]. WPA pocket openings range 1.75–2.25 ball diameters
[read WP-tab], so **pocket size varies as much within a table size as between sizes**, and a
"9 ft" is not one table. Record pocket size (or a tight / standard / bucket choice) alongside
table size.

### 6.2 What changes with size

- **Rules that change [read/nv]:** bar-box leagues (VNEA, APA on bar boxes) run their own 8-ball
  rules [nv]; UK blackball is its own discipline (WPA §8) on a 7 × 3.5 ft. WPA's 9-ball
  three-ball break rule (§5.3c, "three balls past the head string") becomes trivial on a bar
  box [inferred]. Coin-op tables may return the cue ball differently or use an oversized or
  magnetic cue ball [nv].
- **Not comparable across sizes [inferred]:** break-and-run %, 99 totals, 14.1 high runs,
  balls-per-inning, One Pocket ball counts (a bar box makes balls fall), banks percentages,
  and every drill or exam scored by balls run. A 9-ball rating earned on a bar box should not
  sit on the same scale as one earned on a 9 ft without an adjustment (Fargo publishes no such
  adjustment to my knowledge [nv]).
- **Layouts that scale [inferred]:** drills defined in diamonds transfer geometrically (2:1
  holds), but distances, speed and cut difficulty do not. A drill defined in inches or ball
  widths does not transfer at all.
- **Roughly comparable:** win/loss in head-to-head racks (both players on the same table) is
  fine to compare per opponent; the problem is only cross-table aggregates.
- **Recommendation [inferred]:** store table size (and pocket class) on every match and solo
  session; filter statistics by it; keep separate rating pools at least for 7 ft vs 9 ft.

---

## 7. Defaults and per-match options

Default to **WPA 2025** for every game it covers (8, 9, 10, 14.1, One Pocket, banks), with
OnePocket.org overriding WPA §12 where they differ (it is the rule set One Pocket players
actually cite; DCC defers to it), the **BCA** for 61, and the **inventor's rules with the 2014
change** for American Rotation.

Per-match options (not hard-coded): call-shot vs slop (8-ball); 8 on the break: spot / re-break
/ win; 9 on the break: win / spot; ball in hand anywhere vs kitchen; alternate breaks vs
winner breaks (DCC banks are winner-breaks); three-foul rule on/off; One Pocket re-rack on a
ball in the breaker's pocket; banks rack size (9/15) and negative limit (none / −5 / −3); per-seat
targets and races; table size and pocket class.

---

## 8. Questions only the owner can answer

1. Default rule set: WPA as above, or the rules your players actually play locally (APA,
   BCAPL/CSI, VNEA, house)? Which league, if any?
2. 9-Ball Banks and full-rack banks: one discipline with a rack-size option, or two rating
   disciplines? (Enum is append-only; `BankPool = 7` exists.)
3. Keep `Rotation = 8` as 61 and append `AmericanRotation`? Is 61 actually wanted, or was
   "rotation" meant as American Rotation only?
4. Scoring fidelity: per turn (what fell) or per shot (call, pocket, credit)? One Pocket,
   banks and American Rotation cannot be scored correctly per turn.
5. Does a ghost game count toward ratings, or only toward practice statistics?
6. Should ratings and statistics be split by table size (7 ft vs 9 ft at least)?
7. Handicaps in v1: per-seat targets and races, or even-up only?
8. 3+ players: are ring 9-ball and multi-player 61 wanted, or two seats (plus teams) only?
9. Rack concession: house convention allowed, or WPA (concession loses the match)?
10. Banks and One Pocket negative limit: none (WPA) or −5 (Derby City)? **Decided 2026-12-15:** no limit by default; cancelling and a limit of five are separate options.
11. 14.1 runs across re-racks: is one `Rack` per 14.1 game acceptable (item 12 in §4)?
12. Snooker and three-cushion: keep declared, or remove from planning entirely?

## Ahead sets and spots (2026-12-15)

From the `poolplayer` agent and AzBilliards threads
([ahead sets](https://forums.azbilliards.com/threads/ahead-games-vs-sets-vs-single-games.97497/),
[spots](https://forums.azbilliards.com/goto/post?id=4611753),
[the 7 out](https://forums.azbilliards.com/goto/post?id=1784822)). Forum usage, not a rulebook; players
should check it.

- **Ahead set:** play until one side leads by N. Between even players it lasts about N x N racks.
  Different leads (10 and 8) are the same as 9 ahead with one on the wire. An unfinished set has no winner.
- **"The 6 out":** the 6, 7, 8 and 9 all win for the player who has it. **"The 8"** alone is wild: any
  legal pot. **"Call 8"** wins only if called, so it is a note.
- **"The last 3":** any legal ball wins once three are left. Some players mean the 7, 8 and 9 instead.
- **"And the break":** usually every rack; some mean only the first.
- **"The 7"** and **"orange crush"** mean different things in different rooms, so the app names the balls.
- A spot ball made by the other player, or on a foul, is gone.

## Check against the current rule books (2026-12-17)

Read: WPA *Rules of Play* effective 2026-10-21 (linked from <https://wpapool.com/rules/>) and the *Official Rules of CueSports
International* (file of 2025-08-12, "effective June 1, 2023", from <https://www.playcsipool.com/bcapl-rules.html>).

- **Nothing the engine does for 8-, 9- or 10-ball, straight pool, One Pocket or banks disagrees with the 2026 WPA edition.**
- WPA 5.3(c): the three balls past the head string are needed only when nothing is pocketed. The app already worked that way;
  the guide now says so.
- WPA 4.3(h): after a foul on an 8-ball break the other player may also take the table as it lies. Nothing to record.
- **A ball made on a bank pool break does not score.** CSI 7-3 says it outright; it was inferred here.
- CSI differs from the app where it decides something: 8-ball, ball in hand anywhere after a foul on the break, and no
  accepting an illegal break; 10-ball, a called 10 wins at any time after the break; 9-ball, no three-ball rule.
- The American Billiard Club site, once the home of American Rotation, now redirects to a gambling page. **Do not link to it.**

**Texas Express.** The owner likes it for 9-ball. Not linked: there is no official page left. Bob Jewett, on
[AzBilliards](https://forums.azbilliards.com/threads/rules-for-texas-express-9-ball.123194/), called it essentially the same as the world
rules (2008), and says its tournaments ended about 2003 and its text was last revised about then (2022). What people mean
by it (a push-out only after the break, ball in hand anywhere on a foul, balls stay down, slop counts, three fouls lose) is
what WPA, CSI and this app play. One difference by his account: only fouls with the cue ball count, where WPA makes touching any ball
a foul. Its own text was not read, so how it treats the break is not known.
