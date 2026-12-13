# UX review, pass 2: social features (Friends, Communities, Browse, Profile, Notifications)

Reviewed 2026-12-12 against the code and the running app (Development, signed in as `carey`).
Screenshots: `screenshots/review/pass2-social/` (`p-*.png`, 390 px, captured today after the shell changes).
Read-only review; nothing under `src/`, `tests/`, `scripts/` was touched and no state-changing action was exercised.

Verification key: **V** = read in code and seen in the running app; **C** = read in code only; **U** = not verified.

## 1. Functional and authorization defects (not UX)

| ID | Defect | Evidence | Status |
| --- | --- | --- | --- |
| D1 | **`PollService.ClosePollAsync` has no caller identity and no caller.** The service method takes only `pollId`. Nothing in `src/` invokes it (grep over `.cs` and `.razor`; no background sweep). Consequences: (a) polls never close, so results are never computed or shown; `PollCard` tells voters "Results will be shown when the poll closes" and that never happens; (b) the "binding" member-removal path in `ClosePollAsync` can never execute; (c) the day someone wires it to a button or a timer, any caller can close any poll early, because there is no ownership check. Poll status stays `Open` after `ExpiresAt`; `CastVoteAsync` then rejects votes with "expired" while the card still renders a live Vote form. | `PollService.cs:154`; `PollCard.razor:93-98`; `Detail.razor` lists only `PollStatus.Open` | C (grep), V (no closed-poll UI exists) |
| D2 | **"Member removal (binding)" polls cannot bind.** Removal executes only if the winning option has `TargetPlayerId` set and a label starting "Remove". `CreatePoll.razor` offers four free-text options and never sets `TargetPlayerId`. The option is labelled "(binding)" in the type picker. Even if D1 is fixed, the auto-removal calls `RemoveMemberAsync(..., poll.CreatedByPlayerId)`, which fails if the creator has since lost admin. | `CreatePoll.razor` option inputs; `PollService.cs:220-240` | C |
| D3 | **Poll vote with no option selected casts a vote for option 0.** The radio group has no `required`; `VoteModel.OptionIndex` defaults to 0; `CastVoteAsync` accepts index 0; one vote per player is final. | `PollCard.razor:22-44`, `VoteModel`; `PollService.cs:105-140` | C |
| D4 | **Block is dead code.** `BlockPlayerAsync` / `UnblockPlayerAsync` have no UI caller anywhere in `Web`; no "Block" on Friends or Profile, no blocked-list. The scope statement for Friends mentions block; there is none. Server side, `BlockPlayerAsync` does not verify the target exists, does not cancel pending friend requests, and nothing I found consults blocks when sending requests, inviting to a community, or resolving profile visibility (grep for `IsBlocked`/`blocks.` finds only the repository and delete cascade). | `FriendService.cs:353-394`; grep result | C |
| D5 | **`BrowsePublicAsync` returns nothing for an empty query.** `SearchPublicByNameAsync` returns an empty list when the prefix is blank. The Communities page calls it with `namePrefix: null` and renders "No public communities yet." while the Hierarchy section directly above lists six public communities. The comment on the page says "defaults to the first 20". | `CommunityRepository.cs:53-54`; `Index.razor` OnInitializedAsync; `p-comm.png` | V |
| D6 | **Global community is unusable as a community.** Membership is "implicit", but the member list is empty ("0 members", "No members yet") because there are no membership rows. `CastVoteAsync` requires a membership row, so nobody can vote on a Global poll; `CreatePollAsync` sets `EligibleVoterCount` from `CountMembersAsync` = 0. Yet carey (seeded Global owner) is shown Invite, Transfer ownership and Create poll on it. Inviting people to a community everyone is already in is meaningless. | `p-commdetail.png`; `DataSeeder.cs:336`; `PollService.cs:60-66, 119-126` | V (UI), C (poll consequences) |
| D7 | **Profile content is not audience-gated.** `GetProfileForViewerAsync` gates email, phone, real name, avatar. Stats, ratings, recent games, matches, and Fargo rating (Browse and Profile) are shown to any signed-in player regardless of relationship; there is no audience field for them in `PlayerVisibility`. Recent-game rows link to `/games/{id}`. Whether `/games/{id}` itself checks ownership is **U** (outside my lane; route it to the match-play/account reviewers). For a closed beta this may be intended; the "Friends/Communities" audience model gives players a false impression that their history is private. | `PlayerService.cs:245+`; `Profile.razor` games card; `Browse.razor` Fargo | C |
| D8 | **Community invitation notification links to `/friends`, which defaults to the Friends tab.** The invitation is under the Requests tab. Friend-request notifications link to `/friends` too. The recipient lands on their friend list with no sign of the thing they were told about. | `CommunityService.cs:416-421`; `FriendService.cs:140-144`; `Friends/Index.razor` `ActiveTab` default | V (code), U (not exercised) |
| D9 | **Authorization spot-checks that held.** The services check actor identity for: community update/delete/role change (owner), invite/approve/deny/remove member/set parent (owner or admin), transfer response (target), invitation response (invitee), friend cancel (sender) / decline (recipient), poll create (member; non-advisory only owner/admin), vote (member). No `[Authorize]`-only hole found beyond D1. `CommunityService.GetForViewerAsync` and `ListMembersAsync` correctly hide private communities from non-members. | `CommunityService.cs` as cited | C |
| D10 | **Community detail lists venues linking to `/venues/{id}/edit`.** The edit page now refuses non-editors (`VenueService.CanEdit`, `Edit.razor:322`), so for most members this link goes to a refusal or a form they cannot use. A read-only venue view is the intended target. | `Detail.razor:346` | C (what the refusal looks like: U) |

