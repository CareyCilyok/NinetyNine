using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// MongoDB-backed implementation of <see cref="IRackRepository"/>.
/// </summary>
public sealed class RackRepository(INinetyNineDbContext context, ILogger<RackRepository> logger)
    : IRackRepository
{
    private readonly IMongoCollection<Rack> _collection = context.Racks;

    public async Task<Rack?> GetByIdAsync(Guid rackId, CancellationToken ct = default)
    {
        logger.LogDebug("Getting rack by ID {RackId}", rackId);
        var filter = Builders<Rack>.Filter.Eq(r => r.RackId, rackId);
        return await _collection.Find(filter).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Rack>> GetBySessionAsync(
        Guid sessionId, CancellationToken ct = default)
    {
        var filter = Builders<Rack>.Filter.Eq(r => r.SessionId, sessionId);
        var results = await _collection.Find(filter)
            .SortBy(r => r.RackNumber)
            .ToListAsync(ct);

        return results.AsReadOnly();
    }

    public async Task<IReadOnlyList<Rack>> GetBySessionsAsync(
        IReadOnlyCollection<Guid> sessionIds, CancellationToken ct = default) =>
        await _collection.Find(Builders<Rack>.Filter.In(r => r.SessionId, sessionIds))
            .SortBy(r => r.RackNumber)
            .ToListAsync(ct);

    public async Task<Rack?> GetActiveForSessionAsync(
        Guid sessionId, CancellationToken ct = default)
    {
        // "Live" is CompletedAt == null. A session should only ever have one,
        // but sort so a stray earlier open rack is returned before a later
        // one rather than being picked arbitrarily.
        var filter = Builders<Rack>.Filter.And(
            Builders<Rack>.Filter.Eq(r => r.SessionId, sessionId),
            Builders<Rack>.Filter.Eq(r => r.CompletedAt, null));

        return await _collection.Find(filter)
            .SortBy(r => r.RackNumber)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<int> GetHighestRackNumberAsync(
        Guid sessionId, CancellationToken ct = default)
    {
        var filter = Builders<Rack>.Filter.Eq(r => r.SessionId, sessionId);
        var highest = await _collection.Find(filter)
            .SortByDescending(r => r.RackNumber)
            .Limit(1)
            .FirstOrDefaultAsync(ct);

        return highest?.RackNumber ?? 0;
    }

    public async Task CreateAsync(Rack rack, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rack);
        logger.LogInformation(
            "Creating rack {RackId} ({Discipline} #{RackNumber}) for session {SessionId}",
            rack.RackId, rack.Discipline, rack.RackNumber, rack.SessionId);
        await _collection.InsertOneAsync(rack, cancellationToken: ct);
    }

    public async Task<bool> TryUpdateAsync(Rack rack, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rack);
        var expected = rack.Version;
        var filter = Builders<Rack>.Filter.And(
            Builders<Rack>.Filter.Eq(r => r.RackId, rack.RackId),
            Builders<Rack>.Filter.Eq(r => r.Version, expected));

        rack.Version = expected + 1;
        var result = await _collection.ReplaceOneAsync(filter, rack, cancellationToken: ct);
        if (result.MatchedCount == 1) return true;

        rack.Version = expected;
        logger.LogDebug("Rack {RackId} was changed by someone else since version {Version}",
            rack.RackId, expected);
        return false;
    }

    public async Task DeleteAsync(Guid rackId, CancellationToken ct = default) =>
        await _collection.DeleteOneAsync(r => r.RackId == rackId, ct);

    public async Task DeleteBySessionAsync(Guid sessionId, CancellationToken ct = default)
    {
        logger.LogInformation("Deleting all racks for session {SessionId}", sessionId);
        var filter = Builders<Rack>.Filter.Eq(r => r.SessionId, sessionId);
        await _collection.DeleteManyAsync(filter, cancellationToken: ct);
    }
}
