# Feedback mechanism: the people side (HCD)

Scope: what the player sees and does, what the owner sees and does. Architecture, automation plumbing and security are covered by the other two reviewers and are only referenced where the human experience depends on them.

Method and limits. Read: MARK-H's player guide, its drawer component, its browse and triage pages, section 1 of its feedback tracker; 99's `CLAUDE.md`, `Play.razor` (top bar, overflow menu), `Menu.razor`, `NavMenu.razor`, `Notification.cs`, and the existing UX review (personas P1, P2). I have no usage data from MARK-H (volumes, which categories got used, how often the shared board was read) and no observed 99 session. Where I say something "earned its keep", the evidence is design intent in the guide and code, and what the tracker had to add as process, not measured outcomes. MARK-H is described as a pattern in my own words; nothing is copied.

Personas reused from `docs/design/ux-review-2026-12/02-hcd-feature-review.md`: **P1 solo practiser** (the owner; one hand free, phone locks in 30-60 s, plays 30-45 min sessions) and **P2 beta tester at a table with friends** (george, tom, jeri, eli, kyle; passes the device, cares who won). Anti-persona stands: the anonymous visitor.

---

## 1. The MARK-H pattern, and what earned its keep

### What it does

**For the person giving feedback.** A speech-bubble button in the always-present top bar opens a slide-over drawer. Three inputs: a category (enhancement, defect, data change, question, general; the drawer shows a one-sentence description of whichever is picked), a one-line summary (300 chars), and a rich-text details box that takes pasted or dropped screenshots and files. The page you were on is recorded automatically. A defect also attaches a server-side snapshot of recent application activity, visible only to triage. On send, a toast names a permanent item number, and the player is told to quote it. An unsent draft survives closing the drawer and is cleared only by a successful send. A "Browse all feedback" link opens a shared list in a new tab, so draft state is never lost. Everyone on the test team sees every item and every reply.

**For the triage team.** A list with filters (category, status, who is working it, show closed), bulk status buttons, a per-item detail with the thread of notes, the diagnostics snapshot behind a toggle, and an "I'm working this" claim that shows the claimer's name beside the status. Statuses: New, Needs discussion, Clear for use, Held, Exported, Closed. A reply is a note on the item, visible to all. Process (tracker section 1): replies are pasted in by hand from a staging file, then a status button is clicked; closing requires a note naming the release.

### What earned its keep (and why)

| Part | Verdict | Evidence |
| --- | --- | --- |
| Permanent item number, quoted back at submit | Keep | The guide tells people to quote it; the tracker and the triage list both lead with it. It is the only handle that works across chat, email and the board. |
| Page recorded automatically | Keep, extend | The guide explicitly tells the player not to describe where they were. Removes the most common missing detail at zero cost to the player. |
| Category description shown beside the picker | Keep the idea | Players cannot be expected to know the project's taxonomy; the description is the cheapest correction. |
| Draft survives close, cleared only on send | Keep, strengthen | Direct fit to the 99 constraint of a dropped circuit and a locked phone. |
| Notes as replies on the item | Keep | One thread per item, one place to look. No second channel to reconcile. |
| "Who is working it" with the guide line "no name does not mean missed" | Keep the signal, change the form | It exists because players otherwise read silence as neglect. That is real. In 99 it should be automatic ("Seen"), not a claim button. |
| Closing note names the release | Keep | The tracker made it a rule. It is the only statement that tells a player a fix is live. |
| Everyone sees everything | Change | See section 2, visibility. |
| Build version typed in by the reporter | Drop | The guide asks the player to read it off the corner of the window. A machine knows it. |
| "Clear for use" meaning "approved for export, not resolved" | Drop | The tracker needs a written rule to stop it being read as "done". A status that needs a warning label is the wrong word. Export, Held and Exported exist for a controlled-data process 99 does not have. |
| Manual reply posting (copy from a file, paste, click status) | Drop as a process | It is the cost the owner's "fully automated" request is aimed at; four manual steps per reply. |
| Data change category aimed at a data steward | Drop | There is no steward and no controlled reference data. The 99 equivalent is "a venue is wrong", which is an idea or a defect. |
| Rich-text editor with preview, 10 MB attachments, six file types | Drop | Wrong for a thumb at a table. Plain text plus an optional photo. |

