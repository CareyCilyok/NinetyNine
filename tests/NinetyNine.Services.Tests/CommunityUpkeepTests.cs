using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>What an owner needs to run a community that anybody can join, and polls that end.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class CommunityUpkeepTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly CommunityService _communities;
    private readonly PollService _polls;

    public CommunityUpkeepTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        var members = new CommunityMemberRepository(_ctx, NullLogger<CommunityMemberRepository>.Instance);
        var communities = new CommunityRepository(_ctx, NullLogger<CommunityRepository>.Instance);
        var notifications = new NotificationService(
            new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), players,
            new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
            NullLogger<NotificationService>.Instance);
        _communities = new CommunityService(
            communities, members,
            new CommunityInvitationRepository(_ctx, NullLogger<CommunityInvitationRepository>.Instance),
            new CommunityJoinRequestRepository(_ctx, NullLogger<CommunityJoinRequestRepository>.Instance),
            players, new VenueRepository(_ctx, NullLogger<VenueRepository>.Instance),
            new OwnershipTransferRepository(_ctx, NullLogger<OwnershipTransferRepository>.Instance),
            new CommunityMessageRepository(_ctx), notifications, NullLogger<CommunityService>.Instance);
        _polls = new PollService(
            new PollRepository(_ctx, NullLogger<PollRepository>.Instance),
            new VoteRepository(_ctx, NullLogger<VoteRepository>.Instance),
            members, communities, players, _communities, notifications, NullLogger<PollService>.Instance);
    }

    private async Task<Guid> Player(string name)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}@example.local" };
        await _ctx.Players.InsertOneAsync(player);
        return player.PlayerId;
    }

    private async Task<(Guid Community, Guid Owner, Guid Member)> Arrange()
    {
        var (owner, member) = (await Player("owner"), await Player("member"));
        var community = (await _communities.CreatePlayerOwnedAsync(
            owner, "Regulars", "regulars", null, CommunityVisibility.Public)).Value!.CommunityId;
        (await _communities.JoinPublicAsync(community, member)).Success.Should().BeTrue();
        return (community, owner, member);
    }

    private Task<ServiceResult<Poll>> Poll(Guid community, Guid by, string title = "Which night?") =>
        _polls.CreatePollAsync(community, by, title, null, PollType.Advisory,
            [new PollOption { Index = 0, Label = "Tuesday" }, new PollOption { Index = 1, Label = "Thursday" }], 7);

    private Task MakeOverdue(Guid poll) => _ctx.Polls.UpdateOneAsync(
        p => p.PollId == poll, Builders<Poll>.Update.Set(p => p.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));

    [Fact]
    public async Task Browsing_ShowsEveryPublicCommunity_AndFindsAnyPartOfAName()
    {
        var owner = await Player("owner");
        foreach (var (name, visibility) in new[]
                 {
                     ("North AL Aces", CommunityVisibility.Public), ("Bumpers", CommunityVisibility.Public),
                     ("Secret Aces", CommunityVisibility.Private),
                 })
            await _communities.CreatePlayerOwnedAsync(owner, name, name.Replace(' ', '-'), null, visibility);

        (await _communities.BrowsePublicAsync(null)).Select(c => c.Name).Should().Equal("Bumpers", "North AL Aces");
        (await _communities.BrowsePublicAsync("aces")).Select(c => c.Name).Should().Equal("North AL Aces");
        (await _communities.BrowsePublicAsync(".*")).Should().BeEmpty();
    }

    [Fact]
    public async Task ARemovedMember_CannotComeBack_UntilInvited()
    {
        var (community, owner, member) = await Arrange();

        (await _communities.RemoveMemberAsync(community, member, owner)).Success.Should().BeTrue();

        (await _communities.JoinPublicAsync(community, member)).ErrorCode.Should().Be("RemovedFromCommunity");
        (await _communities.RequestToJoinAsync(community, member)).ErrorCode.Should().Be("RemovedFromCommunity");

        var invitation = (await _communities.InviteAsync(community, member, owner)).Value!;
        (await _communities.RespondToInvitationAsync(invitation.InvitationId, member, accept: true)).Success.Should().BeTrue();
        (await _communities.IsMemberAsync(community, member)).Should().BeTrue();

        (await _communities.LeaveAsync(community, member)).Success.Should().BeTrue();
        (await _communities.JoinPublicAsync(community, member)).Success.Should().BeTrue("leaving is not being removed");
    }

    [Fact]
    public async Task AnOwnerOutsideTheirCommunity_JoinsAsItsOwner()
    {
        var owner = await Player("owner");
        var global = new Community { Name = "Global", Slug = "global", OwnerPlayerId = owner };
        await _ctx.Communities.InsertOneAsync(global);

        (await _communities.JoinPublicAsync(global.CommunityId, owner)).Value!.Role.Should().Be(CommunityRole.Owner);
    }

    [Fact]
    public async Task AnInvitationToADeletedCommunity_LeadsNowhere()
    {
        var (community, owner, _) = await Arrange();
        var guest = await Player("guest");
        var invitation = (await _communities.InviteAsync(community, guest, owner)).Value!;

        (await _communities.DeleteAsync(community, owner)).Success.Should().BeTrue();

        (await _communities.RespondToInvitationAsync(invitation.InvitationId, guest, accept: true)).Success.Should().BeFalse();
        (await _ctx.CommunityMembers.CountDocumentsAsync(_ => true)).Should().Be(0);
    }

    [Fact]
    public async Task AnOwnershipOfferNobodyAnswered_DoesNotBlockTheNext()
    {
        var (community, owner, member) = await Arrange();
        (await _communities.TransferOwnershipAsync(community, member, owner)).Success.Should().BeTrue();
        (await _communities.TransferOwnershipAsync(community, member, owner)).ErrorCode.Should().Be("TransferAlreadyPending");

        await _ctx.OwnershipTransfers.UpdateManyAsync(
            _ => true, Builders<OwnershipTransfer>.Update.Set(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));

        (await _communities.GetPendingTransferAsync(community)).Should().BeNull();
        (await _communities.TransferOwnershipAsync(community, member, owner)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task APollWhoseTimeIsUp_IsClosedWithItsResult()
    {
        var (community, owner, member) = await Arrange();
        var poll = (await Poll(community, owner)).Value!.PollId;
        await _polls.CastVoteAsync(poll, owner, 1);
        await _polls.CastVoteAsync(poll, member, 1);
        (await _polls.ListCommunityPollsAsync(community, PollStatus.Open)).Should().ContainSingle();

        await MakeOverdue(poll);

        (await _polls.ListCommunityPollsAsync(community, PollStatus.Open)).Should().BeEmpty();
        var closed = (await _polls.ListCommunityPollsAsync(community, PollStatus.Closed)).Single();
        closed.Result!.VoteCounts.Should().Equal(0, 2);
        closed.Result.WinningOptionIndex.Should().Be(1);
    }

    [Fact]
    public async Task OneMember_CannotFillTheListOfPolls()
    {
        var (community, owner, member) = await Arrange();

        (await Poll(community, member)).Success.Should().BeTrue();
        (await Poll(community, member)).ErrorCode.Should().Be("PollCapExceeded");
        for (var i = 0; i < 9; i++) (await Poll(community, owner)).Success.Should().BeTrue();
        (await Poll(community, owner)).ErrorCode.Should().Be("PollCapExceeded");

        foreach (var poll in await _ctx.Polls.Find(_ => true).ToListAsync()) await MakeOverdue(poll.PollId);
        (await Poll(community, owner)).Success.Should().BeTrue("the old ones have ended");
        (await Poll(community, owner, new string('x', 201))).ErrorCode.Should().Be("InvalidInput");
    }

    [Fact]
    public async Task OnlyAnOwnerOrAdminOfThatCommunity_ClosesAPollEarly()
    {
        var (community, owner, member) = await Arrange();
        var poll = (await Poll(community, member)).Value!.PollId;
        var elsewhere = (await _communities.CreatePlayerOwnedAsync(
            member, "Elsewhere", "elsewhere", null, CommunityVisibility.Public)).Value!.CommunityId;

        (await _polls.CloseEarlyAsync(community, poll, member)).Success.Should().BeFalse();
        (await _polls.CloseEarlyAsync(elsewhere, poll, member)).Success.Should().BeFalse("it is not that community's poll");
        (await _polls.CloseEarlyAsync(community, poll, owner)).Success.Should().BeTrue();
        (await _polls.CastVoteAsync(poll, owner, 0)).ErrorCode.Should().Be("PollNotOpen");
    }
}
