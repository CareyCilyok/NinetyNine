using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for the <c>community_members</c> join collection.
/// <para>See <c>docs/plans/friends-communities-v1.md</c> Sprint 0 S0.4.</para>
/// </summary>
public interface ICommunityMemberRepository
{
    Task<CommunityMembership?> GetMembershipAsync(
        Guid communityId,
        Guid playerId,
        CancellationToken ct = default);

    /// <summary>
    /// Lists the members of a community ordered by join time ascending.
    /// Caller is responsible for pagination (skip/limit).
    /// </summary>
    Task<IReadOnlyList<CommunityMembership>> ListMembersAsync(
        Guid communityId,
        int skip = 0,
        int limit = 100,
        CancellationToken ct = default);

    /// <summary>
    /// Returns every community a player currently belongs to. Order is not
    /// guaranteed; service layer sorts.
    /// </summary>
    Task<IReadOnlyList<CommunityMembership>> ListCommunitiesForPlayerAsync(
        Guid playerId,
        CancellationToken ct = default);

    /// <summary>
    /// Inserts a new membership. The unique index on
    /// <c>{PlayerId, CommunityId}</c> enforces idempotency.
    /// </summary>
    Task AddAsync(CommunityMembership membership, CancellationToken ct = default);

    /// <summary>Removes a membership. Idempotent.</summary>
    Task RemoveAsync(Guid communityId, Guid playerId, CancellationToken ct = default);

    /// <summary>Notes when a member last read the message board.</summary>
    Task MarkMessagesReadAsync(Guid communityId, Guid playerId, DateTime at, CancellationToken ct = default);

    /// <summary>Notes since when a member's results may be shown, or null for not at all.</summary>
    Task SetResultsSharedAsync(Guid communityId, Guid playerId, DateTime? since, CancellationToken ct = default);

    /// <summary>Takes back every member's agreement to have their results shown.</summary>
    Task StopSharingResultsAsync(Guid communityId, CancellationToken ct = default);

    /// <summary>Members who agreed to have their results shown.</summary>
    Task<IReadOnlyList<CommunityMembership>> ListSharingResultsAsync(Guid communityId, CancellationToken ct = default);

    /// <summary>Number of members currently in a community.</summary>
    Task<long> CountMembersAsync(Guid communityId, CancellationToken ct = default);

    /// <summary>
    /// Bulk-deletes every membership row for a community. Used by
    /// <c>CommunityService.DeleteAsync</c> as part of the cascade.
    /// Returns the number of rows deleted.
    /// </summary>
    Task<long> RemoveAllFromCommunityAsync(Guid communityId, CancellationToken ct = default);
}
