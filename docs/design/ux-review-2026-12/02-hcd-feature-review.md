# NinetyNine — HCD feature review (2026-12-12)

Author: HCD lead, four-person review. Scope: every user-facing feature; priority is the owner's solo practice session on a phone at the table, then on a laptop beside it. Review only; nothing under `src/` or `tests/` was edited.

## 0. Method, and what is and is not verified

- Read in full: `Home`, `Games/Play`, `Games/List`, `Games/Details`, `Matches/NewMatch`, `Layout/NavMenu`, `Layout/Sidebar`, `Layout/MainLayout`, `App.razor`, `TurnCalloutCard`, `FrameRack`, `ScoreCardGrid`, `Venues/List`, `Venues/Edit` (save path), `VenueService`. Read partially: `MyStats` (first 260 of 502 lines), `Profile` (matches card), `Matches/Play` (first 80 lines).
- **Not read in depth: `Friends/Index`, `Communities/*`, `Settings/*`, `Login`, `Register`, `Notifications`, `Players/Browse`, `Players/EditProfile`, `Stats/Leaderboard`, `Matches/ConcurrentMatchPlay`, `About`.** Findings for those areas are limited to routing, render mode and what the nav and cross-links imply. They need a second pass.
- Screenshots: 44 PNGs captured to `/fast/source/repos/NinetyNine/screenshots/review/hcd/` (`p-*` = 390x844, `d-*` = 1280x900) for 22 routes the existing set misses. I confirmed they were captured and are non-trivial in size, and that `p-profile.png` differs from `p-login.png` by hash (so the cookie worked). **I did not open each one visually.** Visual claims below cite only the pre-existing `screenshots/current/*` files that I did look at (`06-phone-scoring.png`, `02-phone-play.png`).
- **Nothing was driven interactively.** Tap counts and page loads are derived from code. Phone-lock recovery is derived from `App.razor` and `reconnect-ui.js`, not observed on a device. I did not test a real phone, a real lock, or a real dropped circuit.
- Not verified at runtime because I would have had to mutate data: the venue authorisation defect (H10), whether `VenueRepository.UpdateAsync` replaces the whole document, and whether a `CircuitOptions` override exists outside `Program.cs` (grep of `Program.cs` found none).

Premise correction before the findings: `CLAUDE.md` says "static SSR by default... four pages interactive". That is incomplete in a way that matters for the journey. `Sidebar` is `@rendermode InteractiveServer` (`Components/Layout/Sidebar.razor:1`) and is in `MainLayout` on every page, so **every page holds a SignalR circuit**, including the "static" ones. A locked phone therefore drops a circuit on `/games` as well as on the scoring page, and the hamburger is dead whenever the circuit is down (the same failure mode as DEF-012).

## 1. Feature inventory

Render mode "SSR" = no `@rendermode` on the page; note that `Sidebar` is interactive on all of them. Routes from `@page` directives.

