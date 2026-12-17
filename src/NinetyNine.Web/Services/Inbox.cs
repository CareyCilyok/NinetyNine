using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Web.Services;

/// <summary>
/// Word that what is waiting for a player has changed: a notification, a
/// friend request or a community invitation arrived, was read or was answered.
/// The menu listens, and counts again. Like the <see cref="Rail"/>, it stays in
/// this process (AD-6).
/// </summary>
public sealed class Inbox(ILogger<Inbox> logger)
{
    public event Action<Guid>? Changed;

    /// <summary>One broken listener must not stop the others, or the save that caused this.</summary>
    public void Announce(Guid playerId)
    {
        foreach (var handler in Changed?.GetInvocationList() ?? [])
        {
            try { ((Action<Guid>)handler)(playerId); }
            catch (ObjectDisposedException) { /* that page has just closed */ }
            catch (Exception ex) { logger.LogWarning(ex, "A page could not be told that its counts changed."); }
        }
    }
}

/// <summary>
/// Tells the <see cref="Inbox"/> whenever a notification is stored or read. It
/// sits on the repository so that no caller has to remember to.
/// </summary>
public sealed class InboxNotificationRepository(INotificationRepository inner, Inbox inbox) : INotificationRepository
{
    public async Task CreateAsync(Notification notification, CancellationToken ct = default)
    {
        await inner.CreateAsync(notification, ct);
        inbox.Announce(notification.PlayerId);
    }

    public Task<IReadOnlyList<Notification>> ListForPlayerAsync(
        Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default) =>
        inner.ListForPlayerAsync(playerId, skip, limit, ct);

    public Task<long> CountUnreadAsync(Guid playerId, CancellationToken ct = default) =>
        inner.CountUnreadAsync(playerId, ct);

    public async Task<long> MarkAllReadAsync(Guid playerId, DateTime readAt, CancellationToken ct = default) =>
        Announce(playerId, await inner.MarkAllReadAsync(playerId, readAt, ct));

    public async Task<long> MarkReadByLinkAsync(
        Guid playerId, string linkUrl, DateTime readAt, CancellationToken ct = default) =>
        Announce(playerId, await inner.MarkReadByLinkAsync(playerId, linkUrl, readAt, ct));

    public Task<IReadOnlyCollection<Guid>> ListPlayersWithUnreadAsync(
        IReadOnlyCollection<Guid> playerIds, string type, string linkUrl, CancellationToken ct = default) =>
        inner.ListPlayersWithUnreadAsync(playerIds, type, linkUrl, ct);

    private long Announce(Guid playerId, long changed)
    {
        if (changed > 0) inbox.Announce(playerId);
        return changed;
    }
}

/// <summary>The same for friend requests.</summary>
public sealed class InboxFriendRequestRepository(IFriendRequestRepository inner, Inbox inbox) : IFriendRequestRepository
{
    public Task<FriendRequest?> GetByIdAsync(Guid requestId, CancellationToken ct = default) =>
        inner.GetByIdAsync(requestId, ct);

    public Task<FriendRequest?> GetPendingAsync(Guid fromPlayerId, Guid toPlayerId, CancellationToken ct = default) =>
        inner.GetPendingAsync(fromPlayerId, toPlayerId, ct);

    public Task<IReadOnlyList<FriendRequest>> ListIncomingAsync(
        Guid playerId, FriendRequestStatus? status = null, CancellationToken ct = default) =>
        inner.ListIncomingAsync(playerId, status, ct);

    public Task<IReadOnlyList<FriendRequest>> ListOutgoingAsync(
        Guid playerId, FriendRequestStatus? status = null, CancellationToken ct = default) =>
        inner.ListOutgoingAsync(playerId, status, ct);

    public async Task CreateAsync(FriendRequest request, CancellationToken ct = default)
    {
        await inner.CreateAsync(request, ct);
        inbox.Announce(request.ToPlayerId);
    }

    public async Task UpdateStatusAsync(
        Guid requestId, FriendRequestStatus status, DateTime respondedAt, CancellationToken ct = default)
    {
        await inner.UpdateStatusAsync(requestId, status, respondedAt, ct);
        if (await inner.GetByIdAsync(requestId, ct) is { } request) inbox.Announce(request.ToPlayerId);
    }

    public Task<long> SweepExpiredAsync(DateTime olderThan, CancellationToken ct = default) =>
        inner.SweepExpiredAsync(olderThan, ct);
}

/// <summary>The same for community invitations, which share the Friends count.</summary>
public sealed class InboxInvitationRepository(ICommunityInvitationRepository inner, Inbox inbox)
    : ICommunityInvitationRepository
{
    public Task<CommunityInvitation?> GetByIdAsync(Guid invitationId, CancellationToken ct = default) =>
        inner.GetByIdAsync(invitationId, ct);

    public Task<CommunityInvitation?> GetPendingAsync(
        Guid communityId, Guid invitedPlayerId, CancellationToken ct = default) =>
        inner.GetPendingAsync(communityId, invitedPlayerId, ct);

    public Task<IReadOnlyList<CommunityInvitation>> ListByInviteeAsync(
        Guid invitedPlayerId, CommunityInvitationStatus? status = null, CancellationToken ct = default) =>
        inner.ListByInviteeAsync(invitedPlayerId, status, ct);

    public Task<long> CountSentByInviterToTargetAsync(
        Guid inviterPlayerId, Guid invitedPlayerId, DateTime sinceUtc, CancellationToken ct = default) =>
        inner.CountSentByInviterToTargetAsync(inviterPlayerId, invitedPlayerId, sinceUtc, ct);

    public Task<IReadOnlyList<CommunityInvitation>> ListByCommunityAsync(
        Guid communityId, CommunityInvitationStatus? status = null, CancellationToken ct = default) =>
        inner.ListByCommunityAsync(communityId, status, ct);

    public async Task CreateAsync(CommunityInvitation invitation, CancellationToken ct = default)
    {
        await inner.CreateAsync(invitation, ct);
        inbox.Announce(invitation.InvitedPlayerId);
    }

    public async Task UpdateStatusAsync(
        Guid invitationId, CommunityInvitationStatus status, DateTime respondedAt, CancellationToken ct = default)
    {
        await inner.UpdateStatusAsync(invitationId, status, respondedAt, ct);
        if (await inner.GetByIdAsync(invitationId, ct) is { } invitation) inbox.Announce(invitation.InvitedPlayerId);
    }

    public Task<long> SweepExpiredAsync(DateTime olderThan, CancellationToken ct = default) =>
        inner.SweepExpiredAsync(olderThan, ct);
}
