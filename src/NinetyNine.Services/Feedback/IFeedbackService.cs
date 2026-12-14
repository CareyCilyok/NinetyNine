using NinetyNine.Model;

namespace NinetyNine.Services.Feedback;

/// <summary>Configuration for the feedback mechanism (section <c>Feedback</c>).</summary>
public sealed class FeedbackOptions
{
    /// <summary>
    /// The players who triage feedback: they see every item, reply, and
    /// decide. Bound to player ids, not display names, because a display name
    /// can be released and re-registered by someone else. Find an id with
    /// <c>--feedback-whoami &lt;name&gt;</c>. Settable only through
    /// configuration: no page or endpoint grants triage.
    /// </summary>
    public List<Guid> TriagerPlayerIds { get; set; } = [];

    /// <summary>
    /// The same list as one comma-separated string, for an environment
    /// variable (<c>Feedback__Triagers</c>): an unset variable is an empty
    /// string, which a list of ids cannot bind. Anything that is not a player
    /// id is ignored. The host merges it into <see cref="TriagerPlayerIds"/>.
    /// </summary>
    public string? Triagers { get; set; }

    /// <summary>Adds the ids in <see cref="Triagers"/> to <see cref="TriagerPlayerIds"/>.</summary>
    public void MergeTriagers()
    {
        foreach (var part in (Triagers ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(part, out var id) && id != Guid.Empty && !TriagerPlayerIds.Contains(id))
                TriagerPlayerIds.Add(id);
        }
    }

    /// <summary>
    /// Development convenience: display names resolved to ids at startup. The
    /// host ignores this outside the Development environment.
    /// </summary>
    public List<string> DevTriagerDisplayNames { get; set; } = [];

    /// <summary>
    /// When true (the default), feedback is a shared board: every signed-in
    /// player can read every item, its pictures and its published replies,
    /// except items still in quarantine. When false, a player sees only their
    /// own. Either way the snapshot, internal notes, drafts and the task line
    /// are the triagers' alone, and only the submitter and a triager can
    /// write on an item.
    /// </summary>
    public bool SharedBoard { get; set; } = true;

    /// <summary>Most items one player may submit in an hour.</summary>
    public int MaxSubmissionsPerHour { get; set; } = 5;

    /// <summary>Most items one player may submit in a day.</summary>
    public int MaxSubmissionsPerDay { get; set; } = 20;

    /// <summary>Most unresolved items one player may have at once.</summary>
    public int MaxOpenPerPlayer { get; set; } = 50;

    /// <summary>Most notes one player may write in an hour.</summary>
    public int MaxNotesPerHour { get; set; } = 20;

    /// <summary>Most images one player may attach in a day, across all their items.</summary>
    public int MaxAttachmentsPerDay { get; set; } = 12;
}

/// <summary>
/// Who is calling the feedback service. A player's authority (submitter or
/// triager) is worked out by the service from <see cref="PlayerId"/>; a caller
/// cannot claim it. <see cref="OwnerCommandLine"/> is the owner's
/// <c>docker exec</c> session, which is trusted as a triager.
/// </summary>
public sealed record FeedbackActor
{
    private FeedbackActor(Guid? playerId) => PlayerId = playerId;

    /// <summary>The signed-in player, or null for the command line.</summary>
    public Guid? PlayerId { get; }

    public static FeedbackActor Player(Guid playerId) => new(playerId);

    public static FeedbackActor OwnerCommandLine { get; } = new((Guid?)null);
}

/// <summary>What a player sends when flagging something. Every field is untrusted.</summary>
public sealed record SubmitFeedback(
    FeedbackCategory Category,
    string? Body,
    string? Route,
    string? Viewport,
    string? FormFactor)
{
    /// <summary>The frame entry the browser was holding, unsaved, if any.</summary>
    public FeedbackHalfFrame? Entry { get; init; }

    /// <summary>The connection state the browser reported.</summary>
    public string? CircuitState { get; init; }

    /// <summary>Recent script errors the browser collected.</summary>
    public IReadOnlyList<string>? ClientErrors { get; init; }
}