---

## 2. Keep, change, drop for 99

### 2.1 Entry point

Constraint: the scoring screen is "nothing moves, nothing scrolls", and the phone tab bar is hidden there. A floating button would cover a ball or the commit bar; a new top-bar icon steals width from the running total. Both fail.

**On the scoring screens (`Play`, `MatchPlay`):** put it in the overflow menu that already exists in the top bar (the `details` menu holding Exit, Game details, Abandon). Add one item, **Flag a problem**, above Abandon and away from it. Rationale: no layout change, no new tap target in the rack's reach zone, and the menu is already where a player goes for "something other than scoring". Cost: two taps (menu, item). I considered a long-press on the running total; it is undiscoverable and conflicts with scroll/selection gestures. Rejected.

**What Flag does mid-frame (the core design point).** A player noticing a problem at the table must not stop scoring. So Flag is a two-step capture, not a form:

1. Tap Flag. A small sheet slides over the lower third, over the commit bar's space only (the rack is not covered). It has four large chips: **Score is wrong**, **Something broke**, **Idea**, **Question**. Tapping one **saves a flag immediately** with all automatic context attached, and the sheet shows "Saved as #14. Keep playing. Add details later in More > My feedback." with a single optional **Add a few words** field. No keyboard opens unless the player taps that field.
2. Total mid-game cost: 3 taps, about 3 seconds, no typing. The half-entered frame is never touched; the sheet is a overlay, not a navigation, so no state is lost and the game's circuit is not disturbed.

The flag is also mirrored to `localStorage` the way the half-entered frame already is, because a locked phone drops the circuit; it syncs on reconnect. A flag with no words is a legitimate first-class state: **"Needs your words"**, shown on the player's list with a prompt to finish it. That is how "finish it later" works, and it gives the player a reason to open the list at the end of the session.

**Elsewhere:** add **Feedback** to the Menu page under "You" (the destination of the phone tab bar's More), to the desktop sidebar's Account group, and a "Report a problem with this page" link in the footer of read-only pages (History, Progress, a game detail). From those pages the full sheet opens (category, summary, details), since there is no table pressure. The Menu page is static and works without a circuit; the submit path should too (a plain form post as the sign-out button already does) so a player on a dead circuit can still report that the app is dead. That is a requirement from the human side; feasibility is for the architecture reviewer.

On laptop the scoring screen has the keyboard layer; **F** opens the flag sheet (`data-nn-key`, same mechanism as 1-9, B, S, A, C). The sheet opens as a right-hand panel beside the rack, not over it.

### 2.2 Categories

MARK-H's five come from a managed-system world. A pool player's real distinctions are about trust in the score, and the first one is not in MARK-H at all.

| 99 category | Player's words | Why it is separate |
| --- | --- | --- |
| **Score is wrong** | "It gave me 8 for a frame I scored 10", "my average is off" | Highest stakes. A wrong score in a scorekeeper is a trust failure, not an inconvenience. It carries frame and game context and routes to the owner's top of list. It is also often a rule disagreement (the owner's rules differ from the P&B PDF; the 9-ball is worth 2; scratch on the break), not a bug. The owner must be able to tell those apart quickly. |
| **Something broke** | "The ball tap did nothing", "it froze after I locked my phone" | A defect. Gets the technical context. |
| **Idea** | "Let me add a table size to the game" | Enhancement. |
| **Question** | "Why did my rating go provisional?" | Answerable in one reply; often points at missing explanation in the UI, which is itself a finding. |

Dropped: Data change (no steward), General (use Question or Idea; a fifth bin trains people to pick the vague one). "A venue is wrong or missing" goes under **Idea** with the page context attached; if venue complaints are frequent it earns its own chip. Each chip carries a one-line description, as in MARK-H.

Hick's law: four choices on a one-handed sheet. Not five, not a dropdown.

### 2.3 Automatic context

Principle: attach what the fixer cannot reconstruct and the player cannot be asked for, show the player what is attached, and attach nothing about other people.