| Feature | Route | Render | Serves | State |
| --- | --- | --- | --- | --- |
| Landing / home | `/` | SSR | Everyone | Rough: marketing hero for returning users; no Resume (`Home.razor:142-178`) |
| Sign in / register | `/login`, `/register` | SSR | Everyone | Works; recovery flows below do not |
| Forgot / reset / verify / resend | `/forgot-password`, `/reset-password`, `/verify-email`, `/resend-verification` | SSR | Everyone | Dead-end in production (no email; known, backlogged) |
| Start playing (solo, H2H, group) | `/play`, `/matches/new`, `/games/new` | **Interactive** | All players | Works; rough for solo (H5) |
| Solo scoring | `/games/{id}/play` | **Interactive** | Solo practiser | Works; rough (H1-H4, H19) |
| Game detail (read-only card + stats) | `/games/{id}` | SSR | Owner, any signed-in viewer | Works; no edit, no comparison (H6, H19) |
| Game history | `/games` | SSR | Owner | Rough: 50 cap, games only (H8) |
| Sequential match play (race/best-of) | `/matches/{id}/play` | SSR + POST forms | H2H pairs | Not reviewed in depth |
| Concurrent match play (2-4) | `/matches/{id}/play` (child component) | Interactive child | Groups | Not reviewed in depth |
| Match detail | `/matches/{id}` | SSR | Participants | Dead-end: no Continue link (H9) |
| My stats | `/stats/me` | SSR (POST filter form) | Owner | Rough (H7) |
| Leaderboard | `/stats` | SSR | Everyone | Not reviewed in depth |
| Venues list / add / edit / delete | `/venues`, `/venues/new`, `/venues/{id}/edit` | SSR | Everyone / signed in | **Broken authorisation (H10)** |
| Profile (self / other, viewer-gated) | `/players/me`, `/players/{id}` | SSR | Everyone | Works; matches only here (H9) |
| Edit profile / avatar / audience | `/players/me/edit` | SSR | Owner | Not reviewed in depth |
| Browse players | `/players/browse` | SSR | Signed in | Not reviewed in depth |
| Friends, requests, invitations | `/friends` | SSR | Social users | Not reviewed in depth |
| Communities (index, new, detail, polls) | `/communities`, `/communities/new`, `/communities/{id}`, `/communities/{id}/polls/new` | SSR | Organisers, members | Not reviewed in depth (729-line `Detail`) |
| Notifications | `/notifications` | SSR (+ hub badge) | Social users | Not reviewed in depth |
| Settings: activity, delete account (3 pages) | `/settings/activity`, `/settings/delete`, `/settings/delete/confirm`, `/settings/delete/scheduled` | SSR | Owner | Not reviewed in depth; no nav entry |
| About | `/about` | SSR | Everyone | Works |
| Dev theme test | `/dev/theme-test` | SSR | Developer | Ships in the app; confirm it is excluded in Production (unverified) |
| Error | `/Error` | SSR | Everyone | n/a |

Shared components of consequence: `FrameRack` (phone rack), `FrameCell` + `BallPicker` (desktop), `TurnCalloutCard` (commit controls), `ScoreCardGrid` (both).

Divergence from earlier design material: `TurnCalloutCard.razor:5-8` still describes the v2 handoff layout (card above grid). It shipped that way, and on a phone that order is wrong (H1). The redesign docs were not re-read for this review; this divergence claim rests on the component's own comments.

## 2. Primary journey: a solo practice session

![Solo practice journey map](journey-solo-practice.svg)

Source: `journey-solo-practice.drawio`. Counts are the minimum with defaults, derived from code. "Load" = full document load (every `NavigateTo` to a new interactive page also opens a new circuit).

### Phone, signed in (cookie present)

| Step | What happens | Taps | Loads | Friction / loss risk |
| --- | --- | --- | --- | --- |
| J0 Arrive | Open app. Sign-in only if the cookie lapsed (cookie lifetime not verified). | 0 | 1 (`/`) | If signed out: password reset does not work in production (known). A forgotten password ends the session at the table. |
| J1 Find "start" | Home hero "Start new game" (`Home.razor:49`). No Resume. | 1 | 1 (`/play`) | Two in-progress games exist in the seeded `carey` history (`/games` list) with no surfacing. Starting a second one warns of nothing. |
| J2 Configure | Venue (required), table size (default 7 ft, hard-coded `NewMatch.razor:491`), Efren. | 2 (venue) + 1 (Start) minimum | 1 (`/games/{id}/play`) | Venue select sits below two hint paragraphs and a roster fieldset (`02-phone-play.png`); the Start button is off-screen at 844px. Nothing is remembered between sessions. A home or practice table is not a venue. |
| J3 Score 9 frames | Tap balls, optional break bar, **Finish** (above the rack). | roughly 3-6 per frame, 30-50 total | 0 | See H1-H3. `06-phone-scoring.png`: Finish and Scratch sit at the top, rack row 3 is already cropped by the footer, Clear and Break & run are off-screen. |
| J4 Finish frame 9 | In-place "Game Complete!" with final score only (`Play.razor:35-57`). | 1 | 0 | No Undo after frame 9. No frame breakdown, no comparison. |
| J5 Review | "View details" gives the read-only card, avg/frame, best frame, duration (`Details.razor:88-128`). | 1 | 1 | Nothing says whether 71 was good for him. |
| J6 Tomorrow | Open, Stats, History. | 2-3 | 2 | Stats are totals (`MyStats.razor`); History shows "3 weeks ago" with the absolute date only in a `title` attribute (`List.razor:83`, invisible on touch). |

