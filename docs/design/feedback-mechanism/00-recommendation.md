# Feedback mechanism for NinetyNine: recommendation

**Date:** 2026-12-13 · **Status:** phases 0 and 1 built (see "What is built" at the end) · **Asked for:** evaluate adopting
the MARK-H feedback mechanism, tailored for 99 and "fully automated".

This merges three reviews. Read them for the detail and the evidence:

| Review | Document |
| --- | --- |
| People side: player and owner, wireframes | [01-hcd-feedback-ux.md](01-hcd-feedback-ux.md) |
| Model, services, automation shapes, build plan | [02-architecture-and-automation.md](02-architecture-and-automation.md) |
| Threat model for feeding player text to a coding agent | [03-security-threat-model.md](03-security-threat-model.md) |

MARK-H was used as a pattern only. No code, names or feedback content was carried over.

## The answer

Adopt the pattern. Do not adopt "fully automated" in the sense of no human in the loop.

All three reviews reached the same line independently: automate the clerical work
(capture, context, numbering, export, drafting the fix, drafting the reply, marking an item
fixed when the fixed build is live, telling the player), and keep two decisions with the
owner. An unattended loop is rejected by all three, and the security review holds that no set
of controls makes it acceptable here: with open registration anyone can become "a player",
what a player types becomes input to an agent, and the agent's output runs beside the
database credentials.

![The recommended loop](diagrams/feedback-loop.svg)

## What carries over from MARK-H, and what changes

| MARK-H | 99 | Why |
| --- | --- | --- |
| Drawer in the top bar | "Flag a problem" in the menu already on the scoring top bar, and on the Menu page | The scoring screen must not move or scroll |
| Category, summary, details typed at once | One tap on one of four chips saves the flag with context; words are added later | At the table, mid-frame, one-handed |
| Enhancement, defect, data change, question, general | Score is wrong, Something broke, Idea, Question | A wrong score is a different job from a crash |
| Page and version captured; a diagnostic snapshot for defects | Page, game or match, frame, the half-entered frame, build, viewport; built on the server, owner-only, purged after 30 days | The half-entered frame is the evidence for "the score is wrong" |
| Markdown with attachments of several types | Plain text; images only, through the existing avatar re-encode | Removes stored markup and file-parsing exposure at no real cost to six players |
| Every tester sees every item | Private to the submitter and the owner; the owner may promote an item to a "Known issues" list | Fits friends now and strangers later |
| Permanent item number | Kept, allocated from an atomic counter | MARK-H added this late; start with it |
| Replies are notes; statuses new, discuss, cleared, held, exported, closed | Replies are notes; statuses in the state diagram below | |
| Export a ZIP, regenerate a tracker, paste replies by hand | An owner command exports accepted items and posts approved replies back | The manual steps existed because of an isolated network; 99 has none |
| Email to the triage team | In-app notifications: received, seen, replied, decided, fixed | No email delivery in production |

![Status state machine](diagrams/feedback-status.svg)

## The two decisions that stay with the owner

1. **Promote.** Only the owner can accept an item for work, and he writes the one-line task.
   That line, not the player's text, is what an agent is asked to do. The player's text is
   attached as quoted evidence.
2. **Approve.** The owner reads the diff, the test result and the exact reply text, and the
   approval is his own push or merge. There is no in-app "approve" button to forge.

A change that touches scoring rules, sign-in, the deploy workflow, `docker-compose.yml`,
seeding or the owner commands is flagged for separate attention.

## Where the reviews differ

The architecture review recommends moving on to GitHub Issues as the work queue once the
in-app loop works. The security review rates that shape not acceptable as the repository is
configured, and I checked its facts: the repository is public, `master` has no protection,
the default workflow token can write and approve pull requests, and the `production`
environment has no approval rule.

Resolution: build the in-app loop, where the owner starts the coding session on his
workstation. Treat the GitHub Issues shape as a later option that needs the security review's
eight conditions first. It should not be scheduled now.

## Findings about the project itself

These were found on the way and stand whether or not feedback is built. Verified today:

- **Pushes to `master` run no tests.** `ci.yml` runs on pull requests and on other branches;
  `deploy.yml` has no test step. Every direct push this month deployed on local test runs
  alone.
- **The running build cannot say which commit it is.** `.dockerignore` excludes `.git` and
  the Dockerfile passes no revision. "Fixed in the version you're running" needs this.
- **Deploy secrets are repository-wide,** not limited to the `production` environment.
- `--backup` already covers GridFS, so feedback images would be included.

## Build plan

