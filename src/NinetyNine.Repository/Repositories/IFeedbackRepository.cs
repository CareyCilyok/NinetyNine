using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>Persistence for <see cref="FeedbackItem"/> (collection <c>feedback_items</c>).</summary>
public interface IFeedbackRepository
{
    /// <summary>
    /// Assigns the next permanent number and inserts the item. Numbers are
    /// never reused; a failed insert burns one.
    /// </summary>
    Task<FeedbackItem> CreateAsync(FeedbackItem item, CancellationToken ct = default);

    Task<FeedbackItem?> GetByNumberAsync(int number, CancellationToken ct = default);

    /// <summary>The submitter's items, newest first.</summary>
    Task<IReadOnlyList<FeedbackItem>> ListBySubmitterAsync(Guid submitterId, CancellationToken ct = default);

    /// <summary>Every item, newest first; closed items only when asked for.</summary>
    Task<IReadOnlyList<FeedbackItem>> ListAllAsync(bool includeClosed, int limit = 200, CancellationToken ct = default);

    /// <summary>
    /// Writes the item if the stored version is still <paramref name="expectedRowVersion"/>,
    /// and bumps the version. False means someone else changed it first.
    /// </summary>
    Task<bool> TryUpdateAsync(FeedbackItem item, long expectedRowVersion, CancellationToken ct = default);

    /// <summary>How many items this player has submitted since <paramref name="sinceUtc"/>.</summary>
    Task<long> CountBySubmitterSinceAsync(Guid submitterId, DateTime sinceUtc, CancellationToken ct = default);

    /// <summary>Every item in one status, oldest first.</summary>
    Task<IReadOnlyList<FeedbackItem>> ListByStatusAsync(FeedbackStatus status, CancellationToken ct = default);

    /// <summary>How many of this player's items are neither resolved nor closed.</summary>
    Task<long> CountOpenBySubmitterAsync(Guid submitterId, CancellationToken ct = default);
}

/// <summary>
/// Persistence for <see cref="FeedbackDiagnostic"/> (collection <c>feedback_diagnostics</c>).
/// Written once with the item; never part of the list or item read path.
/// </summary>
public interface IFeedbackDiagnosticRepository
{
    Task SaveAsync(FeedbackDiagnostic diagnostic, CancellationToken ct = default);

    /// <summary>The snapshot for an item, or null when none was taken or it has expired.</summary>
    Task<FeedbackDiagnostic?> GetAsync(Guid feedbackId, CancellationToken ct = default);
}

/// <summary>Persistence for <see cref="FeedbackNote"/> (collection <c>feedback_notes</c>). Append only.</summary>
public interface IFeedbackNoteRepository
{
    Task AddAsync(FeedbackNote note, CancellationToken ct = default);

    /// <summary>The notes on one item, oldest first.</summary>
    Task<IReadOnlyList<FeedbackNote>> ListAsync(Guid feedbackId, CancellationToken ct = default);

    /// <summary>
    /// Sends a draft: turns a <see cref="FeedbackNoteVisibility.Draft"/> note
    /// into a published one. The text is not changed. False when the note is
    /// not a draft of that item.
    /// </summary>
    Task<bool> PublishDraftAsync(Guid feedbackId, Guid noteId, CancellationToken ct = default);

    /// <summary>How many notes this player has written since <paramref name="sinceUtc"/>.</summary>
    Task<long> CountByAuthorSinceAsync(Guid authorPlayerId, DateTime sinceUtc, CancellationToken ct = default);
}
