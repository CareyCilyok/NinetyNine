using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>Data access contract for <see cref="DrillSession"/> documents.</summary>
public interface IDrillSessionRepository
{
    Task<DrillSession?> GetByIdAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>One player's sessions, newest first.</summary>
    Task<IReadOnlyList<DrillSession>> GetForPlayerAsync(Guid playerId, int limit, CancellationToken ct = default);

    Task CreateAsync(DrillSession session, CancellationToken ct = default);

    /// <summary>
    /// Saves a session and raises its <see cref="DrillSession.Version"/>.
    /// Returns false, and changes nothing, when it has been saved since it was read.
    /// </summary>
    Task<bool> TryUpdateAsync(DrillSession session, CancellationToken ct = default);

    Task DeleteAsync(Guid sessionId, CancellationToken ct = default);
    Task DeleteForPlayerAsync(Guid playerId, CancellationToken ct = default);
}
