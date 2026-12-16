# Billiard University core exams (I, II, III) as recordable practice

Research date: 2026-12-15. Scope: Exam I (Fundamentals), Exam II (Skills, three levels), Exam III (Advanced Shots), the rating scale. Exams IV to X are covered elsewhere.

**How to read this.** Rules, attempts, scoring and maxima were read from the BU PDFs (text and diagrams) unless marked otherwise. "Inferred" marks my judgement or arithmetic. "Not verified" marks a gap. Descriptions are in my own words; use the linked page for the exact ball positions.

CB = cue ball, OB = object ball. Numbered positions follow the BU drawings.

## 1. Conclusions

1. **Build Exam I first.** It is 100 shots, every shot is one yes/no, and it totals 100. Each drill also stands alone as a 5 to 10 minute session (inferred). Two result shapes cover all eight drills.
2. **The progressive drills (F1 to F5) are the best fit for the app.** The app can do the part that is awkward on paper: say which position is next, count the bonus, and stop when the score is settled. The player taps Made or Missed.
3. **Store every shot, not just the drill score.** The published F1 to F5 score is noisy (section 7). The shot sequence costs no extra taps and gives a better trend.
4. **From Exam II, take S1 to S4 as routine items.** They are run counts: one number per attempt. The rest of Exam II is an occasional assessment; three to seven attempts per drill is too few to trend.
5. **Exam III is a one-off.** It scores in 25 taps, but "shape" is judged by the shooter, setup is slow, and it needs jump and massé shots.
6. **Never chart raw Exam II totals across levels.** The three versions have different layouts and maxima (54, 77, 100).
7. **I found no licence or reuse statement.** Ask before using the BU name, diagrams or layouts (section 8).

## 2. How the exams fit together

