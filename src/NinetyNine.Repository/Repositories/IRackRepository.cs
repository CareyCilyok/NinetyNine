using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for <see cref="Rack"/> documents: the racks of a
/// <see cref="PlaySession"/>.
///
/// <para>
/// Events and turns are embedded in their rack, so a rack is the unit of read
/// and of atomic write. NinetyNine games are NOT stored here and are not
/// migrated; they stay in <see cref="Game"/> and are read as racks on demand
/// through <c>RackProjection</c>.
/// </para>
/// </summary>
public interface IRackRepository
{
    Task<Rack?> GetByIdAsync(Guid rackId, CancellationToken ct = default);

    /// <summary>Every rack of a session, in <see cref="Rack.RackNumber"/> order.</summary>
    Task<IReadOnlyList<Rack>> GetBySessionAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>The racks of several sessions, in no particular session order.</summary>
    Task<IReadOnlyList<Rack>> GetBySessionsAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct = default);

    /// <summary>
    /// The session's live rack — the one with no <see cref="Rack.CompletedAt"/>.
    /// Null when the session is between racks or finished.
    /// </summary>
    Task<Rack?> GetActiveForSessionAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>Highest <see cref="Rack.RackNumber"/> used by a session, or 0 when it has none.</summary>
    Task<int> GetHighestRackNumberAsync(Guid sessionId, CancellationToken ct = default);

    Task CreateAsync(Rack rack, CancellationToken ct = default);

    /// <summary>
    /// Saves a rack and raises its <see cref="Rack.Version"/>. Returns false,
    /// and saves nothing, when the stored rack has changed since this copy was
    /// read or no longer exists.
    /// </summary>
    Task<bool> TryUpdateAsync(Rack rack, CancellationToken ct = default);

    Task DeleteAsync(Guid rackId, CancellationToken ct = default);
    Task DeleteBySessionAsync(Guid sessionId, CancellationToken ct = default);
}
