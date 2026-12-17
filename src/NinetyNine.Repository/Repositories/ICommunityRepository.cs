using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for <see cref="Community"/> documents.
/// <para>See <c>docs/plans/friends-communities-v1.md</c> Sprint 0 S0.4.</para>
/// </summary>
public interface ICommunityRepository
{
    Task<Community?> GetByIdAsync(Guid communityId, CancellationToken ct = default);

    /// <summary>Slug is unique and case-sensitive; used for URL routing.</summary>
    Task<Community?> GetBySlugAsync(string slug, CancellationToken ct = default);

    /// <summary>
    /// Case-insensitive name lookup. Returns null if no community has the
    /// given name. Used by the seeder reconcile pass to avoid dupes.
    /// </summary>
    Task<Community?> GetByNameAsync(string name, CancellationToken ct = default);

    /// <summary>Lists communities owned by a pool player. Sorted by name.</summary>
    Task<IReadOnlyList<Community>> ListByOwnerPlayerAsync(Guid ownerPlayerId, CancellationToken ct = default);

    /// <summary>
    /// Public communities in name order, or those with this anywhere in their
    /// name. Never returns a private one.
    /// </summary>
    Task<IReadOnlyList<Community>> SearchPublicByNameAsync(
        string? name,
        int limit = 20,
        CancellationToken ct = default);

    /// <summary>
    /// Lists every community whose <see cref="Community.ParentCommunityId"/>
    /// equals <paramref name="parentCommunityId"/>. When the parameter
    /// is <c>null</c>, returns root communities (typically just "Global"
    /// in the v0.8.x seed). Sorted by name.
    /// </summary>
    Task<IReadOnlyList<Community>> ListChildrenAsync(
        Guid? parentCommunityId, CancellationToken ct = default);

    /// <summary>
    /// Lists every community in the database, regardless of visibility
    /// or parent. Used by the hierarchy view and by the cycle-detection
    /// pass in <c>ICommunityService.SetParentAsync</c>. Sorted by name.
    /// </summary>
    Task<IReadOnlyList<Community>> ListAllAsync(CancellationToken ct = default);

    Task CreateAsync(Community community, CancellationToken ct = default);

    /// <summary>
    /// Saves what an owner can edit, and the parent. Who owns the community
    /// and who was removed from it have methods of their own, so that saving
    /// an older copy cannot undo a removal or a change of owner.
    /// </summary>
    Task UpdateAsync(Community community, CancellationToken ct = default);

    Task SetOwnerAsync(Guid communityId, Guid ownerPlayerId, CancellationToken ct = default);

    /// <summary>Puts a player on, or takes them off, the list of those who may not come back.</summary>
    Task SetRemovedAsync(Guid communityId, Guid playerId, bool removed, CancellationToken ct = default);

    Task DeleteAsync(Guid communityId, CancellationToken ct = default);
}
