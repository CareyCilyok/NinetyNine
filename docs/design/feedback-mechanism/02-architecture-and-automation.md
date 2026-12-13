# Feedback mechanism: architecture and automation

Status: design draft, 2026-12-13. Architecture member of the three-person team (UX and security write their own parts; hand-offs are in section 6).
Scope: data model, services, layering, capture, and the automation loop. Nothing under `src/` or `tests/` was changed.

Conventions in this document: "verified" means I read it in the file named; "not verified" means inferred or taken from search results. The reference system is the owner's other project, read-only. It is described as a pattern in my own words; no code, content, names or site names are carried over.

---

## 0. Findings that change the plan

These are facts about 99 as it stands that the design has to respect.

1. **The repository is public** (`gh repo view`: `visibility: PUBLIC`). A GitHub issue per feedback item would publish player-written text, permanently, on the open internet. Shape (b) below must therefore file owner-approved work orders, not raw player text, or use a private queue.
2. **Registration is open and the site is HTTP only.** Anyone can write the text that an automated agent will read. Any design in which that text reaches an agent holding write access to production is a remote-code-execution design with a social-engineering front end. This rules out shape (c).
3. **The deploy workflow has no test step.** `.github/workflows/deploy.yml` has three jobs: `build-and-push`, `deploy`, `smoke-test` (a `/healthz` curl). A push to `master` builds and deploys with no `dotnet test`, no build with warnings as errors beyond what the Dockerfile does, and no `ux-smoke.mjs`. Automating fixes on top of this means automating untested production deploys. A pull-request CI workflow is a prerequisite, not an extra.
4. **Production probably does not know its own commit.** Local builds carry `AssemblyInformationalVersion = 1.0.0+<sha>` (verified in `src/NinetyNine.Web/obj/*/NinetyNine.Web.AssemblyInfo.cs`; the SDK appends the commit when `.git` is present). `.dockerignore` excludes `.git/` (verified) and the `Dockerfile` declares only `ARG RID` (verified by grep). So the image very likely reports plain `1.0.0`. Not verified against a running container; check with `docker exec ninetynine-web-1 ...` or read `/healthz`. "Fixed in version X" needs this fixed first (section 5.4).
5. **Repository secrets include the Atlas connection string and the VM SSH key** at repository scope (header comment in `deploy.yml`). Any workflow that can run code on a branch in this repo can be written to read them. Section 5.6 covers the mitigation (environment-scoped secrets).
6. **The scoring screen binds digit keys to ball taps** (`data-nn-key`, `wwwroot/js/play-session.js`, per CLAUDE.md). A feedback text box on or over that page must not leak keystrokes into the frame. I did not read the key handler; the check is on the build plan.
7. **A dead circuit is exactly when players most need to report a bug** (DEF-012 class: "every interactive page rendered perfectly and did nothing"). The submit path must not depend on the Blazor circuit. This drives the endpoint design in section 3.

---

## 1. The reference system as built

### 1.1 Mechanism

- **Capture**: a drawer in the top bar. Fields: category, one-line title (300 chars), markdown details with attachments (10 MB cap, type sniffed from bytes, images inline, SVG/HTML/executables refused). The server stamps the page route and the app version (assembly informational version). Identity is server-resolved; the command carries no submitter.
- **Defects only** also get a diagnostic snapshot: the submitter's own recent application-log and audit rows (bounded: 50 and 25), captured default-deny (nothing is captured if the actor cannot be resolved; never a global slice), stored in a separate 1:0..1 table that the browse read path never joins or reads.
- **Number**: every item has a permanent integer. People quote it ("Feedback 042").
- **Visibility**: every tester can browse every item and its notes thread. Triagers see the diagnostic.
- **Lifecycle**: `new`, `discuss`, `cleared`, `held`, `exported`, `closed`. Triagers move items; `new` is only ever set at insert. `held` is unconditionally excluded from every export. `cleared -> exported` happens only via the export that writes a disclosure audit row, atomically with the flip.
- **Concurrency**: a `row_version` counter on the item and the note; bulk transitions report per-row outcomes (updated, conflicted, missing) rather than failing the batch.
- **Retention**: a background service purges diagnostic snapshots older than N days independently of the parent's soft delete.
- **Tooling around it** (human courier, by design, because production is isolated): admin exports a ZIP; the ZIP is carried to the dev machine by a commit to a scratch folder; a script regenerates a tracker document with authors reduced to roles and names/logins/attachment links scrubbed; replies are drafted in the repository in a table with copy buttons and pasted into the board by hand; the owner then reads the next export to see which replies were posted and deletes their rows.

### 1.2 What the migration history teaches

Read in order (0001, 0003, 0018, 0033, 0054, 0069). Each later migration is something the first design lacked.

| Migration | Added after the fact | Lesson for 99 |
|---|---|---|
| 0001 | Item table, separate purgeable diagnostic table, CHECK-constrained category and status, soft delete, row_version, keyset-ordered indexes | The core was right: diagnostic apart from the item, optimistic concurrency from day one. Keep. |
| 0003 | A fifth category (a request to correct shared reference data) | The category set grows, and a category can mean "route to a specific person". In Mongo there is no CHECK to widen, so the closed set lives in the Model; adding a value is a code change only. 99 equivalent: venue data corrections. |
| 0018 | A notes thread between triager and submitter | A one-way inbox is not enough; the first thing a triager needs is to ask a question. Ship notes in slice 1. |
| 0033 | A `discuss` status | `new`, `held`, `cleared` could not say "looked at, waiting on something". 99 splits this: `NeedsInfo` (waiting on the player) is distinct from owner deliberation (which needs no status; it is just `New` with an internal note). |
| 0054 | A permanent human-visible number, backfilled in submit order | A GUID cannot be spoken. Start with the number. Never reuse. A rolled-back submit burns one. After any restore the sequence must be reset above max. 99 needs the Mongo equivalent (section 2.3). |
| 0069 | Who is working an item, three columns all-or-nothing, keyed by stable id not by username | Two triagers answered the same item twice. A claim is not a status. 99's agent is a second "triager" that can collide with the owner, so the claim must exist from the start, and 99 adds an expiry (lease) so a crashed agent cannot wedge an item. |

Other lessons from the code and process that 99 should adopt on day one:

- **Define status literals once** and test the set against the persistence layer (the reference had a security-relevant literal duplicated in two places). In 99: an enum plus a transition table, with a table-driven test.
- **Make the sensitive status structurally excluded** from export, in one place, with a test. 99's equivalent is `Held`.
- **Atomic selection-and-flip** for exports so the bundle and the audit record cannot diverge. 99's equivalent is the work-order export plus claim (section 5).
- **Notes need a visibility** (internal versus shown to the submitter). In the reference all notes are public to testers; that is acceptable inside a vetted isolated cloud and is not acceptable in 99.
- **Drafted replies need an approval step.** The reference's reply flow is manual and the owner never loses control of what is said; automation must not remove that.
- **"Fixed in version X" was never in the data.** The tracker's own instructions say to close shipped items "with a note naming the release", by hand, and keep a separate queue of replies owed after the next release. That is the manual join the automation replaces, and it is the single most valuable field to model.
- **Reply delivery to the submitter**: from what I read, the submitter learns of a reply by returning to the board. I did not find a push to the submitter; not verified. 99 has in-app notifications already and should use them.

---

## 2. The 99 design

### 2.1 Layering and files

Follows the strictly one-way `Model <- Repository <- Services <- Web`. One repository per collection.

