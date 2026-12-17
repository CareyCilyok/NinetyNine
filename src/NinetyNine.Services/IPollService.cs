using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>
/// Manages poll lifecycle: creation, voting, closing, and results.
/// Enforces all invariants from the v2 roadmap Sprint 9 S9.3:
/// quorum, supermajority, authz, one-vote-per-player, bandwagon
/// prevention, and binding auto-execution for member removal.
/// </summary>
public interface IPollService
{
    Task<ServiceResult<Poll>> CreatePollAsync(
        Guid? communityId,
        Guid createdByPlayerId,
        string title,
        string? description,
        PollType pollType,
        List<PollOption> options,
        int durationDays,
        bool? anonymousVoting = null,
        CancellationToken ct = default);

    Task<ServiceResult> CastVoteAsync(
        Guid pollId,
        Guid playerId,
        int optionIndex,
        CancellationToken ct = default);

    /// <summary>
    /// Closes a poll and works out its result. The list methods do this for
    /// every poll whose time is up, so nobody ever sees one that is overdue.
    /// </summary>
    Task<ServiceResult<PollResult>> ClosePollAsync(
        Guid pollId,
        CancellationToken ct = default);

    /// <summary>
    /// Closes a community's poll before its time. Owner or admin only.
    /// </summary>
    Task<ServiceResult<PollResult>> CloseEarlyAsync(
        Guid communityId,
        Guid pollId,
        Guid byPlayerId,
        CancellationToken ct = default);

    /// <summary>
    /// Returns the poll with results. Results are null if the viewer
    /// hasn't voted yet (bandwagon prevention).
    /// </summary>
    Task<Poll?> GetPollForViewerAsync(
        Guid pollId,
        Guid? viewerId,
        CancellationToken ct = default);

    Task<IReadOnlyList<Poll>> ListCommunityPollsAsync(
        Guid communityId,
        PollStatus? status = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<Poll>> ListSiteWidePollsAsync(
        PollStatus? status = null,
        CancellationToken ct = default);
}