| Context | Attach? | Reason |
| --- | --- | --- |
| Route and page title | Yes | Same as MARK-H; the player should not have to say where. |
| Game id or match id, frame number, discipline, Efren flag | Yes | The fixer's first question for any score report. |
| The half-entered frame (break bonus, balls ticked, break scratch) | Yes, only when the flag is raised on the scoring screen, and shown to the player | It is exactly the state that is lost the moment the player continues. It is the single most valuable item for "score is wrong" reports. Not intrusive: it is the player's own entry. |
| The finished frames' scores in this game | Yes | Needed to see what the running total was. |
| Other players' cards in a match | Ids and scores of the match only; no profile data | The match is already shared among its players. |
| App version | Yes | Replaces the reporter reading it off the screen. Also drives "fixed in the version you're running" (section 4). |
| Viewport size, touch vs pointer | Yes | Layout bugs on 390 px vs 1280 px are the likeliest class of defect in this app (see CLAUDE.md DEF-012 history). |
| Circuit state (connected, reconnecting, reloaded in the last minute) | Yes | "Did nothing" is usually a dead circuit. |
| Last few client-side errors | Yes, if the client can supply them | Replaces MARK-H's server-side activity snapshot with something scoped to this player's session only. |
| Full user-agent string | Parsed to browser and OS family only | A full string is an unnecessary fingerprint. |
| Location, IP, contacts, other tabs, history outside 99 | No | Not needed; would feel like surveillance between friends. |

Disclosure: the sheet ends with one line, "Attached: this game, frame 4, what you'd entered so far, version. See details", and the expander lists it in plain words. A friend who sees that list once will trust it; one who is never told will eventually find out and stop reporting. Owner-only visibility of the half-entered frame is the default.

### 2.4 Screenshots from a phone

Two facts. A browser on a phone cannot screenshot itself (`getDisplayMedia` is not available on mobile browsers; I am confident for iOS Safari and Android Chrome as of my knowledge, but the architecture reviewer should verify). And pasting an image, MARK-H's main route, is a desktop gesture. Phone path is: take a screenshot with the device buttons, then attach from the gallery with a file picker (`accept="image/*"`).

Design consequences:

