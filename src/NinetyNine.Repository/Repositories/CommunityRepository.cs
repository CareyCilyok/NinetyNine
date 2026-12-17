using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>
/// MongoDB-backed implementation of <see cref="ICommunityRepository"/>.
/// </summary>
public sealed class CommunityRepository(
    INinetyNineDbContext context,
    ILogger<CommunityRepository> logger) : ICommunityRepository
{
    private static readonly Collation CaseInsensitive =
        new("en", strength: CollationStrength.Secondary);

    private readonly IMongoCollection<Community> _collection = context.Communities;

    public async Task<Community?> GetByIdAsync(Guid communityId, CancellationToken ct = default)
    {
        var filter = Builders<Community>.Filter.Eq(c => c.CommunityId, communityId);
        return await _collection.Find(filter).FirstOrDefaultAsync(ct);
    }

    public async Task<Community?> GetBySlugAsync(string slug, CancellationToken ct = default)
    {
        var filter = Builders<Community>.Filter.Eq(c => c.Slug, slug);
        return await _collection.Find(filter).FirstOrDefaultAsync(ct);
    }

    public async Task<Community?> GetByNameAsync(string name, CancellationToken ct = default)
    {
        // Use the collation-strength-2 index for case-insensitive match.
        var filter = Builders<Community>.Filter.Eq(c => c.Name, name);
        var options = new FindOptions { Collation = CaseInsensitive };
        return await _collection.Find(filter, options).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Community>> ListByOwnerPlayerAsync(Guid ownerPlayerId, CancellationToken ct = default)
    {
        var filter = Builders<Community>.Filter.Eq(c => c.OwnerPlayerId, ownerPlayerId);
        var results = await _collection.Find(filter)
            .SortBy(c => c.Name)
            .ToListAsync(ct);
        return results.AsReadOnly();
    }

    public async Task<IReadOnlyList<Community>> SearchPublicByNameAsync(
        string? name,
        int limit = 20,
        CancellationToken ct = default)
    {
        // Only public communities: a private one must never surface here.
        var filter = Builders<Community>.Filter.Eq(c => c.Visibility, CommunityVisibility.Public);
        if (!string.IsNullOrWhiteSpace(name))
            filter &= Builders<Community>.Filter.Regex(
                c => c.Name,
                new MongoDB.Bson.BsonRegularExpression(
                    System.Text.RegularExpressions.Regex.Escape(name.Trim()), "i"));

        var results = await _collection.Find(filter)
            .SortBy(c => c.Name)
            .Limit(limit)
            .ToListAsync(ct);

        return results.AsReadOnly();
    }

    public async Task<IReadOnlyList<Community>> ListChildrenAsync(
        Guid? parentCommunityId, CancellationToken ct = default)
    {
        var filter = parentCommunityId is Guid pid
            ? Builders<Community>.Filter.Eq(c => c.ParentCommunityId, pid)
            : Builders<Community>.Filter.Eq(c => c.ParentCommunityId, (Guid?)null);

        var results = await _collection.Find(filter)
            .SortBy(c => c.Name)
            .ToListAsync(ct);
        return results.AsReadOnly();
    }

    public async Task<IReadOnlyList<Community>> ListAllAsync(CancellationToken ct = default)
    {
        var results = await _collection.Find(FilterDefinition<Community>.Empty)
            .SortBy(c => c.Name)
            .ToListAsync(ct);
        return results.AsReadOnly();
    }

    public async Task CreateAsync(Community community, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(community);
        logger.LogInformation(
            "Creating community {CommunityId} '{Name}' (owner {OwnerPlayerId})",
            community.CommunityId, community.Name, community.OwnerPlayerId);
        await _collection.InsertOneAsync(community, cancellationToken: ct);
    }

    public async Task UpdateAsync(Community community, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(community);

        await SetAsync(community.CommunityId, Builders<Community>.Update
            .Set(c => c.Name, community.Name)
            .Set(c => c.Slug, community.Slug)
            .Set(c => c.Description, community.Description)
            .Set(c => c.Visibility, community.Visibility)
            .Set(c => c.ShowsResults, community.ShowsResults)
            .Set(c => c.ParentCommunityId, community.ParentCommunityId)
            .Set(c => c.SchemaVersion, community.SchemaVersion), ct);
    }

    public Task SetOwnerAsync(Guid communityId, Guid ownerPlayerId, CancellationToken ct = default) =>
        SetAsync(communityId, Builders<Community>.Update.Set(c => c.OwnerPlayerId, ownerPlayerId), ct);

    public Task SetRemovedAsync(Guid communityId, Guid playerId, bool removed, CancellationToken ct = default) =>
        SetAsync(communityId, removed
            ? Builders<Community>.Update.AddToSet(c => c.RemovedPlayerIds, playerId)
            : Builders<Community>.Update.Pull(c => c.RemovedPlayerIds, playerId), ct);

    private async Task SetAsync(Guid communityId, UpdateDefinition<Community> update, CancellationToken ct)
    {
        var result = await _collection.UpdateOneAsync(c => c.CommunityId == communityId, update, cancellationToken: ct);
        if (result.MatchedCount == 0)
            throw new KeyNotFoundException($"Community {communityId} not found.");
    }

    public async Task DeleteAsync(Guid communityId, CancellationToken ct = default)
    {
        var filter = Builders<Community>.Filter.Eq(c => c.CommunityId, communityId);
        await _collection.DeleteOneAsync(filter, ct);
        logger.LogInformation("Deleted community {CommunityId}", communityId);
    }
}