## 2. Per-area journeys

### Friends (`/friends`)
Goal: connect with a tester, accept a request, see who is on my list.
- Find someone: nav Friends (1 load) -> "Find friends" tab (2) -> type exact-ish display name (min 2 chars), Search (post, 3) -> "Send request" (post + redirect to the *Requests* tab with flash "sent", 4). Search is limited to 10 hits, display name only.
- Accept: arrive from badge -> must open Requests tab (the default is Friends) -> Accept (post + redirect to Friends tab). Community invitations share this inbox, which is why the badge counts both, but the tab is named "Requests" and the section "Community invitations" only appears there.
- Stuck points: the default tab is the least urgent one while the badge is on a different tab; no confirmation on Remove (one tap, immediate, irreversible except by re-requesting); the subtitle is hard-coded "Carey, George, and the regulars you play with." (visible to everyone, wrong for any other user); Outgoing has no age or hint; no way to find a player from Browse/Profile (see below); no block (D4).
- Dead ends: a friend row (PlayerBadge) is the only link out to a profile; nothing says what being friends *does* (it only widens Audience for email/phone/real name, all default Private).

### Communities (`/communities`, `/{id}`, `/new`, `/{id}/polls/new`)
Goal: belong to a group (venue/league) and see its members and venues.
- Index order is Hierarchy, My communities, Browse. For a 7-person beta, the hierarchy is a tree of one Global root and six children, and "My communities" holds one seeded group that already contains everyone. Browse shows a false "none yet" (D5).
- Join: Browse needs a typed prefix -> card -> detail -> "Join community" (public only). Private is invitation-only; the "request to join" flow (`RequestToJoinAsync`, approve/deny UI on Detail) has no entry point: nothing in `Web` calls it, so the "Pending join requests" section can never populate.
- Owner tools actually reachable: invite by exact display name (error "No player with that display name"), make/remove admin, transfer ownership (7-day expiry), create poll. Not reachable (service exists, no UI): edit settings, delete community, change parent, request to join, remove member (outside the poll path). The code comment in `Detail.razor` records that the Settings page was never built.
- Detail on phone: Invite, Transfer ownership and Create poll sit in the main flow above Venues; "Create poll" is a ghost button that reads as a label (`p-commdetail.png`). Transfer ownership, a rare destructive action, has the same weight as Invite.
- Poll: Create requires choosing "Member removal (binding)" vs Advisory with no target picker (D2). Voting: D3 and D1.

### Browse players and viewing a player (`/players/browse`, `/players/{id}`)
Goal: look up another tester, see their game history, connect.
- Browse: one flat alphabetical list of all non-retired players, live client filter, row = name + Fargo. Carries a visible "WIP" chip. Fine at 7 players. Row has no relationship state and no action.
- Profile: header, contact (gated), stats, ratings, communities (private ones masked), recent games and matches. **There is no "Add friend", "Invite to community" or "Block" action on another player's profile.** The only path to a friend request is Friends -> Find -> retype the display name you just read. That is the central dead end of the social features.
- A retired player's profile ("no longer active") points back to the leaderboard.