- **For scoring problems, the state snapshot is better than a screenshot** and costs the player nothing. A screenshot of a locked-in rack adds little over the captured frame. Say so on the sheet: "No need for a screenshot of your score; it's attached."
- Screenshot is optional, on the full sheet and in My feedback (attach later, because the player has the gallery shot after the session), not on the quick-flag sheet. Taking a screenshot mid-game is a second hand and a second app.
- Max one to three images, plain images only (no PDF, DOCX or CSV; MARK-H's six types serve a different user), size cap set by the architecture reviewer. Show a thumbnail and a remove button. Strip EXIF location before storage: flag for the security reviewer.
- Laptop: paste and drag-drop work; keep them.

### 2.5 Visibility

MARK-H's "the whole team sees everything" rests on a stated purpose: learning from each other's reports in a managed beta cohort of colleagues. For 99:

- **Six friends:** the value is dedupe and "me too". The cost is social: a report such as "tom keeps entering my frames" or "jeri's score looks wrong" is a statement about a person, in a group where everyone plays each other. I would not publish a "score is wrong" report to the group by default. I have no evidence of how these six actually behave; this is a judgement from the domain (head-to-head scoring is interpersonal), and the owner should confirm it.
- **Strangers later:** the landing page promises "free, no ads"; a public board of other people's frame-by-frame disputes exposes player names and game data to people who never agreed to it. This also interacts with the existing profile Audience model (Private/Friends/Communities/Public), which already says players expect to control exposure.

Recommendation: **private by default**; the player sees only their own items and the owner's replies. The owner can **promote** an item to a **Known issues / Planned** page (title and status only, no submitter, no game context), which every signed-in player can read and where they can tap **I have this too**. That recovers dedupe and the "not alone" signal without exposing anyone. The "I have this too" tap is also free triage signal. Open question for the owner (section 6).

### 2.6 Closing the loop without email

Use the existing `Notification` model, the `/notifications` page, the bell, and the SignalR hub (30 s poll; acceptable, this is not time-critical). Notification types to add, each with a link to the item:

| Moment | Who triggers | Player sees | Honesty rule |
| --- | --- | --- | --- |
| Received | System, immediately | "Got it: #14. It goes to the owner." | Plainly system-generated; does not say anyone read it, and does not promise a time. |
| Seen | System, when the owner opens the item | "#14 was opened." Status chip: **Seen** | The only claim a robot may make: a fact. This is the automatic version of MARK-H's "someone is working this" and answers "was it missed?". |
| Replied | The owner, always | "Owner replied on #14" with the first line | Replies come from a person. Do not auto-generate reply text and send it as the owner. |
| Decision | The owner | Status chip: **Planned**, **Won't do**, **Answered**, **Needs you** (owner asked a question) | One tap with prefilled, editable text. |
| Fixed | System, after the owner approved the change AND the fixed version is live | "Fixed in 0.11.2: the ball tap now registers after a lock. You're running 0.11.2." | Never sent at merge; only when the deployed version number equals or exceeds the fix. See section 3. |

Reduce noise: one notification per state change, not per event; collapse Received+Seen if both happen within a minute; nothing for status moves the player cannot act on or does not care about (an internal re-label). Players are friends, not customers; one bell badge, not a stream.

If the player is running an older circuit when the fix lands, the Fixed notification says "Reload to get it" with a reload button; the existing `reconnect-ui.js` reload behaviour is the mechanism. A stale tab telling a player "fixed" while still showing the bug is worse than silence.

### 2.7 The owner's side

He is one person, and also a player; the feedback inbox is competing with his own game practice. Design principle: **the inbox is for decisions, not for administration.**

What must stay his:

1. **Whether to do it.** Accept, defer, decline. Not automatable; it is product judgement and, for friends, relationship judgement.
2. **Anything that changes scoring rules or the model's invariants** (the owner's rules, 9-ball worth 2, scratch handling). `CLAUDE.md` and the memory file already say to confirm those with him. A "score is wrong" report whose answer is "that is the rule" is a reply, not a fix.
3. **Replies in his voice**, even if drafted for him.
4. **Release.** Looking at the change before it ships (see section 3).
5. **Any report touching another player's data, or any report he suspects is a harassment or dispute between players.**

The least he must do per item, for the common cases:

- Question with a known answer: open, tap **Send suggested answer** (edit if needed). 1 tap plus read.
- Idea he does not want: open, tap **Not now**, pick or edit prefilled text. 2 taps.
- Defect that automation has triaged and drafted a fix for: read the summary, tap **Approve the fix** or **Needs a look** later. 1 tap.
- Score is wrong, rule dispute: read the attached frame, tap **That's the rule** with prefilled text. 2 taps.
- Anything else: type a reply.

