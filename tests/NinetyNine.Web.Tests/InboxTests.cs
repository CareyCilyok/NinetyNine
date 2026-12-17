using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

public class InboxTests
{
    private readonly Inbox _inbox = new(NullLogger<Inbox>.Instance);
    private readonly List<Guid> _told = [];

    public InboxTests() => _inbox.Changed += _told.Add;

    [Fact]
    public void OneBrokenPage_DoesNotStopTheOthersHearing()
    {
        var inbox = new Inbox(NullLogger<Inbox>.Instance);
        var heard = 0;
        inbox.Changed += _ => throw new ObjectDisposedException("page");
        inbox.Changed += _ => throw new InvalidOperationException("broken");
        inbox.Changed += _ => heard++;

        inbox.Announce(Guid.NewGuid());

        heard.Should().Be(1);
    }

    [Fact]
    public async Task Notifications_TellTheirPlayer_WhenStoredAndWhenRead()
    {
        var store = new Notifications();
        var repo = new InboxNotificationRepository(store, _inbox);
        var me = Guid.NewGuid();

        await repo.CreateAsync(new Notification { PlayerId = me });
        _told.Should().Equal(me);

        store.Changed = 1;
        await repo.MarkReadByLinkAsync(me, "/feedback/1", DateTime.UtcNow);
        await repo.MarkAllReadAsync(me, DateTime.UtcNow);
        _told.Should().Equal(me, me, me);

        store.Changed = 0;
        await repo.MarkReadByLinkAsync(me, "/feedback/1", DateTime.UtcNow);
        await repo.MarkAllReadAsync(me, DateTime.UtcNow);
        _told.Should().HaveCount(3, "nothing was unread, so nothing changed");
    }

    [Fact]
    public async Task FriendRequests_TellWhoeverTheyWereSentTo()
    {
        var request = new FriendRequest { FromPlayerId = Guid.NewGuid(), ToPlayerId = Guid.NewGuid() };
        var repo = new InboxFriendRequestRepository(new Requests(request), _inbox);

        await repo.CreateAsync(request);
        await repo.UpdateStatusAsync(request.RequestId, FriendRequestStatus.Cancelled, DateTime.UtcNow);

        _told.Should().Equal(request.ToPlayerId, request.ToPlayerId);
    }

    [Fact]
    public async Task Invitations_TellWhoeverWasInvited()
    {
        var invitation = new CommunityInvitation { InvitedPlayerId = Guid.NewGuid() };
        var repo = new InboxInvitationRepository(new Invitations(invitation), _inbox);

        await repo.CreateAsync(invitation);
        await repo.UpdateStatusAsync(invitation.InvitationId, CommunityInvitationStatus.Declined, DateTime.UtcNow);

        _told.Should().Equal(invitation.InvitedPlayerId, invitation.InvitedPlayerId);
    }

    private sealed class Notifications : INotificationRepository
    {
        public long Changed { get; set; }

        public Task CreateAsync(Notification n, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<Notification>> ListForPlayerAsync(Guid p, int skip, int limit, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<long> CountUnreadAsync(Guid p, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<long> MarkAllReadAsync(Guid p, DateTime at, CancellationToken ct = default) => Task.FromResult(Changed);
        public Task<long> MarkReadByLinkAsync(Guid p, string link, DateTime at, CancellationToken ct = default) =>
            Task.FromResult(Changed);
        public Task<IReadOnlyCollection<Guid>> ListPlayersWithUnreadAsync(
            IReadOnlyCollection<Guid> p, string type, string link, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Requests(FriendRequest only) : IFriendRequestRepository
    {
        public Task<FriendRequest?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(id == only.RequestId ? only : null);
        public Task CreateAsync(FriendRequest r, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateStatusAsync(Guid id, FriendRequestStatus s, DateTime at, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<FriendRequest?> GetPendingAsync(Guid f, Guid t, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<FriendRequest>> ListIncomingAsync(Guid p, FriendRequestStatus? s, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<FriendRequest>> ListOutgoingAsync(Guid p, FriendRequestStatus? s, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<long> SweepExpiredAsync(DateTime olderThan, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class Invitations(CommunityInvitation only) : ICommunityInvitationRepository
    {
        public Task<CommunityInvitation?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(id == only.InvitationId ? only : null);
        public Task CreateAsync(CommunityInvitation i, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateStatusAsync(Guid id, CommunityInvitationStatus s, DateTime at, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<CommunityInvitation?> GetPendingAsync(Guid c, Guid p, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<CommunityInvitation>> ListByInviteeAsync(
            Guid p, CommunityInvitationStatus? s, CancellationToken ct) => throw new NotSupportedException();
        public Task<long> CountSentByInviterToTargetAsync(Guid i, Guid p, DateTime since, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<CommunityInvitation>> ListByCommunityAsync(
            Guid c, CommunityInvitationStatus? s, CancellationToken ct) => throw new NotSupportedException();
        public Task<long> SweepExpiredAsync(DateTime olderThan, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
