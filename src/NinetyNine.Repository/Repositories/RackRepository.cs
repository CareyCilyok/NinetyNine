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

    public async Task<IReadOnlyList<Rack>> GetByMatchAsync(
        Guid matchId, CancellationToken ct = default)
    {
        var filter = Builders<Rack>.Filter.Eq(r => r.MatchId, matchId);
        var results = await _collection.Find(filter)
            .SortBy(r => r.RackNumber)
            .ToListAsync(ct);

        return results.AsReadOnly();
    }

    public async Task<Rack?> GetActiveForMatchAsync(
        Guid matchId, CancellationToken ct = default)
    {
        // "Live" is CompletedAt == null. A match should only ever have one,
        // but sort so a stray earlier open rack is returned before a later
        // one rather than being picked arbitrarily.
        var filter = Builders<Rack>.Filter.And(
            Builders<Rack>.Filter.Eq(r => r.MatchId, matchId),
            Builders<Rack>.Filter.Eq(r => r.CompletedAt, null));

        return await _collection.Find(filter)
            .SortBy(r => r.RackNumber)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<int> GetHighestRackNumberAsync(
        Guid matchId, CancellationToken ct = default)
    {
        var filter = Builders<Rack>.Filter.Eq(r => r.MatchId, matchId);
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
            "Creating rack {RackId} ({Discipline} #{RackNumber}) for match {MatchId}",
            rack.RackId, rack.Discipline, rack.RackNumber, rack.MatchId);
        await _collection.InsertOneAsync(rack, cancellationToken: ct);
    }

    public async Task UpdateAsync(Rack rack, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rack);
        logger.LogDebug("Updating rack {RackId}", rack.RackId);
        var filter = Builders<Rack>.Filter.Eq(r => r.RackId, rack.RackId);
        var result = await _collection.ReplaceOneAsync(filter, rack, cancellationToken: ct);

        if (result.MatchedCount == 0)
            throw new KeyNotFoundException($"Rack {rack.RackId} not found.");
    }

    public async Task DeleteByMatchAsync(Guid matchId, CancellationToken ct = default)
    {
        logger.LogInformation("Deleting all racks for match {MatchId}", matchId);
        var filter = Builders<Rack>.Filter.Eq(r => r.MatchId, matchId);
        await _collection.DeleteManyAsync(filter, cancellationToken: ct);
    }
}