Minimum to the first frame: **4 taps, 3 loads** from `/` (2 loads, 3 taps from a bookmarked `/play`). The code comment at `NewMatch.razor:6-12` records that this was 6/6 before consolidation; the consolidation worked.

### Interruption: phone lock and dropped connection

What the app does, from code:
1. Completed frames are persisted at each Finish (`Play.razor:347`). Good.
2. The **in-flight frame (balls and break bonus) lives only in component fields** (`Play.razor:153-160`). Circuit alive, state survives. Circuit evicted, state gone.
3. On reconnect the client shows a branded overlay (`App.razor:48-83`). Copy is honest: "Only the frame you are part-way through could be lost."
4. If the server discarded the circuit, state is `rejected`: the user must tap **Reload** (`reconnect-ui.js:15-37`); there is no auto-reload. Reload returns to `CurrentFrameNumber` with an empty buffer (`Play.razor:189-227`).
5. The code comment at `App.razor:39-44` says a phone locking "is the trigger in practice" and players return "well past the stock retention period". The app chose to disclose the loss rather than prevent it. For a 7-9 ball tap sequence that is the wrong trade (H3).
6. No Screen Wake Lock, no manifest, no service worker (grep of `Components` and `wwwroot` found none). Both Wake Lock and installable PWA require a secure context, and production is plain HTTP, so TLS is a precondition for fixing the lock problem at its root. That is the backlogged item; this review only notes where it surfaces.

## 3. Heuristic evaluation

Severity 0-4 (Nielsen). "N#" = Nielsen heuristic. Journey step in brackets.