/// <summary>One item as a particular reader may see it.</summary>
/// <param name="Item">The item.</param>
/// <param name="Notes">The notes this reader may see, oldest first.</param>
/// <param name="SubmitterName">The submitter's display name, or null when the account is gone.</param>
/// <param name="ReaderIsTriager">True when the reader triages feedback.</param>
/// <param name="ReaderIsSubmitter">True when the reader submitted the item.</param>
public sealed record FeedbackView(
    FeedbackItem Item,
    IReadOnlyList<FeedbackNote> Notes,
    string? SubmitterName,
    bool ReaderIsTriager,
    bool ReaderIsSubmitter)
{
    /// <summary>The diagnostic snapshot. Only ever set for a triager, and null once it has expired.</summary>
    public FeedbackDiagnostic? Diagnostic { get; init; }
}

/// <summary>What happened to one item named in a "mark fixed" call.</summary>
public sealed record FeedbackFixOutcome(int Number, bool Fixed, string Detail);

/// <summary>A stored feedback image, opened for reading.</summary>
public sealed record FeedbackFile(Stream Content, string ContentType);

/// <summary>
/// The feedback mechanism: players flag things, triagers reply and decide.
/// All text is plain text. Error codes: <c>FeedbackNotFound</c> (also returned
/// for an item the caller may not see, so numbers cannot be probed),
/// <c>FeedbackForbidden</c>, <c>FeedbackInvalidTransition</c>,
/// <c>FeedbackStaleVersion</c>, <c>FeedbackRateLimited</c>,
/// <c>FeedbackQuotaExceeded</c>, <c>FeedbackTooLong</c>, <c>FeedbackEmpty</c>,
/// <c>FeedbackClosed</c>.
/// </summary>
public interface IFeedbackService
{
    /// <summary>True when this player triages feedback.</summary>
    bool IsTriager(Guid playerId);

    /// <summary>Records a new item for <paramref name="playerId"/> and tells the triagers.</summary>
    Task<ServiceResult<FeedbackItem>> SubmitAsync(Guid playerId, SubmitFeedback request, CancellationToken ct = default);

    /// <summary>The player's own items, newest first.</summary>
    Task<IReadOnlyList<FeedbackItem>> ListMineAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>
    /// The items this player may read, newest first: with a shared board,
    /// everyone's items that are out of quarantine plus the player's own;
    /// otherwise only the player's own. A triager gets every item.
    /// </summary>
    Task<IReadOnlyList<FeedbackItem>> ListReadableAsync(Guid playerId, bool includeClosed, CancellationToken ct = default);

    /// <summary>Every item, newest first. Triagers only.</summary>
    Task<ServiceResult<IReadOnlyList<FeedbackItem>>> ListAllAsync(FeedbackActor actor, bool includeClosed, CancellationToken ct = default);

    /// <summary>
    /// One item with the notes the caller may read. The submitter and a
    /// triager always may; with a shared board so may any player, once the
    /// item is out of quarantine. A reader who is neither gets the published
    /// conversation only.
    /// </summary>
    Task<ServiceResult<FeedbackView>> GetAsync(FeedbackActor actor, int number, CancellationToken ct = default);

    /// <summary>
    /// Adds words to an item. A submitter's first words on an item flagged
    /// without any become the item's body; everything else is a note. Only a
    /// triager may write an <see cref="FeedbackNoteVisibility.Internal"/> note.
    /// </summary>
    Task<ServiceResult> AddNoteAsync(FeedbackActor actor, int number, string? body, FeedbackNoteVisibility visibility, CancellationToken ct = default);

    /// <summary>
    /// Changes an item's status under <see cref="FeedbackTransitions"/>.
    /// <paramref name="rowVersion"/> is the version the caller read; null means "whatever is current".
    /// </summary>
    /// <remarks>
    /// Accepting an item needs <paramref name="workOrder"/>: the task in the
    /// triager's own words. That line is what a coding session is asked to do.
    /// </remarks>
    Task<ServiceResult> TransitionAsync(FeedbackActor actor, int number, FeedbackStatus to,
        FeedbackResolution? resolution = null, int? duplicateOf = null, long? rowVersion = null,
        string? workOrder = null, CancellationToken ct = default);