### Notifications (`/notifications`, badges)
Goal: know that something needs my response.
- Page is a flat list (last 50), unread styling, mark-all-read on view. Non-actionable rows have no link; links go to `/friends` or `/communities/{id}` (D8).
- Badge: server-rendered count in the layout plus SignalR push from a poller (30 s). The layout renders before the page marks everything read, so on the Notifications page itself the badge still shows the old count until the next push or navigation (C; U not observed). The Friends badge adds friend requests and invitations; Notifications badge adds unread notifications, so one friend request raises both badges and then the notification row.
- On a phone the Notifications and Friends entries live under the hamburger / "More" tab, not in the tab bar, so a badge is invisible unless the menu is opened. U: I did not verify whether the Menu page or tab bar surfaces a combined count; check this.
- No per-item dismissal, no pagination beyond 50, no empty-state action (acceptable).

## 3. Heuristic findings

Severity 0-4 (Nielsen). Effort S/M/L.

| ID | Route | Problem | Evidence | Sev | Eff |
| --- | --- | --- | --- | --- | --- |
| S1 | `/players/{id}` | No social actions on a profile: cannot add friend, invite, block. Recognition and flexibility heuristics; main path is a dead end. | `Profile.razor` has no friend/community controls | 3 | M |
| S2 | `/communities` | Browse empty state contradicts the hierarchy shown above it (D5). Visibility of system status, match with real world. | `p-comm.png` | 3 | S |
| S3 | `/communities/{Global}` | Owner controls and an empty member list on an implicit-membership root (D6). | `p-commdetail.png` | 3 | S |
| S4 | `/notifications`, `/friends` | Notification deep link lands on the wrong tab (D8). | code cited | 3 | S |
| S5 | `PollCard` | Vote form allows submit with no choice (D3); promise of results that never arrive (D1). Error prevention. | code cited | 4 | S |
| S6 | `/communities/{id}/polls/new` | "Binding" label on a type that cannot bind (D2); jargon "Advisory", "quorum" unexplained; anonymous-voting checkbox is overridden to true for member removal with no feedback. | `CreatePoll.razor`, `PollService.cs:79-82` | 3 | S (hide) |
| S7 | `/friends` | Default tab is Friends although the badge and the notification point to Requests. | `Index.razor` `ActiveTab` | 2 | S |
| S8 | `/friends` | "Remove" friend has no confirmation or undo. | `Index.razor` row actions | 2 | S |
| S9 | `/friends` | Hard-coded subtitle names two people ("Carey, George, and the regulars") for every user. | `Index.razor:19` | 2 | S |
| S10 | `/friends` Find, `Detail` invite | Name entry requires exact display name; no autocomplete, no pick-from-list, inconsistent with Browse which lists everyone. Recall over recognition. | `HandleInviteAsync`; `HandleSearchAsync` | 2 | M |
| S11 | `/communities` | Three overlapping listings (Hierarchy, My, Browse) and a tree for a one-level hierarchy. Minimalism. | `p-comm.png` | 2 | M |
| S12 | `/communities/{id}` | Phone layout: rare owner actions (Transfer ownership, Invite) given the same weight as primary content; "Create poll" ghost button looks like a caption; Leave and Join sit in the header with no confirmation on Leave. | `p-commdetail.png`, `Detail.razor:77-95` | 2 | S |
| S13 | `/communities/{id}` | Invite copy exposes a path ("/friends Requests tab") instead of plain language. | `Detail.razor:232` | 1 | S |
| S14 | `/communities/{id}` | Venue links go to the edit route (D10). | `Detail.razor:346` | 2 | S |
| S15 | `/players/browse` | "WIP" chip visible to users; rows show Fargo only, no relationship state or action; Fargo shown regardless of any audience setting (D7). | `Browse.razor` | 1 | S |
| S16 | Settings of visibility | Audience tiers (Private/Friends/Communities/Public) exist for contact fields, but the tiers a tester cares about (my games and stats) are not controllable (D7). Match between system and real world. | `Player.cs` visibility fields | 2 | M |
| S17 | `/notifications` | Layout badge stale on the page that clears it (C); no way to act on an item from the list; nothing bundles friend requests and invitations. | `Notifications.razor` | 1 | S |
| S18 | Phone shell | Hamburger button and bottom tab bar both present; social destinations are only under More, so badges are hidden (U for the Menu page). | `p-commdetail.png` | 2 | S |
| S19 | Community flows | Owner-only management features (settings, delete, parent, join request) are specified in the service but unreachable; `Detail.razor` documents the omission in a comment. Users see no sign of them, but the service surface and section code (join requests) is dead weight. | `Detail.razor:70-76` | 1 | M |

## 4. Does each feature earn its place? (7-person closed beta; owner practises solo)

