using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for <see cref="Rack"/> documents — the storage for
/// disciplines other than NinetyNine.
///
/// <para>
/// Turns are embedded in their rack, so there is no turn repository: a rack is
/// the unit of read and of atomic write. NinetyNine games are NOT stored here
/// and are not migrated; they stay in <see cref="Game"/> and are read as racks
/// on demand through <c>RackProjection</c>.
/// </para>
/// </summary>
public interface IRackRepository
{
    Task<Rack?> GetByIdAsync(Guid rackId, CancellationToken ct = default);

    /// <summary>Every rack of a match, in <see cref="Rack.RackNumber"/> order.</summary>
    Task<IReadOnlyList<Rack>> GetByMatchAsync(Guid matchId, CancellationToken ct = default);

    /// <summary>
    /// The match's live rack — the one with no <see cref="Rack.CompletedAt"/>.
    /// Null when the match is between racks or finished.
    /// </summary>
    Task<Rack?> GetActiveForMatchAsync(Guid matchId, CancellationToken ct = default);

    /// <summary>Highest <see cref="Rack.RackNumber"/> used by a match, or 0 when it has none.</summary>
    Task<int> GetHighestRackNumberAsync(Guid matchId, CancellationToken ct = default);

    Task CreateAsync(Rack rack, CancellationToken ct = default);
    Task UpdateAsync(Rack rack, CancellationToken ct = default);
    Task DeleteByMatchAsync(Guid matchId, CancellationToken ct = default);
}
