using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>Data access contract for <see cref="CommunityMessage"/> documents.</summary>
public interface ICommunityMessageRepository
{
    Task<CommunityMessage?> GetByIdAsync(Guid messageId, CancellationToken ct = default);

    /// <summary>A community's messages, newest first, optionally only those before a moment.</summary>
    Task<IReadOnlyList<CommunityMessage>> ListAsync(
        Guid communityId, DateTime? before, int limit, CancellationToken ct = default);

    /// <summary>Messages posted after a moment, by anyone but one player, newest first.</summary>
    Task<IReadOnlyList<CommunityMessage>> ListSinceAsync(
        Guid communityId, DateTime after, Guid exceptAuthorId, int limit, CancellationToken ct = default);

    Task<long> CountByAuthorSinceAsync(Guid authorId, DateTime since, CancellationToken ct = default);
    Task AddAsync(CommunityMessage message, CancellationToken ct = default);
    Task DeleteAsync(Guid messageId, CancellationToken ct = default);
    Task DeleteByCommunityAsync(Guid communityId, CancellationToken ct = default);
    Task DeleteByAuthorAsync(Guid authorId, CancellationToken ct = default);
}
