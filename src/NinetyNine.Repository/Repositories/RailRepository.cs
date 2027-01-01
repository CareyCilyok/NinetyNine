using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

public sealed class RailRepository(INinetyNineDbContext db) : IRailRepository
{
    public async Task<IReadOnlyList<RailMessage>> ListMessagesAsync(Guid tableId, int limit, CancellationToken ct = default)
    {
        var newest = await db.RailMessages.Find(m => m.TableId == tableId && m.DeletedAt == null)
            .SortByDescending(m => m.PostedAt).Limit(limit).ToListAsync(ct);
        newest.Reverse();
        return newest;
    }

    public async Task<RailMessage?> GetMessageAsync(Guid messageId, CancellationToken ct = default) =>
        await db.RailMessages.Find(m => m.MessageId == messageId).FirstOrDefaultAsync(ct);

    public Task<long> CountMessagesSinceAsync(Guid authorId, DateTime since, CancellationToken ct = default) =>
        db.RailMessages.CountDocumentsAsync(m => m.AuthorId == authorId && m.PostedAt >= since, cancellationToken: ct);

    public Task AddMessageAsync(RailMessage message, CancellationToken ct = default) =>
        db.RailMessages.InsertOneAsync(message, cancellationToken: ct);

    public Task DeleteMessageAsync(Guid messageId, CancellationToken ct = default) =>
        db.RailMessages.UpdateOneAsync(m => m.MessageId == messageId,
            Builders<RailMessage>.Update.Set(m => m.Body, "").Set(m => m.DeletedAt, DateTime.UtcNow), cancellationToken: ct);

    public async Task<RailPass?> GetPassAsync(Guid passId, CancellationToken ct = default) =>
        await db.RailPasses.Find(p => p.PassId == passId).FirstOrDefaultAsync(ct);

    public async Task<RailPass?> GetPassAsync(Guid tableId, Guid requesterId, CancellationToken ct = default) =>
        await db.RailPasses.Find(p => p.TableId == tableId && p.RequesterId == requesterId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<RailPass>> ListPassesAsync(Guid tableId, CancellationToken ct = default) =>
        await db.RailPasses.Find(p => p.TableId == tableId).SortBy(p => p.AskedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<RailPass>> ListWaitingForPlayerAsync(Guid playerId, CancellationToken ct = default) =>
        await db.RailPasses.Find(p => p.PlayerIds.Contains(playerId) && p.Status == RailPassStatus.Waiting)
            .SortBy(p => p.AskedAt).ToListAsync(ct);

    public Task<long> CountAskedSinceAsync(Guid requesterId, DateTime since, CancellationToken ct = default) =>
        db.RailPasses.CountDocumentsAsync(p => p.RequesterId == requesterId && p.AskedAt >= since, cancellationToken: ct);

    public Task AddPassAsync(RailPass pass, CancellationToken ct = default) =>
        db.RailPasses.InsertOneAsync(pass, cancellationToken: ct);

    public async Task<bool> UpdatePassAsync(RailPass pass, RailPassStatus expected, CancellationToken ct = default) =>
        (await db.RailPasses.ReplaceOneAsync(p => p.PassId == pass.PassId && p.Status == expected, pass, cancellationToken: ct))
            .ModifiedCount == 1;

    public async Task DeleteByPlayerAsync(Guid playerId, CancellationToken ct = default)
    {
        await db.RailMessages.DeleteManyAsync(m => m.AuthorId == playerId, ct);
        await db.RailPasses.DeleteManyAsync(p => p.RequesterId == playerId, ct);
    }
}