| Feature | Verdict | Reason |
| --- | --- | --- |
| Friends: request, accept, list, find | **Keep, simplify** | Only mechanism that widens profile visibility. Add "Add friend" to the profile and fix the tab default; drop the exact-name search once Browse offers actions. |
| Friends: block | **Hide-until-needed (or remove from scope)** | No UI exists and no enforcement. With seven known testers it is not needed; building the UI plus enforcement is more cost than value. |
| Communities: create, join public, leave, member list | **Simplify** | Beta has one seeded community everybody is in. Keep list + detail; hide Create until there is a second real group. |
| Community hierarchy tree and Global root | **Hide-until-needed** | A one-level tree adds a section and the Global defects (D6). Keep the data model; stop presenting it. |
| Invitations, ownership transfer, admin roles | **Hide-until-needed** | Rare, destructive, owner-only; with seven people the owner can edit the database. Keep services and tests, remove the sections from Detail. |
| Join requests (approve/deny) | **Remove UI** | Unreachable already (no caller of `RequestToJoinAsync`). |
| Polls and voting | **Hide** | Broken end to end (D1-D3), no results ever shown. Fix D1/D3 or hide the Polls section. Member-removal polls: hide regardless (D2). |
| Browse players | **Keep, simplify** | The only roster view that makes sense at this scale; add Add-friend action, drop the WIP chip, drop Fargo until it is audience-gated. |
| Player profile of others | **Keep** | The most plausible social interaction (compare stats). Decide on D7 explicitly. |
| Notifications page and badges | **Keep, simplify** | Useful only as a pointer to Requests. Link rows to the right tab, make the badge visible from the phone tab bar or More; consider folding into the Friends badge. |

## 5. Prioritised recommendations (15)

1. **Fix poll voting and closure or hide polls (D1, D3, D2).** Require a selected option; add an owner/admin-checked close and a lazy-expire on read; until then hide Polls and Member removal. Sev 4, S.
2. **Add Add friend / Invite / (later) Block to `/players/{id}` and, as a link target, to Browse rows (S1).** M.
3. **Fix the Browse-communities empty-prefix bug (D5)** by returning the first N public communities. S.
4. **Land notification deep links on the right tab (D8, S7):** `/friends?tab=requests`; default the tab to Requests when the pending count is nonzero. S.
5. **Special-case Global (D6):** hide Invite, Transfer, Create poll and the member count/list on the Global root, or backfill memberships. S.
6. **Hide owner tooling from Detail for the beta** (Invite by name, Transfer ownership, Make Admin) behind a single collapsed "Manage" section; correct Venue links to a read-only view (D10). S.
7. **Decide the privacy model for stats, ratings, games and Fargo (D7).** Either state "visible to all signed-in players" on the profile editor, or add an audience for them; verify `/games/{id}` access (U). M.
8. **Either build block (UI + enforcement in request/invite/profile paths) or drop it from the roadmap (D4).** Do not ship half. M.
9. **Remove the hard-coded Friends subtitle (S9);** add confirmation to Remove friend and Leave community (S8, S12). S.
10. **Replace exact-name entry with pick-from-list** for friend find, invite and transfer (S10). M.
11. **Collapse Communities index** to My communities plus an optional search; drop the tree until there is depth (S11). M.
12. **Surface notification/Friends badges on the phone** (tab bar or More label) and make the badge correct on the page that clears it (S17, S18). S.
13. **Remove the "WIP" chip and Fargo from Browse** unless Fargo is audience-gated (S15). S.
14. **Delete or park the unreachable code paths** (join-request section on Detail, `ClosePollAsync` public surface until authorised) so the service interface does not advertise features the UI cannot reach (S19). M.
15. **Add a smoke test per social flow** to `ux-smoke.mjs` (send request, accept, join public community, vote): none of these are covered by bUnit, which cannot see a dead circuit. M.

## 6. Not verified

- No state-changing action was exercised; every flow above is read from code except layout screenshots.
- `/games/{id}` access control for another player's game (D7), the Menu page's badge behaviour (S18), and the Notifications page's stale badge were not observed.
- Profile of another player at 390 px was captured (`p-profile-other.png`) but I did not evaluate its visual layout; Browse, Friends and Friends-requests shots are in the same folder, unreviewed.
- Desktop (1280) views were not re-captured; older `d-*.png` in `screenshots/review/hcd/` predate the shell changes.
- Whether any scheduler or seeder closes polls outside `src/` search paths: grep found none.