| Layer | New files (proposed) |
|---|---|
| `NinetyNine.Model` | `FeedbackItem`, `FeedbackNote`, `FeedbackDiagnostic`, `FeedbackAttachment`, `FeedbackClaim`, `FeedbackLinkedChange`, enums `FeedbackCategory`, `FeedbackStatus`, `FeedbackResolution`, `NoteVisibility`, `FeedbackActorKind`; `FeedbackTransitions` (the allowed-transition table and the who-may rule) |
| `NinetyNine.Repository` | `IFeedbackRepository`/`FeedbackRepository`, `IFeedbackNoteRepository`/`FeedbackNoteRepository`, `IFeedbackDiagnosticRepository`/`...Repository`, `IFeedbackFileStore`/`GridFsFeedbackFileStore` (bucket `feedback_files`); class maps in `BsonConfiguration`; indexes in `NinetyNineIndexes`; `INinetyNineDbContext` gains four collection accessors |
| `NinetyNine.Services` | `IFeedbackService`/`FeedbackService`, `IFeedbackAccess` (triager check), `FeedbackOptions`, `Maintenance/FeedbackMaintenance` (export, link, mark-fixed), additions to `SiteMaintenanceService` (inventory, backup, prune) |
| `NinetyNine.Web` | `Feedback/FeedbackEndpoints` (minimal API, like `AuthEndpoints`), `Components/Pages/Feedback/*` (UX), `wwwroot/js/feedback-capture.js`, owner commands in `Program.cs` |

No new project. The service sits in `NinetyNine.Services` beside `NotificationService`, which it calls.

### 2.2 Model shapes

Enums persist as strings (the existing convention: `EnumRepresentationConvention(BsonType.String)`, verified in `BsonConfiguration.cs:42-47`). That makes the "append only, never renumber" hazard that `GameDiscipline` has disappear for these enums; new values are additive.

```csharp
namespace NinetyNine.Model;

public enum FeedbackCategory { Bug, Idea, Question, Other }   // set grows; see 1.2 row 0003

public enum FeedbackStatus
{
    New,        // submitted; set at insert only
    NeedsInfo,  // waiting on the submitter
    Accepted,   // owner approved this for work. The ONLY status automation may act on.
    Held,       // sensitive or not for automation. Excluded from every export/work order.
    Resolved,   // has a Resolution; player-visible outcome; reopenable by the submitter for 14 days
    Closed      // terminal
}

public enum FeedbackResolution { Fixed, Answered, Duplicate, WontDo, CannotReproduce }

public enum NoteVisibility
{
    Internal,   // owner / agent working notes. Never shown to the submitter.
    Draft,      // proposed player-facing reply, awaiting the owner's approval
    Published   // shown to the submitter; produces a notification
}

public enum FeedbackActorKind { Submitter, Triager, Agent, System }

public sealed class FeedbackItem
{
    public Guid FeedbackId { get; set; } = Guid.NewGuid();
    public int Number { get; set; }                    // permanent, from the counter; unique index
    public FeedbackCategory Category { get; set; }
    public string Title { get; set; } = "";            // 1..120, plain text
    public string Body { get; set; } = "";             // 1..4000, plain text (no markdown/HTML in v1)
    public Guid SubmitterId { get; set; }              // PlayerId. No copied display name: resolve at read.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public FeedbackStatus Status { get; set; } = FeedbackStatus.New;
    public FeedbackResolution? Resolution { get; set; }      // non-null iff Status is Resolved or Closed-after-Resolved
    public DateTime? ResolvedAt { get; set; }
    public int? DuplicateOfNumber { get; set; }              // iff Resolution == Duplicate

    public long RowVersion { get; set; }                     // optimistic concurrency; see 2.4

    public FeedbackContext Context { get; set; } = new();    // always-captured, small, non-sensitive
    public bool HasDiagnostic { get; set; }                  // existence flag; payload is a separate collection
    public List<FeedbackAttachment> Attachments { get; set; } = new();   // max 3

    public FeedbackClaim? Claim { get; set; }                // one worker or none; all-or-nothing
    public FeedbackLinkedChange? Change { get; set; }        // the issue / PR / commit / deployed version
    public DateTime? LastPlayerVisibleEventAt { get; set; }  // drives "unread" badges without a join
}

public sealed class FeedbackContext
{
    public string? Route { get; set; }          // PATH ONLY, allowlisted pattern, never a query string
    public string AppVersion { get; set; } = "";// server-stamped, never client-supplied
    public string? Viewport { get; set; }       // "390x844@3"
    public string? FormFactor { get; set; }     // Phone | Desktop (coarse; not the user-agent string)
}

public sealed class FeedbackAttachment
{
    public string FileId { get; set; } = "";    // GridFS id in bucket feedback_files
    public string ContentType { get; set; } = "image/webp";   // always the re-encoded type
    public long Bytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class FeedbackClaim               // a lease, not a status
{
    public FeedbackActorKind Kind { get; set; } // Triager or Agent
    public string By { get; set; } = "";        // PlayerId string for a triager, run id for an agent
    public DateTime Since { get; set; }
    public DateTime ExpiresAt { get; set; }     // agent leases: 2 hours; renewable
}

public sealed class FeedbackLinkedChange
{
    public int? IssueNumber { get; set; }
    public int? PullRequestNumber { get; set; }
    public string? FixCommit { get; set; }      // full sha of the merge commit on master
    public string? FixedInVersion { get; set; } // the deployed AssemblyInformationalVersion, set only after verification
    public DateTime? DeployedAt { get; set; }
}

public sealed class FeedbackNote
{
    public Guid NoteId { get; set; } = Guid.NewGuid();
    public Guid FeedbackId { get; set; }
    public FeedbackActorKind AuthorKind { get; set; }
    public Guid? AuthorPlayerId { get; set; }   // null for Agent/System
    public string AuthorLabel { get; set; } = "";   // "Player", "Owner", "Automation", "System"; never a display name
    public NoteVisibility Visibility { get; set; }
    public string Body { get; set; } = "";      // 1..2000, plain text
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class FeedbackDiagnostic         // _id == FeedbackId; TTL on CapturedAt
{
    public Guid FeedbackId { get; set; }
    public int SchemaVersion { get; set; } = 1;
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;
    public string CircuitState { get; set; } = "Unknown";   // Connected|Reconnecting|Disconnected|Failed|Unknown (client-reported)
    public DiagnosticPlayContext? Play { get; set; }
    public List<string> ClientErrors { get; set; } = new();  // last 20, each truncated to 300 chars, scrubbed
}

public sealed class DiagnosticPlayContext
{
    public Guid? GameId { get; set; }           // server-verified: submitter is the owner/participant
    public Guid? MatchId { get; set; }
    public int? ActiveFrameNumber { get; set; } // server read from the game, not trusted from the client
    public bool? IsEfren { get; set; }
    public int? RunningTotal { get; set; }
    public HalfFrame? Entry { get; set; }       // client mirror of the unsaved frame
}

public sealed class HalfFrame
{
    public bool BreakBonus { get; set; }
    public bool BreakScratch { get; set; }
    public List<int> Balls { get; set; } = new();   // validated subset of 1..9
}
```

Invariants (in `FeedbackItem`/`FeedbackTransitions`, enforced by the service, tested in `Model.Tests`):

- `Number >= 1`; `Title` 1..120 after trim; `Body` 1..4000; `Attachments.Count <= 3`.
- `Resolution` is non-null exactly when `Status` is `Resolved`, or `Closed` having passed through `Resolved`. `DuplicateOfNumber` non-null exactly when `Resolution == Duplicate`, and refers to a different existing number.
- `Claim` is all-or-nothing (Kind, By, Since, ExpiresAt) and `ExpiresAt > Since`.
- `Change.FixedInVersion` is non-null only when `Status` is `Resolved`/`Closed` with `Resolution == Fixed`.
- Notes are append-only: there is no edit and no delete in the service surface.
- A `Published` note is the only thing that produces a player notification.

