namespace NinetyNine.Model;

/// <summary>What kind of thing a player is flagging. Persisted by name; append only.</summary>
public enum FeedbackCategory
{
    /// <summary>The score, a total or a rule looks wrong.</summary>
    ScoreWrong,

    /// <summary>The app misbehaved: an error, a dead button, a lost frame.</summary>
    Broken,

    /// <summary>A suggestion.</summary>
    Idea,

    /// <summary>How does something work?</summary>
    Question,
}

/// <summary>Where a feedback item is in its life. Persisted by name; append only.</summary>
public enum FeedbackStatus
{
    /// <summary>Submitted and not yet decided.</summary>
    New,

    /// <summary>Waiting on the submitter to answer a question.</summary>
    NeedsInfo,

    /// <summary>
    /// A triager approved this for work. Only a triager can set it, and it is
    /// the only status that work may be done from.
    /// </summary>
    Accepted,

    /// <summary>Set aside by a triager: sensitive, or not for now.</summary>
    Held,

    /// <summary>Has an outcome (<see cref="FeedbackItem.Resolution"/>). The submitter may reopen it.</summary>
    Resolved,

    /// <summary>Finished. Terminal.</summary>
    Closed,
}

/// <summary>How a resolved or closed item ended. Persisted by name; append only.</summary>
public enum FeedbackResolution
{
    Fixed,
    Answered,
    Duplicate,
    WontDo,
    CannotReproduce,

    /// <summary>The submitter took it back before it was accepted.</summary>
    Withdrawn,

    /// <summary>A question to the submitter went unanswered and the item was closed.</summary>
    NoReply,
}

/// <summary>Who can read a note.</summary>
public enum FeedbackNoteVisibility
{
    /// <summary>A triager's working note. Never shown to the submitter.</summary>
    Internal,

    /// <summary>Part of the conversation the submitter sees.</summary>
    Published,

    /// <summary>
    /// A reply that is written but not sent. A triager sends it, or it is
    /// sent when the item is marked fixed by a deploy. Never shown to the
    /// submitter while it is a draft.
    /// </summary>
    Draft,
}

/// <summary>Who is acting on a feedback item.</summary>
public enum FeedbackActorKind
{
    /// <summary>The player who submitted the item.</summary>
    Submitter,

    /// <summary>A player configured as a triager, or the owner's command line.</summary>
    Triager,

    /// <summary>The application itself (timers, deploy steps).</summary>
    System,
}

/// <summary>
/// One thing a player flagged. Plain text only: nothing here is ever rendered
/// as markup. Notes are separate documents (<see cref="FeedbackNote"/>).
/// </summary>
public sealed class FeedbackItem
{
    /// <summary>Longest accepted <see cref="Body"/>.</summary>
    public const int MaxBodyLength = 4000;

    public Guid FeedbackId { get; set; } = Guid.NewGuid();

    /// <summary>Permanent, human-quotable number ("Feedback 12"). Never reused.</summary>
    public int Number { get; set; }

    public FeedbackCategory Category { get; set; }

    /// <summary>
    /// The player's words. May be empty: at the table a player flags with one
    /// tap and writes later (<see cref="NeedsWords"/>).
    /// </summary>
    public string Body { get; set; } = "";

    /// <summary>
    /// The submitting player. <see cref="Guid.Empty"/> once that account has
    /// been deleted. No display name is copied; resolve it at read time.
    /// </summary>
    public Guid SubmitterId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public FeedbackStatus Status { get; set; } = FeedbackStatus.New;

    /// <summary>Set exactly when the item is Resolved, or Closed with an outcome.</summary>
    public FeedbackResolution? Resolution { get; set; }

    public DateTime? ResolvedAt { get; set; }

    /// <summary>The item this duplicates. Set exactly when <see cref="Resolution"/> is Duplicate.</summary>
    public int? DuplicateOfNumber { get; set; }

    /// <summary>
    /// True while the item is held back because its sender is not someone a
    /// triager knows (not a triager, not a triager's friend). A quarantined
    /// item is not shown to other players, raises no notification, and cannot
    /// be accepted until a triager releases it. Set when the item is
    /// submitted, and again whenever such a sender adds words or a picture
    /// to an item that had been released, including one already accepted:
    /// the rule against accepting a quarantined item is in
    /// <see cref="FeedbackTransitions"/>, not an invariant of the item.
    /// </summary>
    public bool Quarantined { get; set; }

