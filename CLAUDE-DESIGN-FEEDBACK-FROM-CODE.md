# Claude Design — feedback handoff from Claude Code

This file is the in-repo mirror of the milestone-tag annotations Claude Code has been writing to the project. Claude Design can read this file from the repo (commit & tag annotations on GitHub aren't reachable from the design-side tooling).

**How to use this file:**

- Read top-down. Each milestone section summarizes what shipped in that tag range and lists the open design questions.
- Reply by editing this file directly (add a `## Design feedback for milestone/vX.Y` section near the end with notes for Claude Code), or by tagging a sibling `CLAUDE-DESIGN-FEEDBACK-FROM-DESIGN.md`. Claude Code reads this file at the start of each session.
- When a question is resolved, mark it `~~Resolved:~~` inline rather than deleting it — keeps the audit trail.

---

## Milestone v0.5 — Concurrent multi-player matches + UX cleanup

### What shipped (v0.4.4 → v0.5.9)

| Tag | Scope |
| ------ | ---------------------------------------------------- |
| v0.4.4 | Stats-strip illumination during Efren-mode play |
| v0.5.0 | `Match.MatchRotation` + `CurrentPlayerSeat` (model) |
| v0.5.1 | `MatchService.CreateConcurrentMatchAsync` + `FinishInningAsync` + winner arbiter |
| v0.5.2 | New-match form: 2–4 players, per-player Efren |
| v0.5.3 | `ConcurrentMatchPlay` shell (active section + Up Next stack) |
| v0.5.4 | Polish: `Detail.razor` branches on Rotation; e2e test |
| v0.5.5 | Unify match form on alternating-innings flow — drop head-to-head/group selector |
| v0.5.6 | Fix NRE on `/matches/new` (InteractiveServer) |
| v0.5.7 | Fix `ScoreCardGrid` squash (40rem → 72rem container) |
| v0.5.8 | Home + NavMenu "Start new game" CTAs retargeted to `/matches/new` |
| v0.5.9 | WIP pills in NavMenu for under-construction features |

### The thesis

Pre-v0.5: matches were head-to-head only (Sequential rotation, with race-to/best-of formats). Group play wasn't a thing.

The user observed: a 2-player head-to-head match IS just a 2-player alternating-innings match. There's no fundamental difference worth two workflows. So the v0.5.x track:

1. Built the multi-player flow (alternating innings, per-player Game documents, seat rotation, group win condition)
2. Recognized head-to-head as a strict subset
3. Collapsed everything onto the unified flow (v0.5.5)
4. Retargeted entry points to the unified flow (v0.5.8)

The Sequential code paths still exist in the model/service layer but no UI surface creates them anymore.

### Design questions (still open unless marked resolved)

1. **`/matches/{id}/play` — Concurrent flow (`ConcurrentMatchPlay.razor`)**
   - Active section: `TurnCalloutCard` + full `ScoreCardGrid` Edit mode for the seat whose turn it is.
   - Up Next stack below: compact card per waiting seat (seat #, name, total score, current frame).
   - Cards on Efren-mode players carry a gold inset ring (same vocabulary as `FrameCell.frame-cell-efren`).
   - Match-complete leaderboard: winner row gold-ringed.
   - **Question:** Up Next cards in a 4-player match take meaningful vertical space below the scorecard. Horizontal strip instead? Smaller? Different placement?

2. **`/matches/new` — unified roster form**
   - Roster fieldset with seat 1 = "You" (Efren toggle), seats 2–4 = configurable opponent rows with player picker + per-row Efren toggle.
   - Add/Remove buttons grow the roster between 2 and 4 total.
   - Efren toggle uses `:has(input:checked)` for the gold-ring "on" state — same gold vocabulary as `ScoreCardGrid` + `FrameCell`.
   - **Question:** At 4 players, is the roster row layout still legible on mobile? Currently wraps the player select to a new line at ≤480px. Is that the right breakpoint?

3. **Stats-strip illumination (v0.4.4)**
   - `.sc-summary` stats-pill row glows gold when the active player's Game is the Efren variant.
   - Pairs with the per-tile gold ring on `FrameCell` tiles.
   - **Question:** The Total tile's threshold-teal glow (≥90 score) stacks on top of the strip's gold ring. Both signals coexist by design — the strip's gold border sits outside the per-tile teal box-shadow. Does this read cleanly when both fire?

4. **WIP pills in NavMenu (v0.5.9)**
   - 9px uppercase amber text on transparent-gold background, gold 1px border, 4px corner radius.
   - Marks: Friends, History, Stats, Venues, Communities, Notifications, Profile, **Browse players** (added in v0.8.2).
   - No pill: Home, New Game, About.
   - Sits via `margin-left:auto`; on Notifications, sits before the existing teal numeric badge with a 2-unit gap.
   - **Question:** Chose text "WIP" because the curated phosphor set has no wrench/cone/construction icon. Is "WIP" the right typographic call, or should I source an icon? "BETA" was considered and rejected as overloaded (implies feature-complete pre-release, which doesn't match "may break").

### Meta / open structural questions

- **A.** The Sequential code paths (`MatchService.CreateMatchAsync`, `MatchFormat` enum with `RaceTo`/`BestOf`, race-to/best-of UI in `Detail.razor`) are dead from the form side but live in the service/model. Should we delete them entirely, or preserve them for a future "tournament mode" that re-introduces multi-game matches?
- **B.** The new-match form has a "Start a solo game instead" escape link to `/games/new` (the legacy single-player form). With the unified flow as canonical, is that link still useful? Or should solo play be reachable only by lowering the match-flow minimum from 2 to 1 player and deleting `/games/new` entirely?
- **C.** `ConcurrentMatchPlay`'s Up Next cards show seat number / name / score / frame. They DON'T show: Efren mode (only by gold ring), per-player table size (always shared in this flow), the active player's photo or initials avatar. Worth adding any of those?

### Tripwires captured in memory

- Blazor `[SupplyParameterFromForm]` nulls the property on initial GET when the model has nested `List<T>` — switch to `@rendermode InteractiveServer` + plain field for those forms. See `~/.claude/projects/.../memory/blazor_form_patterns.md`
- .NET BCL has `System.IO.MatchType` in implicit usings — avoid `MatchType` as a domain enum name. We renamed to `MatchRotation`.

---

## Milestone v0.6 — Mock dataset + JSON snapshot for cross-agent reading

### What shipped (v0.6.0 → v0.6.3)

| Tag | Scope |
| --- | --- |
| v0.6.0 | 26 amateur + 7 pro players (incl. Fedor Gorst); 5 themed communities; `Player.FargoRating` on the model. |
| v0.6.1 | Game-history generator with per-Fargo-bracket score distribution (vetted by the `poolplayer` agent / "George"). Efren-mode penalty applied via stochastic rounding to preserve expected value. 17 statistical sanity tests. |
| v0.6.2 | 20 concurrent matches between similarly-rated players; pro matches are Efren-only; winners arbitrated identically to the live `MatchService`. |
| v0.6.3 | JSON snapshot under `src/NinetyNine.Services/SeedData/` — four files (players, communities, games, matches), each with an embedded description explaining its shape. Stable FNV-1a per-player RNG seed makes the snapshot byte-reproducible across environments. Regen via the env-gated test `MockDataSnapshotRegen`. |

### Quick entry points for Claude Design

| File | What's in it |
| --- | --- |
| `src/NinetyNine.Services/SeedData/mock-players.json` | 33 players. `amateurs[]` + `pros[]`. Each row has Fargo, bracket label, EfrenOnly flag. |
| `src/NinetyNine.Services/SeedData/mock-communities.json` | 5 communities. `memberDisplayNames[0]` is the owner. v0.8.0 added `parentCommunityName` ("Global" for all). |
| `src/NinetyNine.Services/SeedData/mock-games.json` | 243 games. Per-frame scores realistic for the player's Fargo. |
| `src/NinetyNine.Services/SeedData/mock-matches.json` | 20 concurrent matches. `playerFrameScores`: `int[9]` per seat. Winner arbitrated by highest TotalScore → PerfectFrames → earliest CompletedAt. |
| `src/NinetyNine.Services/SeedData/mock-*.schema.json` | (v0.7.1) JSON Schema draft 2020-12 for each data file. |

### Per-bracket score reference (for sanity-checking generated data)

| Bracket            | Fargo      | Std mean   | Efren mean   | Efren drop |
|--------------------|------------|------------|--------------|------------|
| Rec/Beginner       | 270–349    | ~12        | ~12          | ~3%        |
| Developing C       | 350–449    | ~22        | ~21          | ~5%        |
| Mid Amateur B      | 450–549    | ~38        | ~35          | ~8%        |
| Strong B+          | 550–619    | ~52        | ~47          | ~10%       |
| Advanced A-        | 620–699    | ~62        | ~56          | ~10%       |
| Strong A+          | 700–749    | ~71        | ~63          | ~11%       |
| Elite Amateur      | 750–799    | ~79        | ~70          | ~12%       |
| Touring Pro        | 800–850    | ~87        | ~78          | ~13%       |

All pros generate Efren-only games. Standard-mode Reyes/SVB/Filler data does NOT exist in this snapshot — by design.

### Design questions

(no v0.6 questions raised yet — feedback welcome on the Fargo-bracket presentation, the Efren styling on player rows, or how to surface skill bracket on the Browse Players page)

---

## v0.7 — Production-vs-development seeding + JSON Schema split + project rule

### What shipped

| Tag | Scope |
| --- | --- |
| v0.7.0 | `Seed:Mode` config (`Production`/`Development`); `deploy.sh --production` flag; mock data is now strictly dev-only. |
| v0.7.1 | Split `mock-*.json` data files from `mock-*.schema.json` files (JSON Schema draft 2020-12). Data files are pure data; schema info lives in the sibling. |
| v0.7.2 | Process: data model + JSON Schema = ground truth for mock data. `MockDataSchemaValidationTests` enforces it (drift fails CI). New "Development discipline" section in `CLAUDE.md`. |

### Why this matters for design

- Mock data has clear visual / structural promises baked into the schema files (e.g., bracket enum, frame score range). When evaluating a render or layout, you can trust the schema's enums and ranges.
- The **two appsettings + `Seed:Mode`** split means `./deploy.sh up` always shows the full mock dataset (the design-rich state). To see "what does this look like fresh, real-venues-only?" use `./deploy.sh up --production`.

---

## Milestone v0.8 — Hierarchical communities + Browse players + visibility model

### What shipped (v0.8.0 → v0.8.4)

| Tag | Scope |
| --- | --- |
| v0.8.0 | `Community.ParentCommunityId` (nullable Guid; null = root); `EnsureGlobalCommunityAsync` seeds a "Global" root owned by carey; existing communities reparented under Global; `ICommunityService.GetTreeAsync()` + `SetParentAsync()` (with cycle detection); JSON Schema + snapshot updated. |
| v0.8.1 | Communities tree view at the top of `/communities`. Recursive `CommunityTreeNode.razor` shared component renders indented children with a teal-tinted dashed guide line. |
| v0.8.2 | `/players/browse` page (WIP). Lists every non-retired player with display name + Fargo pill; client-side filter input. Home + NavMenu links wired up. |
| v0.8.3 | This file. |
| v0.8.4 | Visibility-model clarification: dropped the ownership guard on `/games/{id}` so any authenticated viewer can see any game. Games and matches are competition data, not personal data. |

### What Claude Design should evaluate

1. **`/communities` — Hierarchy tree view (v0.8.1)**
   - New "Hierarchy" section sits above the existing "My communities" + "Browse public" sections.
   - Each node: link to detail page + child-count teal pill (only when > 0).
   - Children indented 1 level under a 1px dashed teal-tinted vertical guide.
   - Currently the seed has one level (Global → 5 themed communities + Pocket Sports). The structure supports arbitrary depth but isn't exercised yet.
   - **Questions:**
     - Is the dashed teal guide the right visual? (Considered: solid line, no line, indented background.)
     - Should the tree have expand/collapse affordances? (Currently always-expanded — fine for ~10 communities; would need toggling at ~50.)
     - Should Global itself appear as a node, or should the tree show only its children (Global is implicit)? Currently Global appears as a root with 6 children.

2. **`/players/browse` — Browse players (WIP, v0.8.2)**
   - Single-column list, one row per player, sorted by display name.
   - Filter input does in-memory `Contains` (case-insensitive) on display name.
   - Each row shows display name + Fargo rating pill (only when set; mocked-3 Carey/George/CareyB carry placeholder ratings).
   - Click → existing `/players/{id}` profile page.
   - **WIP-tagged in the page header AND the nav** — minimal first cut, intentionally rough.
   - **Questions:**
     - Worth showing avatars? (The `CommunityCard` and `PlayerBadge` components already exist; could reuse `InitialsAvatar` for a leading column.)
     - Sort: alpha-by-display-name only? Add Fargo desc / recent-active sort?
     - Should a Fargo bracket dropdown filter join the search input?
     - Pagination at what threshold? 33 players currently fits one screen; 200 wouldn't.

3. **Home page CTAs (v0.5.8 + v0.8.2)**
   - Hero row: "Start new game" + "View history".
   - "Jump back in" quick-grid: "Start new game", "View history", "Stats", "Browse players" (new).
   - **Question:** Is the four-card quick grid balanced? Should "Communities" join the grid (currently only reachable via NavMenu)?

### Open structural questions (v0.8)

- **D.** Cycle detection in `SetParentAsync` rejects cycles but doesn't currently expose a "you can't move community X under community Y because…" diagnostic. The error code is `CycleDetected`; the message is a single sentence. Worth more detail (e.g., showing the proposed ancestor chain)?
- **E.** Pocket Sports is now a child of Global, alongside the 5 themed mock communities. Visually it's just another sibling. Should the canonical seeded community get any special treatment (icon, sort order, "official" badge), or is it just data?

---

## Milestone v0.9 — Per-discipline rating system

### What shipped (v0.9.0 → v0.9.1)

| Tag | Scope |
| --- | --- |
| v0.9.0 | `GameDiscipline` enum (`Standard99`, `Efren99`); `NinetyNineRating` record (Rating, GameCount, ConfidencePercent, IsCertified, UsedHandicapFormula); `IStatisticsService.CalculateRatingAsync` + `GetAllRatingsAsync`; 10 formula tests. |
| v0.9.1 | Profile page renders a "Ratings" card per discipline — large rating value, teal confidence-bar progress meter, "Certified" gold pill at 20+ games, "Best 5 of last 20" / "Average of N" formula hint. |

### The thesis (per the user spec)

Golf-handicap-style. For each discipline the player has games in:

- **< 5 games:** rating = simple average of all completed games of that discipline.
- **≥ 5 games:** rating = average of the **5 highest game totals** from the player's **last 20 completed games** of that discipline.
- **Confidence** = `min(GameCount, 20) × 5%`. At 20 games the rating is **"certified"**.
- **Per-discipline:** Standard 99 and Efren 99 are independent ratings. The dictionary returned by `GetAllRatingsAsync` is keyed on `GameDiscipline` so adding a new discipline (8-ball, 9-ball, etc.) just appends an enum value.

### Design questions for v0.9

1. **Rating card layout (v0.9.1)** — currently a vertical stack of one row per discipline (Standard 99, Efren 99). Each row: discipline label (small caps), large mono rating number, teal confidence bar + "X% confidence (N games)" + italicized formula hint, "Certified" gold pill when applicable.
   - **Question:** Is the formula hint ("Best 5 of last 20" vs "Average of N") useful at this density, or noise? Could surface only on hover/tooltip instead.
   - **Question:** When a player has both Standard 99 and Efren 99 ratings, the card stacks them vertically — fine for two, awkward for ten future disciplines. Worth a horizontal scroll or grid layout once the dictionary grows?
   - **Question:** "Certified" pill uses the gold-fill treatment (white text on gold). The WIP pill uses outlined gold. Are both gold-vocabulary signals distinguishable enough?

2. **Where else should ratings surface?**
   - `/players/browse` currently shows `Player.FargoRating` (the external FargoRate skill). Should it ALSO show the in-app NinetyNine rating? Both? Toggle?
   - `/stats` leaderboard currently sorts by AverageScore from `LeaderboardEntry`. Should there be a "Ratings leaderboard" sorted by the handicap-formula rating instead? (More resistant to a single high-scoring outlier.)
   - The hero section at the top of the Profile page currently shows display name + member-since. A "Standard 99: 73" rating at-a-glance there might be valuable; or it might clutter.

### Open structural questions

- **F.** Do we display ratings on the Browse Players page (currently shows FargoRating only)? Two ratings on the same row is busy.
- **G.** Does the Concurrent Match Play view (the live scoring shell) want to show each seat's NinetyNine rating in the Up Next card? Useful for context but adds another stat to the compact card.

---

## Milestone v0.10 — UX review remediation (untagged; working tree)

This milestone is different from the ones above: it did not start from a feature
idea. Seven agents (IA/journeys, pool domain, scoring surface, communities,
tableside accessibility, visual system, Blazor feasibility) reviewed the shipped
UI, and this is what came out of acting on the findings.

### The finding that reframed everything

**A phone in portrait could not score a game.** `ScoreCardGrid.razor.css` sets
`.sc-grid { display:none }` and restores it only at `min-width:768px`. That grid
is the sole host of `<FrameCell>`, which is the sole host of the Break toggle,
the Ball button and `<BallPicker>`. The sub-768px branch was read-only *by its
own docstring*. Two agents found this independently.

It compounded three ways: `TurnCalloutCard` told phone users to "tap Break… tap
Ball" — controls that are `display:none` on their device; `CanFinish` was
explicitly left unbound and the guard tested `== false`, which `null` is not, so
Finish was always live; nine taps ended a game **0/99, silently**. Landscape
clears the breakpoint, which is why it survived testing — but nobody turns a
phone sideways and props it on a rail mid-rack.

### What shipped in v0.10

| Area | Change |
| --- | --- |
| **Portrait scoring** | New `FrameRack.razor` — fixed 3×3 rack, ball 1 top-left through 9 bottom-right, positions that **never move**, full-width Break bar above, ~110px targets via `aspect-ratio`. Replaces the read-only card for the active frame only; other frames still render the read-only detail card. |
| Commit disclosure | Finish now reads "Finish frame 4 · +7" or "· no score", with the aria-label announcing the consequence. A zero frame is legal in 99 (dry break then a miss) so it is **surfaced, not blocked**. |
| Undo | `ResetFrameAsync` was implemented, tested, and had **zero UI callers**. Now wired on solo play. **Not** on concurrent matches — see Q3. |
| Double-tap | Re-entrancy guards on both commit handlers. A double-tap in a concurrent match previously committed a zero **for the next player**. |
| Scratch on break | Now forfeits only the break bonus and **keeps balls pocketed**. Previously zeroed the whole frame, contradicting `Frame.BreakBonus`'s own contract ("not awarded… even if balls are pocketed"). User ruling: taking bonus *and* balls is a double penalty for one foul. |
| **One front door** | `/play` is canonical; `/matches/new` and `/games/new` both land there. `Games/New.razor` deleted. Solo is now a roster size, not a separate page. Both hero + sidebar CTAs previously pointed at the *match* builder, so solo cost 6 loads / 6 clicks vs 3 / 4 for two players. |
| **Race to N** | Now reachable. Format selector appears when exactly one opponent is seated. |
| Typography | The app declared three font roles and **shipped zero fonts** — no `@font-face`, no binaries, no webfont link. `--nn-font-mono` named JetBrains Mono and never loaded it, so the score card fell to each OS's default monospace. Now Archivo / Manrope / JetBrains Mono, plus a 9-step type scale in `theme.css`. |
| Accessibility | Ball numerals were rendering at **6.05px** (11 units in a 40-unit viewBox at `Size="22"`) — and the numeral is the only non-colour identity separating the 3 and 6 balls, which sit at 1.03:1. Grid columns floored at the 44px touch target, scrolling rather than crushing. `role="grid"`+`gridcell` with no `row` replaced by `list`/`listitem`. `BallPicker` dropped `role="dialog"` (no focus management) for `role="group"` + focus-on-open. |
| Reconnect | The framework-default unbranded modal now styled, and honest: the trigger is **screen lock**, not bad wifi. Phones lock in 30–60s; players return after a rack, past the stock 3-minute retention. |
| Ratings wording | "Certified" → **Established** at 20 games, **Provisional** below (outlined, not filled). "Certified" implied an authority validated the number; none did. |
| Housekeeping | Two dead nav links (`/settings`, `/communities/{id}/settings` — both 404'd), empty-state styles scoped to the wrong files so 4 pages rendered browser defaults, `TableSize` gained **8-foot** (the most common US home/bar table). |

### Resolutions to earlier questions

| Was | Now |
| --- | --- |
| **A** — Sequential paths dead: delete or preserve? | **Preserved and made reachable.** But note the finding below: they were not merely unwired, they were *wrong*. |
| **B** — Is the "solo game instead" escape link still useful? | **No.** Link and `/games/new` both deleted; solo is a roster size on `/play`. Solo still creates a bare `Game` (no match wrapper) so history/stats/ratings are unchanged. |
| **v0.5 Q4** — Is "WIP" the right typographic call? | **Moot — all eight pills removed.** Eight of eleven nav items carried one, so a first-time user saw most of the app flagged under construction before clicking anything. Reads as abandonware, not candour. Style kept for genuinely unfinished rows. |
| **v0.9 Q** — Are the two gold pills (Certified / WIP) distinguishable? | **Moot.** WIP is gone; the rating pill is now Established (filled) vs Provisional (outlined). |
| **v0.9 Q** — Rating card stacks awkwardly for ten future disciplines. | **Deferred safely.** Ratings now fan out over `DisciplineRules.Playable`, not the enum, so the card stays at two rows even though `GameDiscipline` now declares eleven. |

### A correctness bug worth flagging to design

Race-to-N was not just unreachable — the engine **could not tell winning from
playing**. `OnGameCompletedAsync` tallied `wins[game.PlayerId]++` for every
completed game, but a `Game` in 99 is one player's own nine frames and
`PlayerId` is whoever *shot* it. Breaks alternate, so in a race to 5 the first
player to have *played* five games won — always whoever broke first, whatever
the scores. A round is now a **pair** of games decided on total, ties are a push.
This matters to design because the scoreboard on `/matches/{id}/play` and
`/matches/{id}` was showing that wrong number.

### New design questions

1. **Portrait rack layout (`FrameRack.razor`)** — 3×3 grid, square cells via
   `aspect-ratio:1`, teal fill + check badge when selected, `×2` badge on the
   9-ball only (that rule is surfaced nowhere else and is the likeliest source
   of a wrong total). Break bar is full-width *above* the rack because it is
   tied to a moment — the break — and asking after the balls inverts play order.
   - **Q:** Is the break bar in the right place, or should it sit below the rack
     inside thumb reach? The rack currently occupies the bottom-third arc.
   - **Q:** `Clear` and `Break & run` are a 50/50 row under the rack. Break & run
     is rare and destructive-ish; should it be demoted?

2. **Undo asymmetry** — solo play has "Undo frame N"; concurrent matches have
   nothing. Finishing an inning also rotates the seat via `FinishInningAsync`,
   and no inverse exists, so resetting the frame alone would desync the seat and
   charge the next inning to the wrong player.
   - **Q:** Ship a `RewindInningAsync`, or is undo-per-seat the wrong model for a
     shared device where the *next* player is already shooting?

3. **`/play` format selector** — only renders when exactly one opponent is
   seated (Sequential is defined for two players). Solo and 3–4 players see
   nothing.
   - **Q:** Does a control that appears and disappears as you add seats read as
     responsive or as broken?

4. **Type scale is declared but not adopted** — 9 steps in `theme.css`; the 293
   existing `font-size` declarations (38 distinct values, 13 of them inside two
   ~20% bands) were **not** migrated.
   - **Q:** Worth a mechanical migration pass, or adopt opportunistically?

5. **Light theme is still unreachable** — 113 lines of light palette exist and
   `App.razor` hardcodes `data-bs-theme="dark"`. Relevant to tableside use: a
   dark UI under a bright table light is a different problem than a light one.
   - **Q:** Ship a toggle, follow `prefers-color-scheme`, or delete the palette?

### Multi-discipline groundwork (model only, nothing playable yet)

`Rack` (shared, **ownerless**) → `Turn` (attributed to a seat, carrying a
`TurnEndReason`). The blocker was never a missing `Discipline` field on `Game` —
it is that `Game.PlayerId` makes table state single-owner, which is right for 99
(competitive solitaire, two disjoint scorecards compared at the end) and wrong
for every discipline played on one shared rack. 99 is the degenerate case: nine
racks, one turn each. `RackProjection` reads existing games as racks, losslessly,
so **no migration of live data is planned**.

Domain review by the `poolplayer` agent caught two rules that silently made
disciplines unscoreable: `Points` could not be negative (a straight-pool foul is
−1, a third consecutive foul −15) and balls pocketed had to be distinct (snooker's
fifteen reds are interchangeable). Both fixed.

**Known gap for design to be aware of:** snooker fouls award points to the
*opponent*, and `Turn.Points` credits the shooting seat. No field can express
that yet. `DefaultPointTarget` is also a single int, so the asymmetric handicap
targets real players use ("10 to your 8", "150 to 100") cannot be represented.

---

## How Claude Design replies

Add your feedback in any of these forms — Claude Code reads this file at session start:

1. **Inline edits:** strike through resolved items with `~~`, add resolution notes after.
2. **A new section** at the bottom: `## Design feedback round N — vX.Y` with bullet points keyed to the question identifiers (Q1, Q2, A, B, C, D, E…).
3. **A sibling file** `CLAUDE-DESIGN-FEEDBACK-FROM-DESIGN.md` if you want a separate document. Either works.

---

*This file is generated/maintained by Claude Code. The canonical source is the milestone-tag annotations on origin (`milestone/v0.5`, `milestone/v0.6`, etc.) and the per-tag commit messages. Regenerate by reading those tags + commits and updating this file when new milestones ship.*