Status lives in the Model, not the database: Mongo has no CHECK, so `FeedbackTransitions` is the single definition and `FeedbackTransitionTests` pins it (the reference needed a parity test against the CHECK; 99's equivalent is a test against the transition table and the enum).

### 2.3 Collections, embedding, indexes, number allocation

| Collection | Contents | Why separate or embedded |
|---|---|---|
| `feedback_items` | `FeedbackItem` with `Context`, `Attachments`, `Claim`, `Change` embedded | Embedded parts are bounded (max 3 attachments, one claim, one change) and always read with the item. |
| `feedback_notes` | `FeedbackNote` | Unbounded and appended concurrently by player, owner and agent. A plain insert never contends on the item document and never nears the 16 MB limit. |
| `feedback_diagnostics` | `FeedbackDiagnostic` (`_id` = FeedbackId) | Purgeable by TTL, never read by the list/detail path (the reference's best idea). Gated read path only. |
| `counters` | `{ _id: "feedback", seq: n }` | Atomic allocation of `Number`. Name it generically; other features may need it. |
| GridFS bucket `feedback_files` | Re-encoded images | A **separate bucket from avatars**: `GridFsAvatarStore` uses the default `fs` bucket (verified, `GridFsAvatarStore.cs` header comment), so a different bucket gives separate retention and keeps `fs.*` avatar semantics untouched. |

Ids: use string-serialized Guids as existing class maps do (`GuidSerializer(BsonType.String)`, `BsonConfiguration.cs:93,123,145`) so exports are readable.

Indexes, all in `NinetyNineIndexes.EnsureAsync` and nowhere else:

- `feedback_items`: unique `{ number: 1 }`; `{ submitterId: 1, createdAt: -1 }` (my feedback); `{ status: 1, createdAt: 1 }` (the queue).
- `feedback_notes`: `{ feedbackId: 1, createdAt: 1 }`.
- `feedback_diagnostics`: TTL on `capturedAt`, 30 days (`FeedbackOptions.DiagnosticRetentionDays`). This replaces the reference's hourly/daily background purge with a native Mongo mechanism: no `BackgroundService`, no failure-retry logic. The TTL monitor runs about once a minute; deletion is not instantaneous.
- Do not add more. At six accounts the whole collection is tens of rows; extra indexes are noise.

**Warning that will bite**: `EnsureNinetyNineIndexesAsync` is deliberately uncaught and the host fails fast on a rejected index (CLAUDE.md, `Program.cs`). Mongo rejects a `createIndexes` whose options differ from an existing index of the same name (`IndexOptionsConflict`). Changing `DiagnosticRetentionDays` later therefore crashes production at startup unless the code uses `collMod` for the TTL or drops and recreates it. Build the TTL index creation to tolerate that case (catch the conflict for this index only and issue `collMod`).

**Number allocation.** Mongo has no identity column. Use a counter document and one atomic operation:

```csharp
// FindOneAndUpdate on counters: filter {_id:"feedback"}, update {$inc:{seq:1}},
// options: IsUpsert = true, ReturnDocument = After.  Result.seq is the number.
```

- Single-document `$inc` is atomic; no transaction needed (and Atlas is a replica set, so transactions exist, but they are not warranted).
- The first-ever call can race on the upsert and one caller gets a duplicate-key error on `_id`. Retry once.
- Allocate the number, then insert the item. A failed insert burns a number. That matches the reference (a rolled-back submit burns one) and is acceptable: numbers are never reused.
- A unique index on `number` is the backstop.
- **Restore safety** (the reference's 0054 warning): at startup, after indexes, run `$max` on the counter against `max(number)` of `feedback_items` so a restore from `--backup` cannot leave the counter behind. Idempotent, cheap, runs once.
- Do not use `max(number)+1` with retry-on-unique-violation: it serializes poorly and wastes inserts under burst.

**Mapping the existing `--backup` command**: `SiteMaintenanceService.BackupAsync` copies "every collection" (CLAUDE.md). I did not read whether it enumerates collections dynamically or from a fixed list, nor whether it includes GridFS bucket collections (`feedback_files.files/.chunks`). Not verified; part of the impact review (section 2.7). Attachments that are in GridFS but not in the backup are an unrecoverable gap.

### 2.4 Concurrency

Reuse the reference's pattern in Mongo terms: `RowVersion` is a long on the item, and every mutation is `UpdateOne(filter: {_id, rowVersion: n}, update: {..., $inc: {rowVersion: 1}, $set: {updatedAt}})`. Zero matched documents means stale: return `ServiceResult.Failure("FeedbackStaleVersion")`. Never swallow it. Note appends do not touch the item's `RowVersion`; they only bump `lastPlayerVisibleEventAt` (a separate `$set` that does not use the version guard, since it is monotonic).

### 2.5 Status set, transitions, who may do what

```
New        -> NeedsInfo | Accepted | Held | Resolved(Answered|Duplicate|WontDo|CannotReproduce)   [Triager]
NeedsInfo  -> New                                                                                  [Submitter reply, System on reply]
NeedsInfo  -> Accepted | Held | Resolved(...)                                                      [Triager]
NeedsInfo  -> Closed                                                                               [System, 30 days with no player reply]
Accepted   -> NeedsInfo | Held | Resolved(Duplicate|WontDo|CannotReproduce|Answered)               [Triager]
Accepted   -> Resolved(Fixed)                                                                      [System, only via the verified post-deploy step; Triager manually with FixedInVersion required]
Held       -> New                                                                                  [Triager]  (release)
Held       -> Resolved(...) | Closed                                                               [Triager]
Resolved   -> New                                                                                  [Submitter, within 14 days of ResolvedAt: "not fixed"]
Resolved   -> Closed                                                                               [System after 14 days; Triager any time]
Closed     -> (terminal)
```

| Action | Submitter | Triager | Agent | System |
|---|---|---|---|---|
| Create | yes | yes | no | no |
| Add `Published` note on own item | yes | yes (to any) | no | no |
| Add `Internal` or `Draft` note | no | yes | yes (on `Accepted` or `New`) | yes |
| Approve a `Draft` (-> `Published`) | no | **yes, only** | no | no |
| `New/NeedsInfo -> Accepted` | no | **yes, only** | **never** | no |
| Release `Held` | no | yes | no | no |
| Set `Resolved(Fixed)` | no | yes (manual) | no | yes (post-deploy) |
| Claim / release | no | yes | yes (lease) | expiry sweep |
| Link issue/PR | no | yes | yes | yes |
| Reopen from `Resolved` | yes (14 days) | yes | no | no |

Two invariants carry the security argument and get their own tests: **only a Triager can set `Accepted`**, and **an `Agent` can never publish a note that reaches a player**. An agent writes `Draft`; the owner approves.

Rejecting an unauthorized read of someone else's item returns `FeedbackNotFound`, not "forbidden", to avoid enumerating numbers.

### 2.6 "Owner / triage" with no role system

Options considered:

| Option | Mechanism | Cost |
|---|---|---|
| A. Config list of display names | `Feedback:Triagers=["Weatherby66"]` | Display names are sign-in handles and can be released and re-registered if an account is deleted; open registration means a squat. Weak. |
| B. `Player.IsSiteOwner` flag (or `Roles`) | Model change on `Player` | Triggers the full impact review: `CurrentPlayerSchemaVersion` bump, seeder reconcile (`ReconcileSeededPlayersAsync`), `mock-*.schema.json`, `MockDataExporter`, snapshots, `ModelEntityTests`, every player projection that might leak it, and the user-lifecycle code. Largest blast radius for a one-person need. |
| **C. Config list of PlayerIds (recommended)** | `Feedback:TriagerPlayerIds=[guid,...]`, bound to `FeedbackOptions`, checked per call by `IFeedbackAccess.IsTriager(Guid playerId)` | One Guid in the VM `.env`; no Model change; cannot be set through any UI or API; revoke by editing config and restarting; checked at the service layer on every call, never baked into the auth cookie (so it cannot go stale in a session). |

What C costs: finding the Guid (add `--feedback-whoami <displayName>` to the owner commands, which prints the PlayerId); a restart to change the list (env-bound options do not hot-reload unless `IOptionsMonitor` is backed by a reloadable source; a restart is acceptable at this scale); no in-app way to grant triage; if the account is ever deleted the config silently names nobody (the CLI should warn when the list resolves to zero live players). It fails closed: empty list means nobody can triage, and the CLI still can.

The CLI is a separate principal: `docker exec` on the VM is root-equivalent trust, so owner commands run as `FeedbackActorKind.Triager` with `AuthorLabel = "Owner (CLI)"`, through the same state machine. A narrower `Agent` CLI mode (`--as-agent`) is available so a Claude Code session in shape (a) can be given commands that cannot Accept (section 4a).

### 2.7 What to capture on 99, and what never

| Field | Source | Trust | Notes |
|---|---|---|---|
| Route (path only) | Client reports `location.pathname`; server re-validates against an allowlist of route patterns | Client | Never the query string: verification and reset links carry tokens. Routes outside the allowlist (`/auth/*`, `/settings/password`, anything with a token segment) are stored as `(redacted)`. |
| App version | Server: `AssemblyInformationalVersion` of the entry assembly | Server | Never client-supplied. Requires the build fix in 5.4 to carry a commit. |
| Viewport, DPR, form factor | `feedback-capture.js` | Client | Coarse; `Phone`/`Desktop` rather than a user-agent string. |
| Circuit state | `reconnect-ui.js` already tracks reconnects; expose the last state to `feedback-capture.js` | Client | I did not read `reconnect-ui.js`; how it exposes state is not verified. The capture script may instead observe the Blazor reconnect modal state. |
| Game id, match id, frame number, Efren flag, running total | Server: parse ids from the route, load via `IGameService`/`IMatchService`, **only if the submitter is the owner or a player in it** | Server | Frame number is the game's active frame from the database, not a client claim. |
| Half-entered frame | The client mirror that `play-session.js` already writes to `localStorage` on every tap (prefix + key; verified at lines 20-26 of the file) | Client | Validate shape: booleans, balls a subset of 1..9. Read-only: the feedback script must never write that key. It cannot read the circuit-side `FrameEntryBuffer` from a layout-level dialog anyway (it is a field of the page component, `Web/Services/FrameEntryBuffer.cs`); the mirror is also the version that survives a dead circuit, which is the case that matters. |
| Last client errors | `feedback-capture.js` ring buffer: `window.onerror`, `unhandledrejection`, and the Blazor "unhandled error" banner text | Client | Last 20, 300 chars each, scrubbed of emails/long hex tokens before storage. |
| Server log lines for this player | Phase 5 only | Server | Needs a ring-buffer `ILoggerProvider` keyed by circuit/player. Defer; DEF-021 shows production logs already leak emails. |

**Never captured** (allowlist, not blocklist: capture only the fields above, and anything else the client sends is dropped):
cookies and auth tokens; antiforgery tokens; query strings and fragments; circuit id; IP address; full user-agent string; any form field value; any `localStorage` key other than the play-session entry; email addresses (DEF-021); other players' names, scores or frames (a match capture records the match id and the submitter's own seat; opponents' data stays in the match); anything on `/auth/*` or `/settings/*`; screenshots of the page by the app itself (an attachment is something the player chooses).

### 2.8 Services and Web

```csharp
public interface IFeedbackService
{
    Task<ServiceResult<FeedbackReceipt>> SubmitAsync(Guid playerId, SubmitFeedback request, CancellationToken ct = default);
    Task<ServiceResult<IReadOnlyList<FeedbackSummary>>> ListMineAsync(Guid playerId, CancellationToken ct = default);
    Task<ServiceResult<FeedbackView>> GetAsync(Guid actorPlayerId, int number, CancellationToken ct = default);   // own, or triager
    Task<ServiceResult> AddNoteAsync(FeedbackActor actor, int number, string body, NoteVisibility visibility, CancellationToken ct = default);
    Task<ServiceResult> TransitionAsync(FeedbackActor actor, int number, FeedbackStatus to, FeedbackResolution? resolution,
                                        int? duplicateOf, long rowVersion, CancellationToken ct = default);
    Task<ServiceResult> ApproveDraftAsync(FeedbackActor actor, int number, Guid noteId, CancellationToken ct = default);
    Task<ServiceResult> ClaimAsync(FeedbackActor actor, int number, TimeSpan lease, CancellationToken ct = default);
    Task<ServiceResult> ReleaseAsync(FeedbackActor actor, int number, CancellationToken ct = default);
    Task<ServiceResult> LinkChangeAsync(FeedbackActor actor, int number, int? issue, int? pr, CancellationToken ct = default);
    Task<ServiceResult<int>> MarkFixedAsync(string version, string commit, IReadOnlyList<int> numbers, CancellationToken ct = default); // System only
}
public sealed record FeedbackActor(FeedbackActorKind Kind, Guid? PlayerId, string Label);
```

`ServiceResult` error codes (stable PascalCase, per convention): `FeedbackNotFound`, `FeedbackInvalidTransition`, `FeedbackStaleVersion`, `FeedbackForbidden` (reserved for the CLI path; players get `FeedbackNotFound`), `FeedbackRateLimited`, `FeedbackQuotaExceeded`, `FeedbackTooLong`, `FeedbackAttachmentRejected`, `FeedbackClaimHeld`, `FeedbackDuplicateInvalid`. Expected failures do not throw.

**Where capture plugs in, and the render-mode consequence.** Static SSR is the default; only four pages and the sidebar island are interactive. The layout is static (`MainLayout.razor` states the Sidebar child is the interactive island). The feedback launcher and dialog should be:

- Plain server-rendered markup in the layout: a native `<dialog>` or an equivalent, with a `<form method="post" enctype="multipart/form-data" action="/feedback">`, antiforgery token included, plus `feedback-capture.js` that fills hidden fields and handles open/close.
- Submitted to a **minimal-API endpoint** `POST /feedback` in `Web/Feedback/FeedbackEndpoints.cs`, the pattern `AuthEndpoints` and `AvatarEndpoint` already use (the avatar endpoint already has its own rate-limit policy, so there is precedent).
- **Not a Blazor component bound to the circuit.** Reasons: (1) it works when the circuit is dead or reconnecting, which is when bug reports matter; (2) it adds no render work, no `StateHasChanged`, and no focus or event handling inside the `InteractiveServer` scoring pages, which are tuned to have nothing scroll and no control move; (3) a layout-level component cannot reach the page's `FrameEntryBuffer` regardless; (4) it avoids making every page interactive just for this.
- The result page, "My feedback" list and item thread can be static SSR pages (reads and simple form posts for replies). No page needs `@rendermode InteractiveServer` in phase 1-3. The sidebar's unread badge already comes from notifications.

Constraint for the play pages: the key handler (`data-nn-key` listeners in `play-session.js`) must ignore keydown events whose target is within the feedback dialog or any `input`/`textarea`/`select`/`[contenteditable]`. I did not read the handler; verify, and add a case to `ux-smoke.mjs`: type `1999` into the feedback box on the scoring screen and assert the frame did not change. The launcher must also take no layout space on `.nn-play` (the `:has(.nn-play)` rules in `app.css`); UX decides where it lives.

**Rate limiting.** The two existing policies (`auth`: 10/min; avatar: 20/min) are fixed-window and **global, not per-user** (comment at `Program.cs:134`). That is not adequate for a write path any stranger can reach. Add `feedback` as a partitioned limiter keyed by the signed-in PlayerId (IP fallback): 5 submissions per hour and 20 per day per player, plus a global ceiling (say 100/day) as a circuit breaker that returns 429 and logs one line. Add a per-player quota of 20 items in `New`/`NeedsInfo` and a request body cap on the endpoint (about 12 MB for 3 images). Attachment decoding is a native SkiaSharp decode (the same exposure as avatars); the limiter must run before the decode.

**Notifications (reuse, do not duplicate).** `INotificationService.NotifyAsync(playerId, type, message, linkUrl)` (verified signature). New types: `FeedbackReply`, `FeedbackStatusChanged`, `FeedbackFixed`, and to the triager `FeedbackSubmitted`. Messages are fixed templates ("Feedback #42 has a reply", "Feedback #42 is fixed in the latest update") with `LinkUrl = /feedback/42`. The text of a reply stays on the authenticated page; do not put reply text in the notification row. The existing poller/hub then delivers within its 30-second poll if the player is connected, or the unread count shows at next load. I read the `INotificationService` interface, not the poller or hub implementation; delivery latency is not verified.

### 2.9 CLAUDE.md impact-review touchpoints this triggers

| Touchpoint | What to do |
|---|---|
| Model layer is the schema of record | New entities and enums as above; `Model.Tests`: invariants, `FeedbackTransitionTests` (table-driven over every status x actor x target), default-value coverage in `ModelEntityTests`. |
| JSON Schema + mock-data triplet | Add `mock-feedback.json`, `mock-feedback.schema.json`, and a validation test (the rule requires it for new mock data). Content: a dozen items across every status, with notes, no real names. Extend `MockDataSchemaValidationTests`. |
| `MockDataExporter` | Add the feedback mirror so the exporter still emits valid records. |
| Snapshots | Regenerate (`REGEN_MOCK_SNAPSHOT=1 ... MockDataSnapshotRegen`) and commit the diff. |
| Seed modes | `Development`: seed the mock feedback. `Beta` and `Production`: seed **none**. The reconcile-based `DataSeeder` must not touch real feedback; mock feedback is attributed to mock players only. `CurrentPlayerSchemaVersion` does not change under option C. |
| `--inventory` | Add counts by status/category, open claims, oldest `New`, attachments count and bytes, diagnostics count. |
| `--backup` | Verify it covers the four collections and the `feedback_files` GridFS collections; add them if it enumerates a fixed list (not verified). |
| `--prune` | Mock feedback goes with the mock roster; real players' feedback must never be pruned. Dry-run output lists feedback counts. Delete the GridFS files of pruned items. |
| `--reset-password` | No change. |
| New owner commands | `--feedback-whoami`, `--feedback-list`, `--feedback-show`, `--feedback-reply`, `--feedback-status`, `--feedback-export`, `--feedback-link`, `--feedback-fixed` (section 5), under `Services/Maintenance`, wired in `Program.cs` beside the existing ones. |
| BSON class maps | `BsonConfiguration.cs`: maps for the four types; `SetIgnoreExtraElements` for forward compatibility (the diagnostic schema will change). |
| Indexes | `NinetyNineIndexes` only, including the TTL conflict handling above. Keep the scoped `NinetyNineDbContext` constructor free of I/O (DEF-020). |
| Repositories, DI | One repository per collection; `DependencyInjection.cs` in Repository and Services. |
| Services consuming the entity | `NotificationService` types; user lifecycle (account deletion: anonymize `SubmitterId`, delete attachments and diagnostics; open question 7). |
| UI | UX member's pages; bUnit tests for each page state. |
| Smoke | `ux-smoke.mjs`: submit from the scoring screen with a half-entered frame, assert capture, assert digit keys in the box do not tap balls, assert the dialog works after the circuit is killed. `docs/smoke-test-checklist.md` gets a feedback section. |
| Docs and memory | `CLAUDE.md` collections list and notification types; `docs/architecture.md`; `docs/deployment.md` (new commands, config); `docs/defects.md` if anything surfaces; memory file for the feature. |
| Repository.Tests (Testcontainers) | 50 parallel `AllocateNumber` calls yield exactly 1..50; row-version conflict; TTL index creation idempotent and tolerant of option change; restore-heal of the counter. |

---

## 3. Automation: the loop

### 3.1 The loop, step by step

Stages, with who acts and whether a human gate exists. Diagram: `diagrams/feedback-loop.svg`.

1. **Submit** (player). `POST /feedback` creates the item `New`, allocates the number, stores the diagnostic and attachments, notifies the triager. Automated.
2. **Pre-triage** (optional). An agent may read `New` items and write `Internal` notes only: category sanity, likely duplicate numbers, a suggested repro. It holds no write access beyond internal notes. Automatable; low risk; deferred (phase 5).
3. **Triage** (**gate G1, human**). The owner reads the item and chooses `Accepted`, `NeedsInfo`, `Held`, or resolves it without code (answer, duplicate, won't do). On `Accepted` the owner also approves the **work order**: a short, owner-edited text that is the only thing an agent will ever see. Why a human: the item text is attacker-controlled input, and `Accepted` is the point where it becomes an instruction to a code-writing agent.
4. **Work order and issue.** The system renders the work order (title, category, route, app version, a prose repro summary derived from the diagnostic, acceptance criteria from the owner) and creates a GitHub issue labelled `feedback` and `agent-ready`, titled `[Feedback #42] ...`. Automatable after G1 (token location differs by shape).
5. **Fix** (agent). Claude Code Action on the labelled issue works a branch `feedback/42-slug`, adds or updates tests, runs the suite, opens a PR whose description contains `Feedback: #42` as a trailer line. Automatable today.
6. **CI** (automated, prerequisite). Build with warnings as errors, `Model.Tests`, `Web.Tests`, `Repository.Tests`, `Services.Tests` (Docker is available on hosted runners). `ux-smoke.mjs` in CI needs a built app, Mongo and chromium on the runner; feasible, not built; until it exists, UI changes lean harder on gate G2.
7. **Review and merge** (**gate G2, human**). The owner reads the diff, optionally runs it locally with `dotnet watch run` and `ux-smoke.mjs`, then merges. Why a human: this is the deploy decision, because a merge to `master` triggers the production deploy automatically (verified in `deploy.yml`). The agent cannot be the only reviewer of its own change; tests passing does not cover visual or rules regressions on the scoring screen.
8. **Deploy** (automated, exists). Build, push, SSH, compose up, `/healthz`.
9. **Verify and mark fixed** (automated, new). After the health check, the workflow confirms the running app's version equals the commit just deployed (`GET /version`), extracts `Feedback: #N` trailers from the commits in `before..sha`, and over SSH runs `docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-fixed --version <informational version> --commit <sha> --numbers 42,57`. That transitions `Accepted -> Resolved(Fixed)`, sets `Change.FixedInVersion`/`DeployedAt`, adds a `System` published note, and notifies the submitter.
10. **Player told** (automated). In-app notification: "Feedback #42 is fixed in the latest update". The item page shows the version and date. The player may reopen for 14 days.
11. **Close** (automated). `Resolved -> Closed` after 14 days; `NeedsInfo -> Closed` after 30 days of silence. A daily sweep in an existing hosted service or in the poller; no new infrastructure.

Free-text replies to questions: the agent (or the owner's session) writes a `Draft` note; the owner approves it (`ApproveDraftAsync`, the CLI `--feedback-reply --approve`), and only then does the player see it. The "fixed" notification in step 10 is a fixed template and needs no approval.

### 3.2 What can be automated today, and what should not be

| Step | Today | Should it be automated |
|---|---|---|
| Submit, number, store | needs phase 1 | yes |
| Notify owner of new item | needs phase 1 (in-app) | yes; push channel is an open question |
| Pre-triage notes | yes (any agent shape) | yes, internal-only |
| **Accept / hold / won't-do** | n/a | **no** (G1) |
| Create the issue/work order | yes (`gh` or API) | yes, after G1, from owner-approved text only |
| Write the fix and PR | yes (Claude Code Action `v1`, automation mode) | yes |
| Run unit/integration tests | needs a CI workflow | yes, mandatory |
| Run `ux-smoke.mjs` | not in CI today | yes once built; local until then |
| **Merge to master** | n/a | **no** (G2) |
| Deploy | exists | yes (already) |
| Verify version live, mark fixed | needs phase 3 and the build fix | yes |
| Notify the player | exists (notifications) | yes |
| LLM-written free-text reply to a player | possible | **no**, Draft plus approval |
| Email | no provider (DEF-018) | impossible today |
| Auto-merge or push to master by an agent | possible | **no** |

---

## 4. Automation shapes compared

### 4a. In-app only, owner-driven CLI

- **Moving parts**: the app (phases 1-3) and a set of owner commands run as `ssh vm 'docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --feedback-...'`. `--feedback-export --status accepted --format md|json` writes owner-approved work orders; `--feedback-reply`, `--feedback-status`, `--feedback-link` write back through `IFeedbackService`, so the state machine and the gates still apply. The owner starts a Claude Code session in the repo, points it at the exported file, and it works fixes on local branches using the full local toolchain: `dotnet watch run`, `dotnet test`, `scripts/ux-smoke.mjs`, `scripts/ux-shots.sh`.
- **Secrets**: none new. The owner's existing SSH access; Atlas credentials stay in the VM `.env`.
- **Data reach**: SSH, then `docker exec` into the running container, which connects to Atlas with the container's own connection string. The workstation never holds Atlas credentials. (Direct Atlas access from the workstation would also work if the IP allowlist admits it; not verified and not recommended.)
- **Failure modes**: the owner forgets to close the loop (mitigated by `--feedback-fixed` from the deploy workflow, which works with this shape too); exporting stale data (mitigated by `RowVersion` guard on writes); each CLI call boots the full host, including index ensure, a few seconds per invocation (same as the existing commands).
- **Principal risk**: prompt injection into the owner's own session. The export contains player-derived text, and the session on the workstation may hold the SSH key, `gh` credentials and shell access. Mitigations: export only owner-approved work-order text with fences labelling it untrusted data; do not run the session with permissions bypassed; keep the SSH key out of the session's reach by having the session write `replies.json` and the owner run one small sync script that does the `ssh` calls (`--as-agent` commands cannot Accept regardless). This is a smaller blast radius than (c) because the owner is present and the session has no standing credentials of its own, but it is a larger one than (b) in one respect: the workstation is a richer target than a throwaway runner.
- **Owner still does**: starts sessions, reviews diffs, pushes, runs sync. Everything between is the agent.
- **Cost / effort**: no recurring cost beyond his existing Claude Code use. Effort: the CLI is about a day beyond phase 1.

### 4b. GitHub Issues as the work queue (recommended target)

- **Moving parts**: (1) `Accepted` produces a work order; (2) an issue is created; (3) a workflow using `anthropics/claude-code-action@v1` in automation mode (a `prompt` input) runs on `issues: [labeled]` filtered by an `if:` on the `agent-ready` label; (4) it opens a PR; (5) CI; (6) owner merges; (7) the existing deploy; (8) the post-deploy `--feedback-fixed` step; (9) in-app notification.
- **Issue filing, two variants**:
  - **b-1, the app files it**: needs a GitHub credential in the app on the VM (a fine-grained token limited to this repo, issues write; GitHub Apps would avoid expiring tokens but cost more setup). Fully hands-off after G1. Cost: a repo-write-capable credential on an HTTP-only, open-registration host. A compromised app can create issues and apply the trigger label, which starts the agent with attacker text; G2 still holds, but it is still a standing credential on the exposed surface.
  - **b-2, the owner's workstation files it**: `scripts/feedback-file-issues.sh` runs `--feedback-export --status accepted --unfiled` over SSH, `gh issue create` per item, then `--feedback-link`. No GitHub credential on the VM. One command to run after a triage session; can also be triggered from a Claude Code session.
  - Recommend **b-2 first**, b-1 only after security signs off.
- **Public-repo hazards**: the issue is public, so its body is the owner-approved work order only (no raw player text, no names, no ids that identify a player, no diagnostic payload, no attachments). Lock the conversation at creation (`gh issue lock`), because the action reads issue comments, and on a public repo any GitHub user can comment. Or keep the queue private (a separate private repository for work orders) at the cost of Actions minutes. I did not verify the private-repo minute quota.
- **Action facts (verified from the Claude Code docs, `code.claude.com/docs/en/github-actions`)**: it needs the Claude GitHub App and either `ANTHROPIC_API_KEY` or `CLAUDE_CODE_OAUTH_TOKEN` as a repository secret; automation mode runs from a `prompt` input on any GitHub event, including `schedule`; on issue and pull-request events the triggering user must have write access (so a label applied by the app's token or by the owner qualifies; an unprivileged commenter does not trigger it); bot actors are rejected unless listed in `allowed_bots`; `claude_args` accepts `--max-turns`, `--model`, `--allowedTools`; commits made with the default `GITHUB_TOKEN` do not trigger downstream CI, so let the action authenticate as the App so CI runs on its PRs; the official App holds Contents, Issues, Pull requests **and Workflows** write permissions (a custom GitHub App with only the first three is possible per the same page). A dedicated `label_trigger` input: **not verified** (search results were secondhand); the design does not need it.
- **Secrets**: `ANTHROPIC_API_KEY` (or OAuth token) as a secret available only to the agent workflow; keep the VM SSH key and Atlas string out of that workflow (section 5.6).
- **Data reach**: the agent never touches the database. It sees the issue text and the repository. The only DB access in the loop is the post-deploy step, which already has SSH from `deploy.yml`.
- **Failure modes**: agent builds a plausible fix that passes tests and is wrong (G2); looping on its own bot activity (guarded by the action's bot check, plus `concurrency` per issue); duplicate runs (concurrency group `feedback-${{ issue.number }}`, `--max-turns`, job timeout); issue created but link-back failed (filing is idempotent: search for `[Feedback #N]` first); a fix PR merged but the trailer missing (item stays `Accepted`; the `--inventory` report lists Accepted items with a merged PR but no `FixedInVersion`); GitHub or the Anthropic API down (the item simply waits); agent edits `.github/workflows/*` (see 5.6).
- **Owner still does**: G1 triage, run the filing script (b-2), G2 review and merge.
- **Cost / effort**: API tokens per run, not measured (cap with `--max-turns`, a job timeout and a spend limit if the Console offers one; not verified) or the owner's subscription via the OAuth token (usage counts against the subscription). Public-repo Actions minutes are free on standard hosted runners as far as I know; not verified. Effort: roughly phase 4, plus the CI workflow in phase 0.

### 4c. Fully unattended

- **Moving parts**: a scheduled agent (Actions `schedule`, or a Claude Code scheduled task/cloud session; **I did not verify how Claude Code scheduled tasks or cloud sessions authenticate, what they can reach, or their limits; only the Action's `schedule` trigger is verified**) reads new feedback, triages, fixes, pushes to `master`, and replies.
- **Data reach**: the agent must read production feedback. Options: an Atlas credential in its environment (and Atlas allowlisting for runner IPs, which are dynamic), or SSH to the VM using the deploy key. An HTTP API on the app with a bearer token is out: the site is plain HTTP, the token would cross the network in clear.
- **Why not**: any person who can register can write text the agent will act on, and the agent can push to `master`, which deploys to the VM. That chain ends in code execution on the production host with the Atlas credentials in its environment, authored by a stranger's feedback text. Prompt-injection resistance is not a control I can rely on. A nominal "triage by the agent" step does not change this: the injection arrives at triage.
- **Failure modes** beyond the above: irreversible bad deploys on the real data of real players (rollback is manual, per `deploy.yml`); runaway cost; an agent replying to players with fabricated claims.
- **Recommendation**: reject. If the owner wants the unattended property for low-risk work, the safe subset is (b) with unattended pre-triage and unattended PR creation, which is already the recommended design: the human gates are two clicks, not a workflow.

### 4.1 Recommendation

Build the foundation and the CLI of (a) because (b) needs the same commands, then run (b) with b-2 filing, owner-approved work orders, and gates G1 and G2. Never (c). In (b) everything between "owner accepts" and "player is told it is live" is automated; the owner's work is two decisions per item: accept it, and merge its PR.

---

## 5. Details the loop depends on

### 5.1 Reply path with no email

In-app only: `INotificationService` to the submitter on `Published` notes, status changes to `NeedsInfo`/`Resolved`, and `FeedbackFixed`. A player who never signs in again never hears; with six accounts that is acceptable and should be stated in the UX copy ("We reply here, in the app"). If an SMTP provider is added later (DEF-018), `INotificationDeliveryService` is the existing seam (there is a `ConsoleNotificationDeliveryService`; I did not read how it is wired).

### 5.2 Commit and item linkage

- Convention: the PR description and the squash commit message end with a trailer line `Feedback: #42` (several allowed). The agent prompt and `CLAUDE.md` state it.
- The deploy workflow's `build-and-push` job uses a shallow checkout by default, so the extraction job needs `fetch-depth: 0` (or `gh api` to list the PRs for the commit). Range: `${{ github.event.before }}..${{ github.sha }}`; if `before` is all zeros or unreachable after a force push, fall back to the associated pull requests for `sha`.
- Only items that are `Accepted` and whose `Change.IssueNumber` matches are transitioned; a stray trailer for an item in another state is logged and ignored.

### 5.3 Deployed image tag

The image tag is the full commit sha (`type=sha,format=long,prefix=` in `deploy.yml`, rendered into `IMAGE_TAG`). The running app needs to report it.

### 5.4 Fix the version stamp first

- `Dockerfile`: accept `ARG SOURCE_REVISION_ID` and pass `-p:SourceRevisionId=$SOURCE_REVISION_ID` to `dotnet publish`; `docker/build-push-action` gets `build-args: SOURCE_REVISION_ID=${{ github.sha }}`. Result: `AssemblyInformationalVersion = 1.0.0+<full sha>` baked into the image, cannot drift from the tag.
- Add an unauthenticated `GET /version` (or put it in the health check data) returning the informational version. It is the same value that the public repository's commits already expose, so it leaks nothing new.
- The post-deploy step compares `/version` to `${{ github.sha }}` and retries like the existing health check; only then does it run `--feedback-fixed`. If versions do not match after the retries, items stay `Accepted` and the workflow fails visibly.
- A fallback that is simpler but weaker: pass `APP_VERSION: ${IMAGE_TAG}` through `docker-compose.yml` as an environment variable. It tracks the tag but not the binary, so prefer the baked value.

### 5.5 "Fixed in version X" semantics

`FixedInVersion` is set only by the verified post-deploy step (or by a Triager with an explicit value). A player sees "Fixed in the update of 20 Dec 2026 (version 1.0.0+3fa9c1e)". Merged-but-not-yet-deployed items show "Fix ready, going live soon" (derived from `Change.PullRequestNumber` and no `FixedInVersion`), not "fixed".

### 5.6 Secrets and the Actions trust boundary

- Move `AZURE_VM_SSH_KEY`, `AZURE_VM_HOST`, `AZURE_VM_USER`, `MONGO_CONNECTION_STRING` and the Google secrets from repository scope to the `production` **environment** (the deploy job already declares `environment: production`) with deployment branches restricted to `master`. Branch workflows (including any PR the agent opens, and any edit it makes to a workflow file) then cannot read them. This is the main structural control for the whole design.
- The CI workflow uses no secrets. The agent workflow gets only the Anthropic credential and the default token.
- A ruleset on `master`: require pull request, require the CI check, block direct push (including by apps). `CODEOWNERS` covering `.github/**`, `Dockerfile`, `docker-compose.yml`, `deploy.sh` and `scripts/` with the owner as required reviewer, and the agent prompt forbids editing them.
- Where the agent runs `ux-smoke.mjs` or any test that connects to Mongo, use Testcontainers/ephemeral Mongo, never the Atlas string.

### 5.7 Reconciling state when links fail

An idempotent `--feedback-reconcile` (also in `--inventory`) lists: `Accepted` with no issue; issue number but no PR after N days; merged PR but no `FixedInVersion`; expired claims. These are the "stuck" states of the loop; the owner looks at one report instead of tracing four systems.

---

## 6. Hand-offs

### To UX

- Submission must work with a dead circuit (static form + endpoint). No Blazor component is required to submit.
- The launcher takes no layout space on the scoring screen and the dialog must not move frame controls. Keys typed in the dialog must not reach the scoring key handler.
- Plain text, not markdown, in v1 (no HTML injection surface in the owner's triage view, in notifications, in work orders).
- No "browse all feedback". A player sees their own items, their thread, status, and "fixed in version X". Open registration makes the reference system's all-visible board unsafe here.
- Player-facing vocabulary maps from the status set: New -> "Received", NeedsInfo -> "We have a question", Accepted -> "Planned", Held -> shown as "Received" (never reveal), Resolved(Fixed) -> "Fixed in the update of ...", Resolved(other) -> reason text, Closed -> "Closed".
- Disclosure line next to the submit button listing exactly what is attached (route, app version, screen size; on the scoring screen: the frame being entered). Whether the diagnostic is opt-out, or an explicit checkbox for a bug report, is UX's call within the security member's limits.
- Attachments: up to 3 images, 5 MB each before re-encoding; show the re-encoded result is what is kept. Number shown at success and quoted in every notification.
- Owner view: there is no in-app triage screen in phase 1 (CLI only). UX may specify one for phase 5; it must be reachable only by triagers and fail closed.

### To Security (constraints and data flows)

Constraints I rely on and need confirmed or tightened:

1. Triager identity is a PlayerId list in config, checked at the service layer per call (2.6). Agent can never Accept or publish.
2. All text entering an agent passes G1: owner-approved work order, never raw player text. Issue text on a public repo is therefore also owner-approved.
3. Attachments are re-encoded images only (SkiaSharp decode and encode, strip metadata), 3 per item, size-capped, limiter before decode. Decode is a native attack surface.
4. Per-player rate limits and quotas; the existing limiters are global. HTTP-only means the session cookie and feedback bodies are sniffable today; TLS is a precondition for opening to anyone beyond the six known accounts.
5. Diagnostics: allowlist capture, 30-day TTL, gated read, never in an issue, never in a notification.
6. Account deletion semantics for feedback (open question 7).
7. Environment-scoped secrets with branch restriction; `master` ruleset; CODEOWNERS on workflow and build files (5.6).
8. The notification text is a fixed template; reply text stays behind auth. Output encoding on every page that shows player text.
9. Logging: never log feedback bodies or diagnostics (DEF-021 already shows emails in production logs).

Data flows (numbered, for the threat model):

| # | From -> To | Data | Channel | Auth |
|---|---|---|---|---|
| F1 | Player browser -> app | Feedback form, client context, images | HTTP (no TLS) | session cookie + antiforgery + per-player limiter |
| F2 | App -> Atlas | Items, notes, diagnostics, GridFS images | TLS (Atlas) | connection string in VM `.env` |
| F3 | Owner workstation -> VM -> container -> Atlas | Export/replies/status | SSH, then in-process | owner SSH key |
| F4 | Owner workstation (or app, variant b-1) -> GitHub | Owner-approved work order as an issue | HTTPS | owner `gh` login (or app token) |
| F5 | GitHub issue -> Actions runner -> Anthropic API | Work order text plus repository code | HTTPS | Anthropic credential in repo secret |
| F6 | Runner -> GitHub | Branch and PR | HTTPS | Claude GitHub App token |
| F7 | Owner -> GitHub | Merge | HTTPS | owner |
| F8 | Deploy workflow -> VM | Image pull, compose up | SSH | deploy key (environment-scoped after 5.6) |
| F9 | Deploy workflow -> VM -> container -> Atlas | `--feedback-fixed` list + version | SSH | deploy key |
| F10 | App -> player | Notification row; hub push | HTTP (no TLS) | session |

Third-party disclosure to note: the work order and repository content go to the model provider (F5). The player-derived content is limited to the owner-approved work order.

---

## 7. Diagrams

Mermaid sources and rendered SVGs live in `diagrams/`.

- Data-flow of the recommended loop: ![Feedback loop](diagrams/feedback-loop.svg) (`diagrams/feedback-loop.mmd`)
- Status state machine: ![Feedback status](diagrams/feedback-status.svg) (`diagrams/feedback-status.mmd`)

Regenerate (each SVG then needs the size fix, since `mmdc` emits `width="100%"` with no height):

```bash
cd /fast/source/repos/NinetyNine/docs/design/feedback-mechanism/diagrams
for f in feedback-loop feedback-status; do
  mmdc -i $f.mmd -o $f.svg
  python3 -c "import re,sys; p=sys.argv[1]; s=open(p).read(); m=re.search(r'viewBox=\"([-\d.]+)\s+([-\d.]+)\s+([\d.]+)\s+([\d.]+)\"',s); w,h=int(float(m.group(3))),int(float(m.group(4))); s=re.sub(r'width=\"100%\"',f'width=\"{w}\" height=\"{h}\"',s,count=1); s=re.sub(r'max-width:\s*[\d.]+px;?\s*','',s); open(p,'w').write(s)" $f.svg
done
```

---

## 8. Phased build plan

Sizes are my estimates for one engineer with Claude Code assistance; they are not measured.

| Phase | Content | Size | Value on its own |
|---|---|---|---|
| **0. Prerequisites** | PR CI workflow (build, four test projects, no secrets); `SourceRevisionId` build arg and `/version`; move deploy secrets to the `production` environment with branch restriction; `master` ruleset | 1 to 1.5 days | Untested pushes stop reaching production; the app knows its commit. Worth doing regardless of feedback. |
| **1. First slice: submit, read, reply** | Model, four collections, counter, repos, `FeedbackService` (Submit, ListMine, Get, AddNote, Transition, Claim), `IFeedbackAccess` + config, endpoint + rate limiter, minimal dialog and "My feedback" page (UX), always-captured context (route, version, viewport), triager notification, CLI `--feedback-whoami/-list/-show/-reply/-status`, inventory/backup/prune coverage, tests including the transition table and the 50-way number race | 4 to 5 days | The owner can receive, read, ask a question and reply to players, with numbers, and the players are notified. Replaces the reference system's manual courier loop entirely. |
| **2. Diagnostics and attachments** | Play-context capture, client error ring buffer, TTL collection, image attachments (GridFS bucket, Skia re-encode), mock-feedback triplet + exporter + snapshots + Development seed, `ux-smoke` cases | 2 to 3 days | Bug reports from the scoring screen carry the frame and the half-entered frame. |
| **3. Work orders and fixed-in-version** | `--feedback-export` (work-order rendering, claim), `--feedback-link`, `--feedback-fixed`, trailer extraction and post-deploy step in `deploy.yml`, `Resolved(Fixed)` with version, notification, auto-close sweep, reconcile report | 2 days | Shape (a) complete: a local Claude Code session can work accepted items, and "fixed in version X" reaches the player without hand steps. |
| **4. Issues + agent PRs (shape b-2)** | Issue filing script, `agent-ready` label gating, agent workflow with limits, CODEOWNERS, issue locking, prompt tuning, a dry run on three real items | 2 to 3 days | Accept the item and the PR appears. |
| **5. Optional** | Pre-triage notes, in-app triage page for the owner, `ux-smoke` in CI, server log ring buffer, b-1 (app files issues) after security review | 4+ days | Quality of life. |

Total through phase 4: about 12 to 15 days.

---

## 9. Open questions for the owner (with recommended answers)

1. **Is publishing owner-approved work orders as public issues acceptable, given the repo is public?** Recommend yes, with locked conversations and no player text, ids or names; if not, a private queue repository.
2. **Triager identity: PlayerId list in config?** Recommend yes (option C). Name the PlayerId(s) after `--feedback-whoami` exists.
3. **Do players see each other's feedback?** Recommend no in v1 (open registration, HTTP). Revisit with TLS and a public "what we fixed" changelog drawn from `Resolved(Fixed)` items.
4. **Is an agent ever allowed to merge?** Recommend never, and never to push `master`. Revisit only with TLS, roles, a CI that includes `ux-smoke`, and a rollback path.
5. **Subscription token or API key for the Action?** Recommend an API key limited to this repo's workflow with a spend cap if the Console supports one (not verified); the subscription token ties automation spend and rate limits to the owner's interactive use.
6. **Retention?** Recommend diagnostics 30 days (TTL), attachments deleted 90 days after `Closed`, items kept.
7. **Account deletion?** Recommend: keep the item text but replace `SubmitterId` with a tombstone, delete attachments and diagnostics immediately. Needs the user-lifecycle code read first (not read).
8. **How is the owner told of new feedback with no email?** Recommend in-app notification plus a one-line count in the CLI's `--inventory`; add a push channel (a phone-notification service) only if the owner wants it, which makes new text leave the system, so security should weigh in.
9. **Who may submit?** Recommend any signed-in player, with per-player limits and quotas, until registration is restricted (invite code or approval, a security-member decision).
10. **TLS before this ships?** Recommend yes for any public exposure. Feedback bodies, session cookies and notification text are plaintext on the wire today. This is not a blocker for the six known accounts; it is for strangers.
11. **Agent model and effort budget per item?** Recommend `--max-turns` capped low, one run per issue, a 20-minute job timeout, and the model chosen in the workflow file so a change is a reviewed diff.

---

## Sources

- Claude Code GitHub Actions documentation: https://code.claude.com/docs/en/github-actions (fetched 2026-12-13; claims labelled "verified" about the Action come from this page).
- Action repository example workflow and security notes (not fetched; referenced from the docs page): https://github.com/anthropics/claude-code-action
- Claude Code scheduled tasks and cloud sessions: **not verified**; no source consulted beyond the docs page's pointer to "Claude Code in the cloud".
