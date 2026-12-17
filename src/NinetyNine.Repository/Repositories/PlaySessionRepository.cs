using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>MongoDB-backed implementation of <see cref="IPlaySessionRepository"/>.</summary>
public sealed class PlaySessionRepository(
    INinetyNineDbContext context, ILogger<PlaySessionRepository> logger) : IPlaySessionRepository
{
    private readonly IMongoCollection<PlaySession> _collection = context.PlaySessions;

    private static FilterDefinition<PlaySession> HasSeat(Guid playerId) =>
        Builders<PlaySession>.Filter.ElemMatch(
            s => s.Seats, seat => seat.Players.Any(p => p.PlayerId == playerId));

    public async Task<PlaySession?> GetByIdAsync(Guid sessionId, CancellationToken ct = default) =>
        await _collection.Find(s => s.SessionId == sessionId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<PlaySession>> GetForPlayerAsync(
        Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default) =>
        await _collection.Find(HasSeat(playerId))
            .SortByDescending(s => s.StartedAt)
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PlaySession>> GetInProgressForPlayerAsync(
        Guid playerId, CancellationToken ct = default) =>
        await _collection.Find(Builders<PlaySession>.Filter.And(
                HasSeat(playerId),
                Builders<PlaySession>.Filter.Eq(s => s.Status, SessionStatus.InProgress)))
            .SortByDescending(s => s.StartedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PlaySession>> GetInProgressForPlayersAsync(
        IReadOnlyCollection<Guid> playerIds, CancellationToken ct = default)
    {
        var ids = playerIds.Select(id => (Guid?)id).ToList();
        return await _collection.Find(Builders<PlaySession>.Filter.And(
                Builders<PlaySession>.Filter.Eq(s => s.Status, SessionStatus.InProgress),
                Builders<PlaySession>.Filter.ElemMatch(
                    s => s.Seats, seat => seat.Players.Any(p => ids.Contains(p.PlayerId)))))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PlaySession>> GetFinishedBetweenAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime since, int limit, CancellationToken ct = default)
    {
        var f = Builders<PlaySession>.Filter;
        // Anybody else at the table rules it out: another account, or a guest, who has no id.
        var someoneElse = f.ElemMatch(s => s.Seats, Builders<Seat>.Filter.Or(
            Builders<Seat>.Filter.Eq(x => x.IsGhost, true),
            Builders<Seat>.Filter.ElemMatch(x => x.Players,
                Builders<SeatPlayer>.Filter.Nin(p => p.PlayerId, playerIds.Select(id => (Guid?)id)))));
        return await _collection.Find(f.And(
                f.Eq(s => s.Status, SessionStatus.Completed),
                f.Gte(s => s.CompletedAt, since),
                f.Ne(s => s.WinningSeat, null),
                f.Size(s => s.Seats, 2),
                f.Not(someoneElse)))
            .SortByDescending(s => s.CompletedAt)
            .Limit(limit)
            .ToListAsync(ct);
    }

    public async Task CreateAsync(PlaySession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        logger.LogInformation("Creating play session {SessionId}", session.SessionId);
        await _collection.InsertOneAsync(session, cancellationToken: ct);
    }

    public async Task<bool> TryUpdateAsync(PlaySession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var expected = session.Version;
        session.Version = expected + 1;
        var result = await _collection.ReplaceOneAsync(
            s => s.SessionId == session.SessionId && s.Version == expected, session, cancellationToken: ct);
        if (result.MatchedCount == 1) return true;

        session.Version = expected;
        logger.LogDebug("Play session {SessionId} was changed by someone else since version {Version}",
            session.SessionId, expected);
        return false;
    }

    public async Task DeleteAsync(Guid sessionId, CancellationToken ct = default)
    {
        logger.LogInformation("Deleting play session {SessionId}", sessionId);
        await _collection.DeleteOneAsync(s => s.SessionId == sessionId, ct);
    }
}