    /// <summary>Optimistic concurrency: every status change must name the version it read.</summary>
    public long RowVersion { get; set; }

    public FeedbackContext Context { get; set; } = new();

    /// <summary>
    /// True when a <see cref="FeedbackDiagnostic"/> was captured for this item.
    /// The snapshot itself is a separate, purgeable document that only a
    /// triager reads; it may already have expired.
    /// </summary>
    public bool HasDiagnostic { get; set; }

    /// <summary>
    /// The task, in the triager's own words, written when the item is
    /// accepted. This line, not the player's text, is what a coding session
    /// is asked to do; the player's text travels with it as evidence only.
    /// </summary>
    public string? WorkOrder { get; set; }

    /// <summary>Longest accepted <see cref="WorkOrder"/>.</summary>
    public const int MaxWorkOrderLength = 500;

    /// <summary>The change that fixed the item, once there is one.</summary>
    public FeedbackChange? Change { get; set; }

    /// <summary>Every status change, oldest first. Append only.</summary>
    public List<FeedbackStatusChange> History { get; set; } = [];

    /// <summary>Images attached to the item, at most <see cref="MaxAttachments"/>.</summary>
    public List<FeedbackAttachment> Attachments { get; set; } = [];

    /// <summary>Most images one item may carry.</summary>
    public const int MaxAttachments = 3;

    /// <summary>True while the item is open and the submitter has written nothing yet.</summary>
    public bool NeedsWords => string.IsNullOrWhiteSpace(Body) && IsOpen;

    /// <summary>True until the item is Resolved or Closed.</summary>
    public bool IsOpen => Status is not (FeedbackStatus.Resolved or FeedbackStatus.Closed);

    /// <summary>
    /// Checks the invariants that tie status, resolution and duplicate
    /// together. Returns null when the item is consistent.
    /// </summary>
    public string? Problem()
    {
        if (Number < 1) return "Number must be 1 or more.";
        if (Body.Length > MaxBodyLength) return $"Body is longer than {MaxBodyLength} characters.";
        if (Status == FeedbackStatus.Resolved && Resolution is null) return "A resolved item needs a resolution.";
        if (Status is not (FeedbackStatus.Resolved or FeedbackStatus.Closed) && Resolution is not null)
            return "Only a resolved or closed item has a resolution.";
        if ((Resolution == FeedbackResolution.Duplicate) != (DuplicateOfNumber is not null))
            return "DuplicateOfNumber is set exactly when the resolution is Duplicate.";
        if (DuplicateOfNumber == Number) return "An item cannot duplicate itself.";
        if (Status == FeedbackStatus.Accepted && string.IsNullOrWhiteSpace(WorkOrder))
            return "An accepted item needs the task written by the triager.";
        if (WorkOrder is { Length: > MaxWorkOrderLength }) return $"The task is longer than {MaxWorkOrderLength} characters.";
        if (Change?.FixedInVersion is not null && Resolution != FeedbackResolution.Fixed)
            return "Only an item resolved as fixed names the version that fixed it.";
        if (Attachments.Count > MaxAttachments) return $"An item carries at most {MaxAttachments} images.";
        return null;
    }
}

/// <summary>How an item was handed to a coding session and what fixed it.</summary>
public sealed class FeedbackChange
{
    /// <summary>When the item's work order was last exported for a coding session.</summary>
    public DateTime? ExportedAt { get; set; }

    /// <summary>The full hash of the deployed commit that fixed the item.</summary>
    public string? FixCommit { get; set; }

    /// <summary>
    /// The build that fixed the item, for example "0.11.0+abc1234". Set only
    /// by the build itself, running in production, once it is deployed.
    /// </summary>
    public string? FixedInVersion { get; set; }

    /// <summary>When that build marked the item fixed.</summary>
    public DateTime? DeployedAt { get; set; }
}

/// <summary>One status change in an item's history.</summary>
public sealed class FeedbackStatusChange
{
    public DateTime At { get; set; } = DateTime.UtcNow;
    public FeedbackStatus From { get; set; }
    public FeedbackStatus To { get; set; }
    public FeedbackResolution? Resolution { get; set; }
    public FeedbackActorKind By { get; set; }

    /// <summary>The acting player; null for the system and the command line.</summary>
    public Guid? ByPlayerId { get; set; }

    /// <summary>The fixing commit, when the change was made by a deploy.</summary>
    public string? Commit { get; set; }
}