Sources: [exam instructions](https://billiarduniversity.org/documents/BU_Exam_Instructions.pdf), [exams page](https://billiarduniversity.org/testing/exams/), [ratings page](https://billiarduniversity.org/testing/ratings/).

| | Exam I | Exam II | Exam III |
| --- | --- | --- | --- |
| Content | 8 drills, F1 to F8 | 10 drills, S1 to S10 | 25 shots, A1 to A25 |
| Maximum | 100 | 54 Bachelors, 77 Masters, 100 Doctorate | 100 |
| Counts toward BU score | Yes | Yes | No |
| Stated time | 40 to 60 min | 40 to 60 min | Not stated |
| Attempts | 100 shots, fewer with early stops | Varies with run length | 25 to 75 |

- **BU score = Exam I + Exam II**, 200 at most.
- **Exam I picks the Exam II level:** 0 to 49 Bachelors, 50 to 69 Masters, 70 to 100 Doctorate.
- **Table rule:** on anything smaller than 9 feet, a Doctorate-range score still sends you to the Masters Exam II, and the top diploma is Masters with Honors.
- The two exams can be taken on different days.
- An official result needs unedited video or a BU instructor, plus a fee. An app result is therefore a practice result.

**Pro version of Exam I** ([exams page](https://billiarduniversity.org/testing/exams/)): the cap of 10 comes off F1 to F5, so each can reach 14 and the exam 120. It is for fun and not valid for a diploma. It needs no different data, only the uncapped sum, so the app can show both. The player must then shoot all ten; an early stop loses the pro score.

### Rating scale

- The [ratings page](https://billiarduniversity.org/testing/ratings/) maps 0 to 200 onto 14 named levels, novice to world-class pro. Band widths vary from 10 to 25 points.
- Diplomas start at 55 (Bachelors), 100 (Masters) and 140 (Doctorate). Honors start at 85, 125 and 180.
- The [comparison sheet](https://billiarduniversity.org/documents/BU_Rating_Comparisons.pdf) lines the bands up with Fargo, APA and others. Example: BU 110 to 124 sits beside Fargo 500 to 549. It warns that the league ratings among them vary by region. Its file date is 2026-12-03, so it is maintained and any copy in the app would go stale.

**Consequences (inferred):**

- The lowest possible Exam I score is 5, because F1 to F5 cannot finish below position 1.
- Crossing an Exam I boundary swaps the Exam II paper. The combined score can move for that reason alone.
- A Bachelors-level sitting cannot exceed 103 (49 + 54).
- The level must be stored with every Exam II result.

### Table difficulty

[BU's table difficulty factor](https://billiarduniversity.org/documents/BU_table_difficulty_factor.pdf) multiplies four factors: table size, corner-pocket mouth, facing angle and shelf depth. The raw score times the result is an "effective" score. For size alone, 9-foot is 1.00, 8-foot 0.90 and 7-foot 0.85. The document itself says not to take the numbers literally.

Inferred: store table size with every result and compare like with like. Do not multiply scores by default. The other three factors need a tape measure at each table.

## 3. Exam I: Fundamentals

Sources: [exam](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf), [score sheet](https://billiarduniversity.org/documents/BU_Exam-I_Score_Sheet.pdf), [worked score sheet](https://billiarduniversity.org/documents/BU_Exam-I_score-sheet_instructions.pdf), [historical log](https://billiarduniversity.org/documents/BU_Exam-I_Historical_Log.pdf).

### The F1 to F5 rule

Ten shots over seven positions, starting at 4. A success moves up one, a miss moves down one, and positions 1 and 7 are the limits. The tenth shot moves the position too.

**Score = position after the last shot + number of successes made from position 7, capped at 10.**

For F1 to F4 you may stop once 10 is guaranteed, for example after eight straight makes. The F5 page omits that allowance and just says ten shots. The app can test for it after each shot: `max(1, position - shots left) + bonus >= 10`.

| Drill | What the player does | Success |
| --- | --- | --- |
| [F1 Cut](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=1) | Cut an OB near the foot rail into the corner, from progressively farther back | OB pocketed; a scratch is allowed |
| [F2 Stop](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=2) | Straight shot along the rail with the CB stopping dead; CB distance grows | OB pocketed and CB overlaps the ghost-ball spot |
| [F3 Follow](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=3) | CB and OB stay one diamond apart and back away from the pocket; follow to a paper target | OB pocketed and CB in or overlapping the target |
| [F4 Draw](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=4) | Same OB as F2; draw back to a fixed 2 by 1 diamond box as CB distance grows | OB pocketed and CB center inside the box |
| [F5 Stun](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=5) | CB in hand, OB near table center into the side; send the CB to a target that moves away, then comes back off the end rail | OB pocketed and CB in or overlapping the target by the required path |

All five: shape **progressive level**, 10 attempts, maximum 10, one tap per shot.

### F6 to F8

| Drill | What the player does | Attempts | Success | Max | Shape |
| --- | --- | --- | --- | --- | --- |
| [F6 Pocketing](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=6) | Five different shots from each of two CB spots | 10, one each | OB pocketed, no scratch | 10 | N-of-M |
| [F7 Wagon wheel](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=7) | Same OB into the side each time; send the CB to each of ten balls placed around the rails | 20, two per ball | OB pocketed and the current ball hit, with no other cushion first | 20 | N-of-M |
| [F8 Grid target](https://billiarduniversity.org/documents/BU_Exam-I_Fundamentals.pdf#page=8) | Same OB into the corner; leave the CB on each of five targets, any route | 20, four per target | OB pocketed and CB in or overlapping the target | 20 | N-of-M |

The targets in F3, F5 and F8 look like zone scoring but are pass/fail. One tap per shot is enough.

**Roll-up:** sum of the eight, maximum 100. F7 and F8 are 40% of it, so cue-ball direction and speed dominate. BU's own log keeps one row per date with eight drill scores and a total.

**Metrics worth trending (inferred):**

- F1 to F5: success rate by position, highest position held, score, pro score.
- F6: rate per shot, pooled over sessions. One session gives one attempt per shot.
- F7: rate per target ball. The forward, sideways and backward targets separate follow, stun and draw direction.
- F8: rate per target.
- Optional second tap on a miss: "missed the pot" or "missed position". BU does not record this. It is the most useful diagnostic for F2 to F5, F7 and F8. Keep it skippable.

**Equipment:** paper frame cut from a letter sheet with a 1-inch border; hole-reinforcement stickers on the spots ([setup sheet](https://billiarduniversity.org/documents/BU_Table_Setup_Instructions.pdf)), recommended but not required. F7 uses ten target balls plus the OB and CB.

**Time (inferred from 100 shots in 40 to 60 minutes):** 4 to 6 minutes per ten-shot drill, 8 to 12 for F7 and F8, longer alone because of re-spotting.

## 4. Exam II: Skills

Sources: exams at [Bachelors](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Bachelors.pdf), [Masters](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf) and [Doctorate](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Doctorate.pdf) level; score sheets [B](https://billiarduniversity.org/documents/BU_Exam-II_Score_Sheet-Bachelors.pdf), [M](https://billiarduniversity.org/documents/BU_Exam-II_Score_Sheet-Masters.pdf), [D](https://billiarduniversity.org/documents/BU_Exam-II_Score_Sheet-Doctorate.pdf).

The ten drills are the same at each level; layouts and counts change. Page numbers are the same in all three PDFs. Links below go to the Masters version.

| Drill | What the player does | Attempts and scoring | Max B / M / D | Shape |
| --- | --- | --- | --- | --- |
| [S1 Line of balls](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=1) | Run a line of balls up the table's center in number order, any pocket | Two tries, best counts; balls before a miss, scratch or disturbed ball | 4 / 7 / 10 | Rack-scored |
| [S2 Rail cuts](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=2) | Clear balls spread along the rails, plus one at center, in any order | As S1; no combinations | 7 / 11 / 15 | Rack-scored |
| [S3 9-ball patterns](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=3) | Run three fixed layouts in rotation from ball in hand | One try each; add the two lowest | 10 / 12 / 14 | Rack-scored |
| [S4 8-ball patterns](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=6) | Run the stripes in any order, then the 8, on three layouts | As S3; touching obstacle balls is allowed | 10 / 12 / 14 | Rack-scored |
| [S5 Safety](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=9) | Hide the CB from the 1 ball behind a cluster | Two tries from each of 3 / 5 / 7 spots; cluster must stay on its paper target | 6 / 10 / 14 | N-of-M |
| [S6 Kicks](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=10) | Kick at listed balls off one rail; higher levels add two-rail (M, D) and three-rail (D) kicks | One try each; legal hit | 3 / 5 / 7 | N-of-M |
| [S7 Banks](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=11) | Cross-side banks (B, M) or cross-corner (D) | One try each; no scratch | 3 / 5 / 7 | N-of-M |
| [S8 Elevated cue](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=12) | Pocket balls with the CB frozen to a cushion or to an obstacle ball | One try each; no scratch | 3 / 5 / 7 | N-of-M |
| [S9 Jump or massé](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=13) | Jump or curve past an obstacle to a ball in the jaws (B, M); at D the CB itself must go in the pocket | Repeats of one shot; no obstacle contact | 3 / 5 / 7 | N-of-M |
| [S10 Break](https://billiarduniversity.org/documents/BU_Exam-II_Skills-Masters.pdf#page=14) | Three 9-ball breaks | Five yes/no points per break; the middle of the three scores counts | 5 / 5 / 5 | Rack-scored |

**Roll-up:** plain sum: 54, 77 or 100.

Details an implementation would get wrong:

- **S1, S2:** the score sheets skip the second try after a perfect first. The exam pages do not mention it.
- **S3, S4:** the roll-up is the two *lowest* of three, not the best. All three layouts must be recorded.
- **S3, Doctorate, layout 3:** the player must go three or four rails from the 6 to the 7 and from the 8 to the 9. Otherwise the run stops, though the ball just made counts.
- **S10:** the points are: no scratch; CB not driven to a cushion; CB center stays in the middle four-diamond zone throughout; at least one ball down; at least three balls down or above the head string. A scratch zeroes the break.

**Entry (inferred):**

| Part | Taps B / M / D |
| --- | --- |
| S1 to S4, one run count per try | 10 / 10 / 10 |
| S5 to S9, one yes/no per shot | 18 / 30 / 42 |
| S10, up to four toggles plus confirm, or one Scratch tap | up to 15 each |
| Whole exam | up to 43 / 55 / 67 |

**Metrics worth trending (inferred):** average run as a share of the maximum for S1 to S4, always per level and layout; clearance rate per layout. For S5 to S9, pool many sessions before showing any rate. For S10, chart the five flags separately: scratch rate and zone control say more than the median.

**Equipment:** a full set of balls, the paper frame (S5), a 9-ball rack (S10). S9 may need a jump cue and the room's permission (inferred). The setup sheet recommends stickers for positions used repeatedly, not for every layout, so S3 and S4 are set from the drawing by diamonds.

## 5. Exam III: Advanced Shots

Sources: [exam](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf), [score sheet](https://billiarduniversity.org/documents/BU_Exam-III_Score_Sheet.pdf).

Twenty-five shots in fixed order, no practice in between, up to three tries each. Success scores 4 on the first try, 2 on the second, 1 on the third. Maximum 100, plain sum. The try must be legal unless the shot says otherwise. A5 and A17 offer a choice of shot.

| Shots | Family | What decides success |
| --- | --- | --- |
| [A1](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=1) | Long spot shot | Ball pocketed |
| [A2](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=2) | Spot shot with a break-out | Pot plus contact with either of two balls |
| [A3](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=2), [A4](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=3) | Inside spin; power follow | Pot plus shape on the next ball |
| [A5](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=3) | Curve off a ball around an obstacle | Second ball pocketed; scratch allowed |
| [A6, A7](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=4), [A8](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=5) | Power draw: straight, off a side rail, with side | Pot plus shape; A8 also limits where the CB meets the rail |
| [A9](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=5) | Inside draw, length of the table | Pot, shape, and contact with a marker ball |
| [A10, A11](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=6) | Rail balls with follow or draw | Pot plus contact with either of two balls |
| [A12](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=7) | Thin cut down the rail | Ball pocketed |
| [A13](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=7), [A14](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=8) | Cross-table position, rail-first or with inside | Pot plus shape |
| [A15](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=8) | Three-rail kick | Ball pocketed |
| [A16, A17](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=9) | One-pocket shots: frozen combination, long bank | A16 reaches a marker ball before a cushion; A17 pocketed |
| [A18](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=10) | Hop off the cushion nose | Pot plus shape |
| [A19](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=10), [A20, A21](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=11) | Jumps, two of them with draw | Pot; A20 and A21 also need shape |
| [A22](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=12) | Hop off the cushion over two balls | Ball pocketed |
| [A23](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=12), [A24, A25](https://billiarduniversity.org/documents/BU_Exam-III_Advanced_Shots.pdf#page=13) | Massé: kick, large curve, after contact | A23, A24 pocketed, scratch allowed; A25 pot plus shape |

**Shape.** All 25 share one shape, and none of the four fits exactly. The nearest is **zone/target points**: a graded score per item, here 0, 1, 2 or 4 by which try worked. I would model it as "points per item".

**Entry:** one tap per shot (1st, 2nd, 3rd, None): 25 taps.

**The scoring problem.** Twelve shots (A3, A4, A6 to A9, A13, A14, A18, A20, A21, A25) need "shape" on the next ball. Only A9 adds an objective test, contact with a marker ball. The PDF does not define shape beyond the drawing and marker balls. Whether a BU video defines it is not verified. Alone, the shooter is the judge.

**Metrics worth trending (inferred):** first-try rate by family. The total is fine once or twice a year.

**Equipment and time:** up to six object balls for a shot; probably a jump cue; a room that tolerates jumps and massés (inferred). Time is not stated. With 25 setups I would expect an hour or more (inferred).

## 6. Table size

BU recommends 9-foot because the exams and ratings were designed for it. It allows 7- and 8-foot below the Doctorate. Everything below is inferred.

| Item | 9 ft | 8 ft | 7 ft | Why |
| --- | --- | --- | --- | --- |
| F1, F2, F4, F6, F7 | Yes | Yes | Yes | Placed by diamonds; shots get shorter |
| F3, F5, F8 | Yes | Easier | Clearly easier | The paper target stays letter-size while the table shrinks |
| S1 | Yes | Yes | Tight | Gaps are in ball widths, so the M and D lines run about 44 inches from the rail, past center on a 7-foot |
| S2 to S4 | Yes | Yes | Yes | Shorter shots, more crowding; D is officially 9-foot only |
| S5 | Yes | Yes | Yes | The cluster covers more of the table |
| S6 to S9 | Yes | Yes | Yes | Angles scale; distances shrink |
| S10 | Yes | Yes | Yes | The zone scales with the table |
| Exam III | Yes | Yes | Cramped | Power draw and follow lose most of their difficulty |

Results on different sizes are different series. Filter by size; do not merge.

## 7. How much a single score means

My arithmetic, not BU's.

**Progressive drills.** I computed the exact score distribution for players whose success rate falls evenly from position 1 to position 7:

| Success rate, position 1 to 7 | Average score | Standard deviation |
| --- | --- | --- |
| 80% to 20% | 4.1 | 1.6 |
| 90% to 30% | 5.0 | 1.7 |
| 95% to 50% | 6.7 | 2.0 |
| 98% to 70% | 8.6 | 1.7 |

The same player will often score 5 one day and 8 the next. One F1 to F5 result is weak evidence; a rolling average of five or more is usable. The cap also hides improvement at the top, which is what the pro version fixes.

**N-of-M drills.** Standard deviation at a 50% success rate: 0.9 on 3 tries, 1.3 on 7, 2.2 on 20. A Bachelors S6 going from 1 of 3 to 2 of 3 means nothing. F7 and F8, at 20 tries, carry some signal per session.

**For the app:** show a rolling average with the raw points behind it, and do not congratulate or warn on a single result.

## 8. Reuse and the BU name

**What I read**

- I found **no** copyright, licence, trademark or reuse statement on the [home](https://billiarduniversity.org/), [about](https://billiarduniversity.org/about/), [contact](https://billiarduniversity.org/contact/), [privacy](https://billiarduniversity.org/privacy-policy/), exams or ratings pages. The web pages were read through a summarising tool.
- A text search of the PDFs cited here found none either. Wording inside images could be missed.
- The exams page offers the exams free and sells a printed drill book at cost.
- The exams page links third-party scoring apps. None of the three pages I opened states a permission or affiliation:
  - [Billiard University Exams](https://apps.apple.com/us/app/billiard-university-exams/id6445834350): paid iPhone app, Exams I and II.
  - [iTrackBilliards](https://apps.apple.com/us/app/itrackbilliards/id6466347427): free; Exams I and II, pro version, per-drill charts.
  - [JP's BU Challenge](https://jphilp.com/bu-challenge/): free web app, all ten exams, shot-by-shot entry. It calls itself unofficial and credits BU and Dr. Alciatore.

**What I infer (not legal advice)**

- Free to download is not a licence to republish. With no statement, assume rights are reserved.
- BU linking to these apps suggests it tolerates scoring tools. It does not show that anyone was given permission.
- Lowest-risk course: neutral drill names, our own words and drawings, a link to the BU PDF, and no BU logo, "BU score" or diploma wording until BU agrees. Fixed layouts (S3, S4, Exam III) are the most clearly authored content, so link to them rather than redraw them.
- One email settles it. The contact page gives DrDave@BilliardUniversity.org.

## 9. Recommendation

| Item | Verdict | Reason |
| --- | --- | --- |
| F1 to F5 | **Record routinely** | One tap a shot; the app runs the ladder; short |
| F7, F8 | **Record routinely** | 20 attempts; per-target rates guide practice |
| F6 | Routine, as part of Exam I | Quick; weak alone |
| Exam I, full | **Monthly benchmark** | 100 taps, 40 to 60 minutes |
| S1, S2 | **Record routinely** | One number per run; simple setup |
| S3, S4 | Routine if the player will set them up | One number per run; three layouts to place |
| S5 | Occasional | Cluster must be rebuilt whenever it is disturbed |
| S6, S7, S8 | One-off, or pool over time | 3 to 7 attempts |
| S9 | One-off | Equipment and room rules |
| S10 | Occasional | Five judgements per break, one about the whole CB path; fiddliest entry here |
| Exam II, full | Two to four times a year | Level-dependent total |
| Exam III | **One-off** | Self-judged shape, slow setup |

**Too fiddly on a phone:** S10 as written. A reduced form (scratch, balls down, CB in zone) would be practical, but it is our drill, not BU's. Recording the exact CB resting point anywhere is also not worth it; BU never asks for it.

**What the result model needs (inferred)**

- Three shapes cover the recommended set: progressive level (F1 to F5), N-of-M with a named sub-target (F6 to F8, S5 to S9) and run count per layout (S1 to S4). Points-per-item is needed only for Exam III; flags-per-rack only for S10.
- Keep roll-up rules in the drill definition: last position plus bonus, sum, best of two, two lowest of three, median.
- Store raw attempts and derive scores, so capped and pro totals both come from the same data.
- Store with each result: drill and rule version, exam level, table size, date, and whether it was part of a full exam.
- These results are not Ninety-Nine games and should not touch game statistics or ratings.

## 10. Gaps

- The exam videos were not watched. They may settle "shape" and scratches in F5, F7 and F8, where the pages are silent.
- BU's score-sheet [spreadsheet](https://billiarduniversity.org/documents/BU_scoresheets_and_logs_spreadsheet.xlsx) was not opened.
- Per-drill times and Exam III time: not stated in what I read.
- The third-party apps were not run; their features come from their own pages.
- `drdavepoolinfo.com`, `billiards.colostate.edu` and `drdavebilliards.com` were not requested. They had already refused automated access, so any reuse terms there are not verified.
- Nothing I requested refused access.

## 11. Open questions for the owner

1. Which table sizes do you practise on? This decides whether the Doctorate layouts matter and how results are grouped.
2. Do you want a BU score, or just the drills? A BU score needs the full rules, level logic and probably permission.
3. Will you write to Dr. Alciatore, or should we use neutral names and our own drawings from the start?
4. JP's BU Challenge already scores all ten exams for free. Is the gain having practice beside your Ninety-Nine history? If not, linking to it is cheaper.
5. Will you use a paper target and stickers in your usual room? Without them, F3, F5 and F8 lose accuracy.
6. Is a second tap on misses (pot or position) acceptable at the table?
7. Should practice results be private, or visible to friends like game scores?