| ID | Route / file:line | Finding | Heuristic | Sev |
| --- | --- | --- | --- | --- |
| H1 | `/games/{id}/play`; `Play.razor:102-126`, `TurnCalloutCard.razor:77-93`; `06-phone-scoring.png` | Commit controls render above the rack. After tapping balls in the lower half of the screen the thumb must travel to the top for Finish, and the rack's own Clear and Break & run fall below the fold. Wrong order for one-handed use with a cue in the other hand: input at the bottom, commit at the top, and the commit target is also the least reachable zone. [J3] | N7, N4, Fitts | 3 |
| H2 | `TurnCalloutCard.razor:77-83`; `Play.razor:322-329` | "Scratch break" is a full-width button adjacent to Finish and **commits the frame immediately** with no confirmation. A mis-tap writes a frame. Undo covers only the previous frame and only after the advance. [J3] | N5, N3 | 3 |
| H3 | `Play.razor:153-160`; `App.razor:39-44` | In-flight buffer is server-memory only. A locked phone is the stated common case. Reload is manual. The disclosure is good; the loss is avoidable by persisting the draft on each tap or in `sessionStorage`. [J3, interruption] | N5, N9 | 3 |
| H4 | `Home.razor:142-178`; `Sidebar`/`NavMenu`; `Play.razor:139` | No Resume anywhere except a row in History. Nav and home do not show an in-progress game. There is no abandon or delete for a game (none found in `Play.razor` or `Details.razor`), so test or aborted games accumulate as "In progress" and pollute counts (`MyStats` "Total Games" vs "Completed"). [J1, J6] | N1, N3, N6 | 3 |
| H5 | `NewMatch.razor:44-50, 172-182, 363-365, 381-385, 39-42` | Solo start is a social form: roster fieldset with two hint paragraphs first, venue third. A friend-owner gets a default empty opponent dropdown (`:363-364`) so solo means ignoring a control. Venue is mandatory with no default, no last-used, no "home table". Validation is set in code, not on the field, and shown only at the top of a long form after submit; it is never cleared. Zero venues dead-ends to "Add a venue" with no way back to the form with the new venue preselected. [J2] | N5, N6, N7 | 3 |
| H6 | `Play.razor:35-57`, `Details.razor:88-128` | The "what did the session tell him" moment is a score and a trophy emoji. No delta against his average or best, no per-frame strip, no trend. [J4, J5] | N1, N7 | 3 |
| H7 | `MyStats.razor` (to line 260 read) | Six totals cards, best games, recent games. No trend over time, no break-bonus rate, no 9-ball rate, no distribution of frame scores, no venue or table-size filter. Only filter is an "Efren only" checkbox plus an Apply button that posts the page (`:62-78`). A practice log without a trend cannot answer "am I improving?". [J6] | N7 | 3 |
| H8 | `List.razor:173, 83` | History is capped at 50 with no pagination (comment: "v1"), no filter, games only (matches excluded). Relative-time labels only; absolute date is in `title`. [J6] | N1, N6 | 2 |
| H9 | `Profile.razor:349-376, 543`; `Matches/Detail.razor` | Matches have no list route. They surface only as the five most recent on Profile, linking to detail, and detail has no Continue link. An interrupted match cannot be resumed from any list. [social] | N3, N6 | 3 |
| H10 | `Venues/List.razor:~65` (Edit link for any signed-in user); `Venues/Edit.razor:357-360, 457-464`; `VenueService.cs:31-42`; `VenueRepository.cs:24-26` | **Code reading shows any signed-in player can edit or delete any venue**; `ToVenue` omits `CreatedByPlayerId` and `CommunityId`, so a save appears to null them (depends on whether `UpdateAsync` replaces the document; unverified); `ListAsync(includePrivate: true)` returns **every** private venue to every signed-in user, contradicting the pill "only visible to you". Only `SetCommunityAffiliationAsync` checks ownership. Deleting a venue orphans other players' games ("Unknown venue" fallbacks exist at `Play.razor:65`, `List.razor:136`). Security and data-integrity, not cosmetic. | N5, N3 | 4 |
| H11 | `NavMenu.razor:26-186` | Eleven flat items, shown to anonymous users too, in an order that puts Friends above Play and History, and puts Notifications, Profile, Browse, About between a player and his stats. Friends and Browse share an icon (`:45`, `:167`). Settings pages have no entry at all. Nothing marks the primary action. [J1] | N4, N6, N8 | 2 |
| H12 | `Sidebar.razor:1, 17-26`; `MainLayout.razor:3-8` | Navigation depends on a live circuit. The hamburger is the only nav control on a phone. After a lock on any page the user cannot open the menu until the circuit recovers, and the overlay hides the page. [interruption] | N1, N9 | 2 |
| H13 | `Home.razor:25-79, 187-225, 250` | Returning users see a photo hero, a "Built for the table" marketing block, five equal-weight tiles, and "Full rules live in the project README" which a player cannot open. The page that should say "Resume frame 5" or "Start" does neither. | N8, N10 | 2 |
| H14 | `App.razor:24-27` | Three Google Font families in render-blocking CSS at a venue with poor signal; also a third-party request the owner may not want. Docs call vendoring "the follow-up". | N1 (perf) | 2 |
| H15 | Login, Forgot (not read) | Known and backlogged: no reset, no email. It surfaces at J0 and nowhere else. Mitigation within scope: a longer-lived auth cookie and a visible "ask the admin" message instead of a dead form. Cookie lifetime not verified. | N9, N10 | 3 (known) |
| H16 | `Games/Play` frame picker strip (`ScoreCardGrid.razor:149-173`), `HandleUndo` | Earlier frames are view-only; only the immediately preceding frame can be reopened (`Play.razor:371-382`). Noticing at frame 7 that frame 3 was wrong means undoing 4 frames or living with it (inference: the later frames are cleared by a rewind; unverified). Completed games are fully read-only, so a mis-tap on frame 9 is permanent. [J3, J4] | N3, N5 | 3 |
| H17 | `Matches/NewMatch.razor:53-61` | A friendless solo user is told "You don't have any friends yet" with a "Find friends" link on the screen where he is trying to practise. | N8 | 1 |
| H18 | `ConcurrentMatchPlay.razor`, `Matches/Play.razor:53-78` | Hand-the-device interstitial exists for sequential play. Not evaluated for concurrent play. | n/a | not rated |