| Phase | What | Size (architecture review's estimate) |
| --- | --- | --- |
| 0 | Tests on the way to `master`; a build stamp and `/version`; secrets scoped to `production` | 1 to 1.5 days |
| 1 | Model, collections, numbering, `FeedbackService`, a rate-limited submit endpoint that works on a dead circuit, the four-chip capture, "My feedback", notifications, owner commands to read and reply | 4 to 5 days |
| 2 | Owner triage view; image attachments; server-built diagnostics with a 30-day purge | in the review |
| 3 | Export of accepted items for a confined coding session; draft replies; "fixed" tied to the deployed build | in the review |
| Later | GitHub Issues as the queue, only after the security conditions | not scheduled |

Controls the security review requires before the first item is accepted are all in phases 1
and 2: plain text, image-only attachments, per-player limits and a storage quota, triage
bound to a configured player id, explicit authorization per operation, templated
notifications with server-built links. It does not require TLS or closed registration first.

## Questions for the owner

Each has the team's recommended answer.

1. Is feedback private to the submitter and you, with a "Known issues" list you promote
   items to? **Recommended: yes.**
2. May automation draft fixes, or only sort items and draft replies? **Recommended: draft
   fixes, never merge.**
3. Does every reply to a player go out under your approval? **Recommended: yes.**
4. Is the triager a player id in configuration, with no role system? **Recommended: yes.**
5. Should accounts you have not listed be able to submit? **Recommended: yes, into a
   quarantine you review; nobody is refused.**
6. Are diagnostics purged after 30 days? **Recommended: yes.**
7. When an account is deleted, is its feedback anonymised and its images purged?
   **Recommended: yes.**
8. Can a player withdraw a flag? **Recommended: yes, until you accept it.**

## Not verified

- Whether Claude Code scheduled tasks or cloud sessions fit phase 3; the plan does not
  depend on them.
- Atlas storage quota, and what the model provider retains of exported text.
- The wireframe SVGs are about 0.9 MB each because Draw.io rasterised the labels. The
  `.drawio` sources are small and are the files to edit.

## What is built

**Phase 0** (2026-12-13): the deploy runs the test suite first; the image is stamped with its
commit and `GET /version` reports it; the smoke test requires the deployed commit; deploy
secrets are on the `production` environment, limited to `master`.

**Phase 1** (2026-12-13): the model and status table, `feedback_items` / `feedback_notes` /
`counters`, `FeedbackService`, the `/api/feedback` endpoints, the one-tap "Flag a problem"
dialog on the scoring screens, the Feedback pages (a player's own items; the whole queue and
the decisions for a triager), in-app notifications, and the owner commands.

Differences from the reviews, decided while building:

- **Four categories, no "Other"**, as the HCD review proposed.
- **No title.** An item is a category plus optional words; lists show the first line.
- **The triage view is in phase 1**, on the same pages, because working the queue from
  `docker exec` alone is clumsy. The architecture review had it as optional later work.
- **Quarantine uses friendship**, not a configured list: an item from someone who is not a
  triager's friend is held back. The six current players are all friends of the owner.
- **Write endpoints are under `/api/feedback`.** A POST to `/feedback` collides with the
  Razor page at the same path.
- **Account deletion needs nothing yet:** a deleted account is retired, not removed, so its
  feedback still resolves. `--prune` removes the feedback of the accounts it removes.
- **Drafts, claims and linked changes are not modelled yet.** They belong to phase 3 and the
  class maps ignore unknown fields, so they can be added without a migration.

**Phase 2** (2026-12-13): the diagnostic snapshot (the submitter's own game, the unsaved
frame entry, connection state, scrubbed script errors; triager-only; deleted after 30 days by
a TTL index), picture attachments (PNG, JPEG, WebP; re-encoded; own GridFS bucket; served only
to those who may see the item), and the mock feedback triplet with a Development seed.

Decided while building phase 2:

- **The snapshot is taken only for "Score is wrong" and "Something broke".** An idea or a
  question does not need to know what frame was being scored.
- **In a match, the snapshot's game is the submitter's own card.** The unsaved entry is
  whatever was on the rack, which on a shared device may be another player's inning; it
  carries no name.
- **Pictures are capped at 8 MB uploaded and 1600 px on the long side stored**, three per
  item and twelve per player per day.

**Phase 3** (2026-12-13): accepting an item needs the task in the owner's words; work orders
for a coding session (`--feedback-export`); draft replies that go out when the fix is live; a
deploy job that reads `Feedback: #N` commit trailers and has the new build mark those items
fixed, with the version; a status history on every item; a sweep that closes old items. The
procedure is [docs/feedback-work-orders.md](../../feedback-work-orders.md).

Decided while building phase 3:

- **The build marks its own fixes.** `--feedback-fixed` runs inside the deployed container and
  refuses unless that build was made from the commit named. The version shown to the player is
  the build's own, not a value passed in.
- **Export is two steps.** With no numbers it lists what is waiting and records nothing; work
  orders are produced only for items named. That is the "promote" gate on the workstation, in
  addition to accepting in the app.
- **A reply for a fix is staged, then sent by the deploy.** The security review asked that the
  reply be a consequence of the deploy and not of an agent. The owner stages the text; nothing
  else can.
- **The page policy was tightened now** (`form-action`, `base-uri`, `frame-ancestors`,
  `object-src`, and `nosniff` on every response); the review had it as optional at launch.
- **One sentence at the point of entry** says who reads feedback and that an AI coding
  assistant may be used.

**After phase 3, by the owner's decision (2026-12-13): the board is shared.** The reviews
recommended feedback private to the sender and the owner. The owner chose the MARK-H way
instead: while the players are effectively helping with development, everyone seeing what has
been reported and suggested is worth more. Every signed-in player can read every item, its
pictures and its published replies; only the sender and the owner can write on one. What stays
private is what the reviews most wanted private: the snapshot, internal notes, drafts, the task
line, and anything still in quarantine (an item from someone the owner does not know is not
shown to others until he releases it). `Feedback:SharedBoard=false` returns to the private
board. The sentence at the point of entry now says other players can read what is sent.

Not built, and not scheduled: GitHub Issues as the queue (it needs the security review's
conditions first), pre-triage notes by an agent, and running the browser smoke test in CI.
The confined session in step 3 of the procedure is described, not enforced by tooling.

