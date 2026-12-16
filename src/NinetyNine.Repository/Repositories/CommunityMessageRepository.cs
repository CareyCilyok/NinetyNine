using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>MongoDB-backed implementation of <see cref="ICommunityMessageRepository"/>.</summary>
public sealed class CommunityMessageRepository(INinetyNineDbContext context) : ICommunityMessageRepository
{
    private readonly IMongoCollection<CommunityMessage> _collection = context.CommunityMessages;

    public async Task<CommunityMessage?> GetByIdAsync(Guid messageId, CancellationToken ct = default) =>
        await _collection.Find(m => m.MessageId == messageId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CommunityMessage>> ListAsync(
        Guid communityId, DateTime? before, int limit, CancellationToken ct = default)
    {
        var f = Builders<CommunityMessage>.Filter;
        var filter = f.Eq(m => m.CommunityId, communityId);
        if (before is { } moment) filter &= f.Lt(m => m.PostedAt, moment);
        return await _collection.Find(filter).SortByDescending(m => m.PostedAt).Limit(limit).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CommunityMessage>> ListSinceAsync(
        Guid communityId, DateTime after, Guid exceptAuthorId, int limit, CancellationToken ct = default) =>
        await _collection
            .Find(m => m.CommunityId == communityId && m.PostedAt > after && m.AuthorId != exceptAuthorId)
            .SortByDescending(m => m.PostedAt)
            .Limit(limit)
            .ToListAsync(ct);

    public Task<long> CountByAuthorSinceAsync(Guid authorId, DateTime since, CancellationToken ct = default) =>
        _collection.CountDocumentsAsync(m => m.AuthorId == authorId && m.PostedAt >= since, cancellationToken: ct);

    public Task AddAsync(CommunityMessage message, CancellationToken ct = default) =>
        _collection.InsertOneAsync(message, cancellationToken: ct);

    public Task DeleteAsync(Guid messageId, CancellationToken ct = default) =>
        _collection.DeleteOneAsync(m => m.MessageId == messageId, ct);

    public Task DeleteByCommunityAsync(Guid communityId, CancellationToken ct = default) =>
        _collection.DeleteManyAsync(m => m.CommunityId == communityId, ct);

    public Task DeleteByAuthorAsync(Guid authorId, CancellationToken ct = default) =>
        _collection.DeleteManyAsync(m => m.AuthorId == authorId, ct);
}