/// <summary>
/// An image attached to a feedback item. The stored bytes are always the
/// server's re-encoding of what was uploaded, never the upload itself.
/// </summary>
public sealed class FeedbackAttachment
{
    /// <summary>The file's id in the <c>feedback_files</c> GridFS bucket.</summary>
    public string FileId { get; set; } = "";

    /// <summary>The re-encoded type: image/png, image/jpeg or image/webp.</summary>
    public string ContentType { get; set; } = "";

    public long Bytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// What the app knew about the moment a problem was flagged: the frame being
/// scored and what had been entered but not saved. One per item at most, in
/// its own collection (<c>feedback_diagnostics</c>), keyed by the item's id.
/// Read only by a triager and deleted by a TTL index after
/// <see cref="RetentionDays"/> days.
/// </summary>
public sealed class FeedbackDiagnostic
{
    /// <summary>Days a snapshot is kept. Changing this means recreating the TTL index.</summary>
    public const int RetentionDays = 30;

    /// <summary>Most client error lines kept.</summary>
    public const int MaxClientErrors = 10;

    public Guid FeedbackId { get; set; }
    public int SchemaVersion { get; set; } = 1;
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Connected, Reconnecting, Failed, Rejected or Unknown, as the browser reported it.</summary>
    public string CircuitState { get; set; } = "Unknown";

    /// <summary>The submitter's own game at that moment, read from the database.</summary>
    public FeedbackPlayContext? Play { get; set; }

    /// <summary>What was entered for the frame but not yet saved, as the browser held it.</summary>
    public FeedbackHalfFrame? Entry { get; set; }

    /// <summary>Recent script errors in the page, scrubbed and truncated.</summary>
    public List<string> ClientErrors { get; set; } = [];
}

/// <summary>The submitter's game when they flagged a problem. Server-read, never client-claimed.</summary>
public sealed class FeedbackPlayContext
{
    public Guid GameId { get; set; }
    public Guid? MatchId { get; set; }

    /// <summary>The frame being scored, or null when the game is finished.</summary>
    public int? ActiveFrameNumber { get; set; }

    public bool IsEfren { get; set; }
    public int RunningTotal { get; set; }
    public int CompletedFrames { get; set; }
}

/// <summary>A frame entry that had not been saved: break bonus, break scratch, balls pocketed.</summary>
public sealed class FeedbackHalfFrame
{
    public bool BreakBonus { get; set; }
    public bool BreakScratch { get; set; }

    /// <summary>Distinct balls, each 1 to 9.</summary>
    public List<int> Balls { get; set; } = [];
}

/// <summary>
/// The small, non-sensitive context captured with every item. The route is a
/// path only (never a query string); the version is stamped by the server.
/// </summary>
public sealed class FeedbackContext
{
    /// <summary>The page path the flag was raised from, or "(other)".</summary>
    public string? Route { get; set; }

    /// <summary>The build that received the item, for example "0.11.0+abc1234".</summary>
    public string AppVersion { get; set; } = "";

    /// <summary>For example "390x844".</summary>
    public string? Viewport { get; set; }

    /// <summary>"Phone" or "Desktop".</summary>
    public string? FormFactor { get; set; }

    /// <summary>The game being scored, when the route names one.</summary>
    public Guid? GameId { get; set; }

    /// <summary>The match being scored, when the route names one.</summary>
    public Guid? MatchId { get; set; }
}

/// <summary>One entry in an item's conversation. Append only: never edited or deleted.</summary>
public sealed class FeedbackNote
{
    /// <summary>Longest accepted <see cref="Body"/>.</summary>
    public const int MaxBodyLength = 2000;

    public Guid NoteId { get; set; } = Guid.NewGuid();
    public Guid FeedbackId { get; set; }
    public FeedbackActorKind AuthorKind { get; set; }

    /// <summary>The author's player id; null for the system and the command line.</summary>
    public Guid? AuthorPlayerId { get; set; }

    public FeedbackNoteVisibility Visibility { get; set; }

