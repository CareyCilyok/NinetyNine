using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// Data access contract for <see cref="Game"/> documents.
/// </summary>
public interface IGameRepository
{
    Task<Game?> GetByIdAsync(Guid gameId, CancellationToken ct = default);
    Task<IReadOnlyList<Game>> GetByPlayerAsync(Guid playerId, int skip, int limit, CancellationToken ct = default);
    Task<IReadOnlyList<Game>> GetRecentAsync(int limit, CancellationToken ct = default);
    Task<IReadOnlyList<Game>> GetCompletedByPlayerAsync(Guid playerId, CancellationToken ct = default);
    Task<Game?> GetActiveForPlayerAsync(Guid playerId, CancellationToken ct = default);
    /// <summary>
    /// Unfinished games of these players that were started, or had a frame
    /// finished, since a given time. Older ones were walked away from.
    /// </summary>
    Task<IReadOnlyList<Game>> GetLiveAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime activeSince, CancellationToken ct = default);

    /// <summary>The latest finished games among these players, newest first.</summary>
    Task<IReadOnlyList<Game>> GetRecentCompletedAsync(
        IReadOnlyCollection<Guid> playerIds, int limit, CancellationToken ct = default);

    Task CreateAsync(Game game, CancellationToken ct = default);
    Task UpdateAsync(Game game, CancellationToken ct = default);
    Task DeleteAsync(Guid gameId, CancellationToken ct = default);
}