One-handed and mobile-first summary: the rack is well sized and fixed in place (`FrameRack.razor:19-31` states the right constraints), so the input half is sound. The output half (commit, undo, nav, reload) was not carried through to the same standard.

Where the shipped app diverges from its own documentation: `Play.razor:153-156` says in-flight state "matches the v2 mockup behavior", and `App.razor:39-44` says the loss is acceptable. Both are a statement about the prototype, not about a practice session that stretches 30-45 minutes.

## 4. Information architecture

![Current versus proposed IA](ia-current-vs-proposed.svg)

Source: `ia-current-vs-proposed.drawio`.

**The current structure is wrong for the primary task.** The order is a feature list ordered by when features were built (Home, Friends, Play...). Play is third and unmarked, Friends is second, and the nav does not know about state ("a game is in progress"). It also lays out the account, discovery and reference pages (Profile, Browse players, About) at the same level as the daily-use pages.

**Solo practiser versus social assumptions.** The social features (Friends, Communities, Notifications, polls, Browse, audience gating) assume at least two people and a shared audience. A solo practiser's use of them is nil, yet they sit above his own stats. The Start form leads with a roster. Stats are framed as a leaderboard on the way in. Notifications is a bell with nothing to ring for him. The model is "a social network that can also score". The owner's use is "a practice log that can also be social".