    /// <summary>Plain text.</summary>
    public string Body { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// The one definition of which status changes are allowed and who may make
/// them. MongoDB has no CHECK constraint, so this table is the rule.
/// </summary>
public static class FeedbackTransitions
{
    /// <summary>Days after resolution during which the submitter may reopen an item.</summary>
    public const int ReopenWindowDays = 14;

    /// <summary>Days an unanswered question waits before the system closes the item.</summary>
    public const int NoReplyDays = 30;

    /// <summary>
    /// Returns null when <paramref name="actor"/> may move <paramref name="item"/>
    /// to <paramref name="to"/> with <paramref name="resolution"/>; otherwise the reason.
    /// </summary>
    public static string? Problem(
        FeedbackItem item, FeedbackActorKind actor, FeedbackStatus to,
        FeedbackResolution? resolution, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(item);
        var from = item.Status;

        if (from == to) return "The item is already in that status.";
        if (from == FeedbackStatus.Closed) return "A closed item cannot change.";
        if (to == FeedbackStatus.New && from is not (FeedbackStatus.NeedsInfo or FeedbackStatus.Held or FeedbackStatus.Resolved))
            return "Only an item that is waiting, held or resolved can go back to New.";

        var needsResolution = to == FeedbackStatus.Resolved
            || (to == FeedbackStatus.Closed && from != FeedbackStatus.Resolved);
        if (needsResolution && resolution is null) return "This change needs a resolution.";
        if (!needsResolution && to != FeedbackStatus.Closed && resolution is not null)
            return "Only a resolved or closed item has a resolution.";

        return actor switch
        {
            FeedbackActorKind.Triager => TriagerProblem(item, to, resolution),
            FeedbackActorKind.Submitter => SubmitterProblem(item, to, resolution, utcNow),
            FeedbackActorKind.System => SystemProblem(from, to, resolution),
            _ => "Unknown actor.",
        };
    }

    private static string? TriagerProblem(FeedbackItem item, FeedbackStatus to, FeedbackResolution? resolution)
    {
        if (resolution == FeedbackResolution.Withdrawn) return "Only the submitter can withdraw an item.";
        if (resolution == FeedbackResolution.NoReply) return "Only the system closes an item for lack of a reply.";
        if (to == FeedbackStatus.Accepted && item.Quarantined)
            return "Release this item from quarantine before accepting it.";

        var allowed = item.Status switch
        {
            FeedbackStatus.New => to is FeedbackStatus.NeedsInfo or FeedbackStatus.Accepted
                or FeedbackStatus.Held or FeedbackStatus.Resolved,
            FeedbackStatus.NeedsInfo => to is FeedbackStatus.New or FeedbackStatus.Accepted
                or FeedbackStatus.Held or FeedbackStatus.Resolved,
            FeedbackStatus.Accepted => to is FeedbackStatus.NeedsInfo or FeedbackStatus.Held or FeedbackStatus.Resolved,
            FeedbackStatus.Held => to is FeedbackStatus.New or FeedbackStatus.Resolved or FeedbackStatus.Closed,
            // A resolved item is reopened (New) or finished (Closed); it does
            // not jump straight back into work.
            FeedbackStatus.Resolved => to is FeedbackStatus.New or FeedbackStatus.Closed,
            _ => false,
        };
        return allowed ? null : $"An item that is {item.Status} cannot go to {to}.";
    }

    private static string? SubmitterProblem(
        FeedbackItem item, FeedbackStatus to, FeedbackResolution? resolution, DateTime utcNow)
    {
        // Withdraw: before a triager has accepted it.
        if (to == FeedbackStatus.Closed && resolution == FeedbackResolution.Withdrawn)
        {
            return item.Status is FeedbackStatus.New or FeedbackStatus.NeedsInfo
                ? null
                : "An item can be withdrawn only before it is accepted.";
        }

        // Reopen: "this is not fixed", within the window.
        if (to == FeedbackStatus.New && item.Status == FeedbackStatus.Resolved)
        {
            return item.ResolvedAt is { } at && utcNow <= at.AddDays(ReopenWindowDays)
                ? null
                : $"An item can be reopened within {ReopenWindowDays} days of being resolved.";
        }

        // Answering a question puts the item back in the queue.
        if (to == FeedbackStatus.New && item.Status == FeedbackStatus.NeedsInfo) return null;

        return "Only a triager can make that change.";
    }

    private static string? SystemProblem(FeedbackStatus from, FeedbackStatus to, FeedbackResolution? resolution) =>
        (from, to) switch
        {
            (FeedbackStatus.NeedsInfo, FeedbackStatus.New) => null,
            (FeedbackStatus.Resolved, FeedbackStatus.Closed) => null,
            (FeedbackStatus.NeedsInfo, FeedbackStatus.Closed) when resolution == FeedbackResolution.NoReply => null,
            (FeedbackStatus.Accepted, FeedbackStatus.Resolved) when resolution == FeedbackResolution.Fixed => null,
            _ => "The system cannot make that change.",
        };
}
