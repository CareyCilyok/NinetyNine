using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>Data access contract for <see cref="PlaySession"/> documents.</summary>
public interface IPlaySessionRepository
{
    Task<PlaySession?> GetByIdAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>Sessions an account holder has a seat in, newest first.</summary>
    Task<IReadOnlyList<PlaySession>> GetForPlayerAsync(
        Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default);

    /// <summary>A player's unfinished sessions, newest first.</summary>
    Task<IReadOnlyList<PlaySession>> GetInProgressForPlayerAsync(
        Guid playerId, CancellationToken ct = default);

    /// <summary>Unfinished sessions in which any of these players has a seat.</summary>
    Task<IReadOnlyList<PlaySession>> GetInProgressForPlayersAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken ct = default);

    /// <summary>
    /// Sessions between two sides with a winner, finished since then, in which
    /// everyone who played is one of these players. Latest first.
    /// </summary>
    Task<IReadOnlyList<PlaySession>> GetFinishedBetweenAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime since, int limit, CancellationToken ct = default);

    Task CreateAsync(PlaySession session, CancellationToken ct = default);

    /// <summary>
    /// Saves a session and raises its <see cref="PlaySession.Version"/>.
    /// Returns false, and saves nothing, when the stored session has changed
    /// since this copy was read or no longer exists.
    /// </summary>
    Task<bool> TryUpdateAsync(PlaySession session, CancellationToken ct = default);

    Task DeleteAsync(Guid sessionId, CancellationToken ct = default);
}
