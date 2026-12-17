using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

public sealed class NotificationRepository(
    INinetyNineDbContext context,
    ILogger<NotificationRepository> logger) : INotificationRepository
{
    private readonly IMongoCollection<Notification> _collection =
        context.Notifications;

    public async Task CreateAsync(Notification notification, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(notification);
        await _collection.InsertOneAsync(notification, cancellationToken: ct);
        logger.LogDebug(
            "Created notification {NotificationId} type={Type} for player {PlayerId}",
            notification.NotificationId, notification.Type, notification.PlayerId);
    }

    public async Task<IReadOnlyList<Notification>> ListForPlayerAsync(
        Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default)
    {
        var filter = Builders<Notification>.Filter.Eq(n => n.PlayerId, playerId);
        var results = await _collection.Find(filter)
            .SortByDescending(n => n.CreatedAt)
            .Skip(skip)
            .Limit(limit)
            .ToListAsync(ct);
        return results.AsReadOnly();
    }

    public async Task<long> CountUnreadAsync(Guid playerId, CancellationToken ct = default)
    {
        return await _collection.CountDocumentsAsync(Unread(playerId), cancellationToken: ct);
    }

    public Task<long> MarkAllReadAsync(Guid playerId, DateTime readAt, CancellationToken ct = default) =>
        MarkReadAsync(Unread(playerId), readAt, ct);

    public Task<long> MarkReadByLinkAsync(
        Guid playerId, string linkUrl, DateTime readAt, CancellationToken ct = default) =>
        MarkReadAsync(
            Unread(playerId) & Builders<Notification>.Filter.Where(
                n => n.LinkUrl == linkUrl || n.LinkUrl!.StartsWith(linkUrl + "#")),
            readAt, ct);

    public async Task<IReadOnlyCollection<Guid>> ListPlayersWithUnreadAsync(
        IReadOnlyCollection<Guid> playerIds, string type, string linkUrl, CancellationToken ct = default)
    {
        var found = await _collection.DistinctAsync(
            n => n.PlayerId,
            n => playerIds.Contains(n.PlayerId) && n.ReadAt == null && n.Type == type && n.LinkUrl == linkUrl,
            cancellationToken: ct);
        return await found.ToListAsync(ct);
    }

    private static FilterDefinition<Notification> Unread(Guid playerId) =>
        Builders<Notification>.Filter.Eq(n => n.PlayerId, playerId)
        & Builders<Notification>.Filter.Eq(n => n.ReadAt, null);

    private async Task<long> MarkReadAsync(
        FilterDefinition<Notification> filter, DateTime readAt, CancellationToken ct)
    {
        var update = Builders<Notification>.Update.Set(n => n.ReadAt, readAt);
        var result = await _collection.UpdateManyAsync(filter, update, cancellationToken: ct);
        return result.ModifiedCount;
    }
}
