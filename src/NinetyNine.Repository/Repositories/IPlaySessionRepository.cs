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

    Task CreateAsync(PlaySession session, CancellationToken ct = default);

    /// <summary>
    /// Saves a session and raises its <see cref="PlaySession.Version"/>.
    /// Returns false, and saves nothing, when the stored session has changed
    /// since this copy was read or no longer exists.
    /// </summary>
    Task<bool> TryUpdateAsync(PlaySession session, CancellationToken ct = default);

    Task DeleteAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Deletes the sessions in which this is the only account, and returns
    /// their ids so the racks can go too. Sessions shared with another account
    /// are that player's record as well, so they stay.
    /// </summary>
    Task<IReadOnlyList<Guid>> DeleteUnsharedAsync(Guid playerId, CancellationToken ct = default);
}