Items he does not need to act on at all: duplicates of a known issue (auto-linked, "I have this too" counted), and **his own** reports (he's a player: his flags go to the same list but are marked "yours" and do not sit in "Needs you"; he has already decided about them by filing them).

Inbox layout: three groups, **Needs you** (decisions), **Waiting** (on the player or on a build), **Done** (collapsed). A count on the Menu page's owner entry; no email, so the owner learns of new items through the same bell. Phone-first: he will triage between racks. Bulk actions are not needed at this volume (six players). MARK-H's filters, export, hold and bulk buttons are dropped. There is no admin role in 99, so "owner" must be a configured identity and the triage view must be inaccessible to everyone else; that is security's call, but the UI has to branch on it.

---

## 3. The "fully automated" loop, as a person experiences it

The wording "fully automated" hides two different goals. One is: the owner does no clerical work (numbering, acknowledging, linking, status, notifying, reporting versions). That I recommend and the design delivers it. The other is: from report to production fix with no human judgement. **I recommend against that for this app.** The users are friends who will notice a bot, and the product is a scorekeeper where an unreviewed change to scoring is a trust failure that costs more than the minutes saved. Automation should prepare the decision and execute it after he makes it.

Storyboard (P1/P2 at the table; owner in italics):

| # | Step | Who acts | What the person sees or must decide | Automation risk |
| --- | --- | --- | --- | --- |
| 1 | Mid-frame, the 9-ball tap seems to score 1, not 2. | Player (jeri) | Opens top-bar menu, taps **Flag a problem**, taps **Score is wrong**. 3 taps. Sheet: "Saved as #14. Keep playing." | None. |
| 2 | Context captured: frame 4, ticked balls, game id, version 0.11.1, 390x844, circuit connected. | System | Nothing; the sheet shows an "Attached: ..." line. | Must not feel like surveillance (2.3). |
| 3 | Game ends. Bell badge on the summary screen's Menu: "1 flag needs your words". | System to player | Opens My feedback, #14 shows **Needs your words**. Types a sentence: "Break bonus was on, 9 should be 2." Taps Send. | Do not pester: one prompt per session, never during play. |
| 4 | Notification "Got it: #14." | System | Plain text, no "thanks for your valuable feedback". | An effusive auto-reply reads as a robot. Keep it to a fact. |
| 5 | Automation triage: category `Score is wrong`, links to the same frame state, searches for a duplicate, compares to the scoring rules in the model. Drafts a proposed reply and, where it can reproduce, a proposed fix. | System | Nothing visible to the player. | Must not claim certainty. A drafted reply that "explains the rule" can be wrong; it is a draft for the owner only. |
| 6 | *Owner opens #14 in Needs you.* Sees the report, the attached frame, "Reproduced: the same frame scores 2 in the model; likely the break bonus was off", a drafted reply and, if applicable, a proposed change. | Owner decides | Taps **Send suggested answer** (1 tap) or **Approve the fix** or edits. Opening the item triggers **Seen**. | Decision point 1. Do not auto-send step 5's text. |
| 7 | Notification "Owner replied on #14", status **Answered**. | System to player | Player reads a human reply. | If the reply is auto-sent, a friend will know within a week. |
| 8 | If a fix was approved: automation builds and tests it. Result presented as "Ready: 3 files, tests pass, scoring invariants untouched." | System to owner | Owner looks at the change and approves release. | Decision point 2. A fix to scoring or to anything the model invariants cover must never ship without his eyes; memory file says confirm model changes with him. |
| 9 | Deployed. Version 0.11.2 live. | System | Nothing yet. | The deploy is not the end. |
| 10 | System verifies the live version equals 0.11.2 and notifies each reporter once: "Fixed in 0.11.2. You're running 0.11.2." (or "Reload to get it.") | System to player | Taps the notification, sees the closing note naming the version. Taps **Looks fixed** or **Still wrong**. | "Fixed" must mean live, not merged. |
| 11 | **Still wrong** reopens the item with the owner's name on it. | Player | One tap. | A friend whose problem is not fixed needs an obvious route back. |

Where automation would feel wrong to a friend, summarised: an auto-reply that thanks them (4, 7); any text sent in the owner's name that he did not read (6); a fix shipped to a score calculation without him looking (8); a "fixed" notice before the fix is live (10); a nag during play (3).

Where a person is told something: steps 1, 3, 4, 7, 10; where a person must decide: step 3 (the player, whether to add words), 6 and 8 (the owner), 11 (the player, verifying).

---

## 4. Wireframes

Authored in Draw.io, sources in `wireframes/`, SVG exports alongside. Phone 390x844, laptop 1280x800. Annotations are on the artefacts.

1. **Capture sheet** (phone mid-frame quick flag over the scoring screen; phone full sheet; laptop panel). 
   ![Capture sheet](wireframes/capture-sheet.svg)
2. **My feedback** (phone list and an item with replies; laptop two-pane).
   ![My feedback](wireframes/my-feedback.svg)
3. **Owner triage** (phone and laptop; Needs you, Waiting, Done).
   ![Owner triage](wireframes/owner-triage.svg)

Regenerate:

```bash
cd /fast/source/repos/NinetyNine/docs/design/feedback-mechanism/wireframes
for f in capture-sheet my-feedback owner-triage; do drawio -x -f svg -o $f.svg $f.drawio; done
```

Accessibility notes (WCAG 2.2): the quick-flag sheet is `role=dialog`, focus on first chip, Escape closes without discarding; chips are at least 44x44 CSS px (2.5.8 minimum is 24; 44 for one-handed use); status is text plus an icon, never colour alone (1.4.1); notification text names the item number so a screen reader announces it with context; the sheet must not steal focus from a ball tap already in flight. Screen-reader narrative for the sheet: "Flag a problem. Saved as number 14. Keep playing."

---

## 5. Recommendations

**Must**
1. Quick flag from the existing top-bar overflow menu on `Play` and `MatchPlay`: four chips, saved in one tap, automatic context, no keyboard, no navigation. This is the thing the table context demands.
2. A **Needs your words** state and a My feedback list so a flag can be finished later.
3. Automatic context including the half-entered frame, app version, viewport and circuit state, with an "Attached" disclosure line. No reporter-typed version.
4. A per-item number shown at submit and on every notification.
5. Private by default: submitter and owner only.
6. Closing the loop through existing notifications: Received, Seen, Replied, decision, Fixed (only when live).
7. Owner triage with Needs you / Waiting / Done and one-tap prefilled responses; owner's own flags marked "yours".
8. Human-in-the-loop on release and on anything touching scoring rules. Nothing is sent in the owner's name unread.

**Should**
9. Score-is-wrong category carrying the frame snapshot and a link from the report to "edit that frame", since `Game.EditCompletedFrame` already exists, so the player can fix their own card while the report is open.
10. Promote-to-Known-issues page with "I have this too".
11. "Looks fixed / Still wrong" on the Fixed notification.
12. Plain-form fallback for Menu-page submit so a dead circuit can still report.
13. Photo attach on the full sheet and in My feedback, EXIF stripped.

**Could**
14. Keyboard shortcut **F** on laptop. 15. Duplicate suggestions as the player types in the full sheet (read from the promoted list only). 16. A one-line session prompt after the game summary. 17. Monthly digest to the owner, if volume ever warrants.

Not recommended: a floating action button on the scoring screen; a shared all-feedback board; a rich-text editor; auto-sending AI-written replies; auto-merging or auto-deploying fixes; MARK-H's Held/Exported/Clear-for-use workflow.

## 6. Open questions only the owner can answer

1. **Is feedback private by default, with a curated Known-issues page?** Recommend yes: private, owner promotes. The alternative (all visible) exposes person-to-person score disputes.
2. **May automation draft a fix, or only classify and draft a reply?** Recommend: it may draft a fix on a branch; it may never merge or deploy, and any change touching scoring or Model invariants is flagged for your explicit sign-off.
3. **Which words do you want in the player's mouth?** Recommend: you write or edit every reply; system messages are limited to facts (received, opened, live in version X).
4. **What turnaround do you want to imply?** Recommend none stated; the Seen status carries the honesty. A promise you break with five friends is worse than no promise.
5. **Do your own flags use the same path?** Recommend yes, marked "yours", out of Needs you.
6. **Will friends tolerate being told what is attached?** Recommend telling them once, in the sheet, and offering to show it. If anyone objects, add a "don't attach my frame" toggle; I would not build it first.
7. **Venue corrections: Idea, or its own chip?** Recommend Idea until three arrive.
8. **When strangers arrive, does the owner still read everything?** Recommend deciding before the first stranger, because it changes the whole inbox (volume, abuse, rate limits are the security reviewer's). I do not know your intended audience timeline.
9. **Should a player be able to withdraw or delete a flag?** Recommend yes, until the owner has opened it.

## 7. What I could not determine

Whether MARK-H's shared board was actually read, and whether the diagnostics snapshot ever changed an outcome; whether any friend would rather email or text you than use the app; the real volume (six players, probably a handful a week, my estimate, no data); mobile browser screenshot-API behaviour on your testers' devices. A cheap test: put the quick flag in front of two friends mid-game on their own phones, ask them to flag a deliberately planted problem, and time it. Target: flag saved in under 5 seconds with no error and no loss of the half-entered frame, three of three tries.