Proposal:
- Phone: bottom tab bar with four destinations: **Play**, **History**, **Progress**, **More**. Social lives under More until the user has a friend or a community.
- Desktop: sidebar in three groups. *Practice*: Play, History, Progress (today's "Stats"; leaderboard becomes a tab). *Social*: Friends (Browse players becomes a tab), Communities. *Account*: Venues ("Places", opened from the Start form and from More), Profile, Settings, About. Notifications becomes a bell in the page header, not a nav row.
- **Play is a hub, not a form**: Resume card (if any), "Start same again" prefilled with last venue, table and variant, and "Change setup" for the rest. Solo is the default path; "Add players" is an affordance within it.
- Signed-in `/` redirects to Play. The marketing landing stays for anonymous visitors.
- Dev route `/dev/theme-test` stays out of nav (it already is).

## 5. Personas (only what the evidence supports)

**P1, Solo practiser (primary).** The owner. Experienced player, writes the software, records 99 practice on a phone at the table or a laptop beside it. Context: one hand free, bright table light, dim room, a phone that locks in 30-60 seconds, sessions of roughly 30-45 minutes (`Details` duration stat is the only evidence of length; the figure is my estimate). Goals: record each frame without breaking rhythm, see whether he is improving. Frustrations (from this review): commit controls out of reach, losing a part-entered frame, no memory of last setup, stats that are totals. Evidence: owner's brief; `Play.razor`; `FrameRack` design constraint comment.

**P2, Beta tester at a table with friends.** The seven seeded players (`carey, george, carey_b, tom, jeri, eli, kyle`, `CLAUDE.md`). Plays head-to-head or concurrent, passes the device, cares about who won. Evidence: `NewMatch.razor` formats, `Matches/Play.razor` interstitial, seeded dataset. Needs unresolved here: match resume (H9), concurrent flow (not reviewed).

**P3, Community organiser (hypothesis, not evidence).** Communities, polls, ownership transfer and venue affiliation imply one. No tester is identified as such, so this stays a proto-persona and should not drive priorities until someone actually fills the role.

**Anti-personas.** The anonymous visitor the landing page markets to ("Free to use. No spreadsheets, no ads."): a closed pre-alpha with HTTP-only hosting is not for them. And a league scorer needing handicaps or official score submission, which nothing here supports.

## 6. Prioritised recommendations

Ordered by value to the primary journey; H10 is out of order on purpose. A severity-4 data-integrity defect ships first regardless of journey position.

| ID | Recommendation | Area | Sev | Effort | Fixes |
| --- | --- | --- | --- | --- | --- |
| R1 | Persist the in-flight frame (balls and break) on every tap, server-side draft on the `Game` or client `sessionStorage`; auto-reload on `rejected` instead of requiring a tap | Scoring | 3 | M | J3, interruption (H3) |
| R2 | Sticky bottom action bar on phone: Finish (with pending delta) always in thumb reach under the rack; Scratch moves to the rack's secondary row; Clear and Break & run visible without scroll | Scoring | 3 | M | J3 (H1, H2) |
| R3 | Undo toast after every Finish ("Frame 4 saved, +7, Undo") and a confirm or toast-undo on Scratch break | Scoring | 3 | S | J3 (H2) |
| R4 | Resume surfaces: a Resume card on Home and Play, a dot on the nav item, and an abandon/delete-game action on in-progress and completed games | Home, History | 3 | S | J1, J6 (H4) |
| R5 | Start hub: prefill last venue, table, variant; "Start same again" as one tap; collapse roster behind "Add players"; allow a practice / home-table venue; inline field validation | Start | 3 | M | J2 (H5, H17) |
| R6 | Session summary: completion screen and detail show delta vs average and best, a nine-frame strip, and the result in context ("+6 vs your last 10") | Review | 3 | M | J4, J5 (H6) |
| R7 | Edit any frame of any game (with a visible "edited" marker); remove the previous-frame-only constraint | Scoring | 3 | M | J3, J4 (H16) |
| R8 | Progress page: trend line over sessions, break-bonus rate, 9-ball rate, frame-score histogram; filters for venue, table size, variant; auto-apply filters | Stats | 3 | L | J6 (H7) |
| R9 | **Venue authorisation**: owner-only edit/delete, preserve `CreatedByPlayerId` and `CommunityId` on save, scope private venues to their creator (verify the `UpdateAsync` replace behaviour first) | Venues | 4 | S-M | cross-cutting (H10) |
| R10 | Restructure navigation per section 4: tab bar on phone, grouped sidebar, Notifications as a header bell, Home redirects to Play for signed-in users | IA | 2 | M | J1 (H11, H13) |
| R11 | History: absolute dates, pagination, venue and result filters, include matches | History | 2 | S-M | J6 (H8) |
| R12 | Make navigation independent of the circuit (CSS-only drawer or plain anchors) | Layout | 2 | M | interruption (H12) |
| R13 | Matches list route with an In progress section and a Continue link on match detail | Matches | 3 | M | social (H9) |
| R14 | Secure transport, then Screen Wake Lock on the scoring page and an installable manifest. Blocked by the HTTP-only deployment (backlogged) | Platform | 3 | M-L | interruption |
| R15 | Self-host the three fonts | Performance | 2 | S | J0, J1 (H14) |
| R16 | Replace the README reference in the rules snapshot with a real rules page or inline text; cut marketing blocks for signed-in users | Home | 1 | S | J1 (H13) |
| R17 | Second-pass review of the unread areas (Friends, Communities, Settings, Auth, concurrent play, Leaderboard) | Review | n/a | M | not rated |

## 7. Where I cannot yet speak

No device test (phone, lock, flaky network), no observed user session, and no timing. All tap counts are a minimum from code. The usability of the unread areas is unrated, and personas P2 and P3 rest on the seeded roster and on features, not on interviews. A moderated session with the owner scoring a real 99 game on his own phone (think-aloud, one lock event induced) is the cheapest test that would confirm or kill H1-H3.