    /// <summary>Sends a draft reply to the submitter. Triagers only.</summary>
    Task<ServiceResult> SendDraftAsync(FeedbackActor actor, int number, Guid noteId, CancellationToken ct = default);

    /// <summary>
    /// The accepted items as work orders for a coding session, and records
    /// that they were handed over. Triagers only. With no numbers, returns
    /// every accepted item without recording anything (a preview).
    /// </summary>
    Task<ServiceResult<IReadOnlyList<FeedbackView>>> ExportAsync(
        FeedbackActor actor, IReadOnlyCollection<int> numbers, CancellationToken ct = default);

    /// <summary>
    /// Called by a deployed build about itself: marks accepted items fixed in
    /// this build, sends any draft replies waiting on them, and tells each
    /// submitter. Refused unless <paramref name="commit"/> is the commit this
    /// build was made from, so only the fix that is really live can say so.
    /// An item that is not Accepted is skipped and reported.
    /// </summary>
    Task<ServiceResult<IReadOnlyList<FeedbackFixOutcome>>> MarkFixedAsync(
        string commit, IReadOnlyCollection<int> numbers, CancellationToken ct = default);

    /// <summary>
    /// Housekeeping: closes items resolved more than
    /// <see cref="FeedbackTransitions.ReopenWindowDays"/> days ago, and items
    /// whose question went unanswered for <see cref="FeedbackTransitions.NoReplyDays"/> days.
    /// Returns how many were closed.
    /// </summary>
    Task<int> SweepAsync(CancellationToken ct = default);

    /// <summary>
    /// Attaches an image to an item the caller submitted (or any item, for a
    /// triager). The upload is decoded and re-encoded; what is stored is never
    /// the uploaded bytes. Error codes: <c>FeedbackAttachmentRejected</c>,
    /// <c>FeedbackAttachmentTooLarge</c>, <c>FeedbackAttachmentLimit</c>.
    /// </summary>
    Task<ServiceResult> AddAttachmentAsync(FeedbackActor actor, int number, Stream image, CancellationToken ct = default);

    /// <summary>Opens an attached image for a caller who may see the item; null otherwise.</summary>
    Task<FeedbackFile?> OpenAttachmentAsync(FeedbackActor actor, int number, string fileId, CancellationToken ct = default);

    /// <summary>Marks a quarantined item as from someone known. Triagers only.</summary>
    Task<ServiceResult> ReleaseQuarantineAsync(FeedbackActor actor, int number, CancellationToken ct = default);
}

/// <summary>The words shown for feedback enums. One place, so pages, notifications and the command line agree.</summary>
public static class FeedbackLabels
{
    public static string For(FeedbackCategory category) => category switch
    {
        FeedbackCategory.ScoreWrong => "Score is wrong",
        FeedbackCategory.Broken => "Something broke",
        FeedbackCategory.Idea => "Idea",
        FeedbackCategory.Question => "Question",
        _ => category.ToString(),
    };

    public static string For(FeedbackStatus status) => status switch
    {
        FeedbackStatus.New => "New",
        FeedbackStatus.NeedsInfo => "Needs your words",
        FeedbackStatus.Accepted => "Accepted",
        FeedbackStatus.Held => "On hold",
        FeedbackStatus.Resolved => "Resolved",
        FeedbackStatus.Closed => "Closed",
        _ => status.ToString(),
    };

    public static string For(FeedbackResolution resolution) => resolution switch
    {
        FeedbackResolution.Fixed => "fixed",
        FeedbackResolution.Answered => "answered",
        FeedbackResolution.Duplicate => "already reported",
        FeedbackResolution.WontDo => "won't be done",
        FeedbackResolution.CannotReproduce => "could not be reproduced",
        FeedbackResolution.Withdrawn => "withdrawn",
        FeedbackResolution.NoReply => "no reply",

        _ => resolution.ToString(),
    };

    /// <summary>"Feedback 012".</summary>
    public static string Name(int number) => $"Feedback {number:000}";
}
