using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>MongoDB-backed implementation of <see cref="IDrillSessionRepository"/>.</summary>
public sealed class DrillSessionRepository(
    INinetyNineDbContext context, ILogger<DrillSessionRepository> logger) : IDrillSessionRepository
{
    private readonly IMongoCollection<DrillSession> _collection = context.DrillSessions;

    public async Task<DrillSession?> GetByIdAsync(Guid sessionId, CancellationToken ct = default) =>
        await _collection.Find(s => s.DrillSessionId == sessionId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<DrillSession>> GetForPlayerAsync(
        Guid playerId, int limit, CancellationToken ct = default) =>
        await _collection.Find(s => s.PlayerId == playerId)
            .SortByDescending(s => s.StartedAt)
            .Limit(limit)
            .ToListAsync(ct);

    public Task CreateAsync(DrillSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _collection.InsertOneAsync(session, cancellationToken: ct);
    }

    public async Task<bool> TryUpdateAsync(DrillSession session, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        var expected = session.Version;
        session.Version = expected + 1;
        var result = await _collection.ReplaceOneAsync(
            s => s.DrillSessionId == session.DrillSessionId && s.Version == expected, session, cancellationToken: ct);
        if (result.MatchedCount == 1) return true;

        session.Version = expected;
        logger.LogDebug("Drill session {SessionId} was changed since version {Version}", session.DrillSessionId, expected);
        return false;
    }

    public Task DeleteAsync(Guid sessionId, CancellationToken ct = default) =>
        _collection.DeleteOneAsync(s => s.DrillSessionId == sessionId, ct);

    public Task DeleteForPlayerAsync(Guid playerId, CancellationToken ct = default) =>
        _collection.DeleteManyAsync(s => s.PlayerId == playerId, ct);
}
