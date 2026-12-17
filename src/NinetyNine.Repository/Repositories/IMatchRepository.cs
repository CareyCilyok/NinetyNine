using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

public interface IMatchRepository
{
    Task CreateAsync(Match match, CancellationToken ct = default);
    Task<Match?> GetByIdAsync(Guid matchId, CancellationToken ct = default);
    Task<IReadOnlyList<Match>> ListForPlayerAsync(
        Guid playerId,
        MatchStatus? status = null,
        int skip = 0,
        int limit = 20,
        CancellationToken ct = default);
    /// <summary>
    /// Matches with a winner, finished since then, in which
    /// everyone who played is one of these players. Latest first.
    /// </summary>
    Task<IReadOnlyList<Match>> GetFinishedBetweenAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime since, int limit, CancellationToken ct = default);

    Task UpdateAsync(Match match, CancellationToken ct = default);

    /// <summary>
    /// Matches that contain any of the given games. Used to tell a match
    /// game from a solo one: <see cref="Game"/> carries no match id.
    /// </summary>
    Task<IReadOnlyList<Match>> GetByGameIdsAsync(
        IReadOnlyCollection<Guid> gameIds, CancellationToken ct = default);
}
