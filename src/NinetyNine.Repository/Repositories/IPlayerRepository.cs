using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for <see cref="Player"/> documents.
/// </summary>
public interface IPlayerRepository
{
    /// <summary>Look up a player by email (case-insensitive). Returns null if not found.</summary>
    Task<Player?> GetByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Look up a player by their current email verification token. Returns null if not found.</summary>
    /// <remarks>Caller is responsible for expiry checks.</remarks>
    Task<Player?> GetByEmailVerificationTokenAsync(string token, CancellationToken ct = default);

    /// <summary>Look up a player by their current password reset token. Returns null if not found.</summary>
    /// <remarks>Caller is responsible for expiry checks.</remarks>
    /// <summary>The player waiting to change to a new address with this token, or null.</summary>
    Task<Player?> GetByPendingEmailTokenAsync(string token, CancellationToken ct = default);

    Task<Player?> GetByPasswordResetTokenAsync(string token, CancellationToken ct = default);

    /// <summary>The player whose score footer has this address, or null.</summary>
    Task<Player?> GetByOverlayTokenAsync(string token, CancellationToken ct = default);

    /// <summary>True if a player with the given email already exists (case-insensitive).</summary>
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    Task<Player?> GetByIdAsync(Guid playerId, CancellationToken ct = default);
    Task<Player?> GetByDisplayNameAsync(string displayName, CancellationToken ct = default);

    /// <summary>
    /// Players whose display name matches ignoring case (at most two are
    /// returned: enough to tell "exactly one" from "ambiguous"). Display names
    /// are unique case-sensitively, so "Carey" and "carey" can both exist.
    /// </summary>
    Task<IReadOnlyList<Player>> FindByDisplayNameIgnoreCaseAsync(string displayName, CancellationToken ct = default);
    Task<bool> DisplayNameExistsAsync(string displayName, CancellationToken ct = default);
    /// <summary>Accounts whose deletion date has come. Ids only: each is read again before it is erased.</summary>
    Task<IReadOnlyList<Guid>> ListDueForDeletionAsync(DateTime now, CancellationToken ct = default);

    /// <summary>Finds players by part of their name. Leaves out deleted accounts.</summary>
    Task<IReadOnlyList<Player>> SearchAsync(string query, int limit, CancellationToken ct = default);
    Task CreateAsync(Player player, CancellationToken ct = default);
    Task UpdateAsync(Player player, CancellationToken ct = default);
    Task DeleteAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>
    /// Lists every player in the collection. Used by startup maintenance
    /// passes (bool → Audience heal in Sprint 0 S0.5; friend-count
    /// denormalization sync in later sprints). Small app scale — tens of
    /// players max — so no pagination.
    /// </summary>
    Task<IReadOnlyList<Player>> ListAllAsync(CancellationToken ct = default);

    /// <summary>How many accounts there are, leaving out deleted ones.</summary>
    Task<long> CountActiveAsync(CancellationToken ct = default);
}
