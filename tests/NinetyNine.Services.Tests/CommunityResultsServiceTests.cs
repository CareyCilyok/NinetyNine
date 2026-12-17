using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services.Tests;

/// <summary>Whose finished games a community shows, and to whom.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class CommunityResultsServiceTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly CommunityService _communities;
    private readonly FriendService _friends;
    private readonly CommunityResultsService _results;
    private readonly FeedbackOptions _siteOwners = new();

    public CommunityResultsServiceTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        var members = new CommunityMemberRepository(_ctx, NullLogger<CommunityMemberRepository>.Instance);
        var communities = new CommunityRepository(_ctx, NullLogger<CommunityRepository>.Instance);
        var notifications = new NotificationService(
            new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), players,
            new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
            NullLogger<NotificationService>.Instance);
        _friends = new FriendService(
            new FriendshipRepository(_ctx, NullLogger<FriendshipRepository>.Instance),
            new FriendRequestRepository(_ctx, NullLogger<FriendRequestRepository>.Instance),
            players, new PlayerBlockRepository(_ctx, NullLogger<PlayerBlockRepository>.Instance),
            notifications, NullLogger<FriendService>.Instance);
        _communities = new CommunityService(
            communities, members,
            new CommunityInvitationRepository(_ctx, NullLogger<CommunityInvitationRepository>.Instance),
            new CommunityJoinRequestRepository(_ctx, NullLogger<CommunityJoinRequestRepository>.Instance),
            players, new VenueRepository(_ctx, NullLogger<VenueRepository>.Instance),
            new OwnershipTransferRepository(_ctx, NullLogger<OwnershipTransferRepository>.Instance),
            new CommunityMessageRepository(_ctx), notifications, NullLogger<CommunityService>.Instance);
        _results = new CommunityResultsService(
            communities, members,
            new PlaySessionRepository(_ctx, NullLogger<PlaySessionRepository>.Instance),
            new RackRepository(_ctx, NullLogger<RackRepository>.Instance),
            new MatchRepository(_ctx, NullLogger<MatchRepository>.Instance),
            new GameRepository(_ctx, NullLogger<GameRepository>.Instance),
            players, _friends, Options.Create(_siteOwners));
    }

    private async Task<Guid> Player(string name)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}@example.local" };
        await _ctx.Players.InsertOneAsync(player);
        return player.PlayerId;
    }

    private async Task<Guid> Community(Guid owner, CommunityVisibility visibility = CommunityVisibility.Public) =>
        (await _communities.CreatePlayerOwnedAsync(owner, "The Chalkboard", "the-chalkboard", null, visibility, showsResults: true))
        .Value!.CommunityId;

    private async Task<Guid> Member(Guid community, string name, bool shares = true)
    {
        var player = await Player(name);
        (await _communities.JoinPublicAsync(community, player)).Success.Should().BeTrue();
        if (shares) (await _results.SetSharingAsync(player, community, true)).Success.Should().BeTrue();
        return player;
    }

    private static Seat Of(Guid player) => new() { Players = [new SeatPlayer { PlayerId = player }], Target = 1 };

    private async Task<PlaySession> Race(Seat one, Seat? two, TimeSpan? ago = null, Action<PlaySession>? change = null)
    {
        var session = new PlaySession
        {
            Seats = two is null ? [one] : [one, two],
            Parts = [new SessionPart { Discipline = GameDiscipline.NineBall }],
            Table = new TableSpec { Size = TableSize.NineFoot },
            Status = SessionStatus.Completed,
            WinningSeat = 0,
            CompletedAt = DateTime.UtcNow - (ago ?? TimeSpan.Zero),
        };
        change?.Invoke(session);
        await _ctx.PlaySessions.InsertOneAsync(session);
        return session;
    }

    [Fact]
    public async Task AGame_ShowsOnlyWhenEverybodyInItAgreed_AndWasAMember()
    {
        var owner = await Player("owner");
        var community = await Community(owner);
        var (tom, jeri) = (await Member(community, "tom"), await Member(community, "jeri"));
        var quiet = await Member(community, "quiet", shares: false);
        var outsider = await Player("outsider");

        await Race(Of(tom), Of(jeri));
        await Race(Of(tom), Of(quiet));
        await Race(Of(tom), Of(outsider));
        await Race(Of(tom), new Seat { IsGhost = true });
        await Race(Of(tom), new Seat { Players = [new SeatPlayer { GuestName = "Sam" }] });
        await Race(Of(tom), null);
        await Race(Of(jeri), Of(tom), change: s => { s.Status = SessionStatus.InProgress; s.CompletedAt = null; s.WinningSeat = null; });
        await Race(Of(jeri), Of(tom), change: s => s.WinningSeat = null);

        var only = (await _results.ListAsync(quiet, community))!.Should().ContainSingle().Subject;
        only.Sides.Select(s => (s.Players.Single().Name, s.Won)).Should().Equal(("tom", true), ("jeri", false));
        (only.Game, only.Table, only.Handicapped).Should().Be((GameDiscipline.NineBall, TableSize.NineFoot, false));
    }

    [Fact]
    public async Task Agreeing_CoversOnlyWhatComesAfter_AndCanBeTakenBack()
    {
        var community = await Community(await Player("owner"));
        var (tom, jeri) = (await Member(community, "tom"), await Member(community, "jeri"));
        await Race(Of(tom), Of(jeri), ago: TimeSpan.FromHours(1));
        (await _results.ListAsync(tom, community)).Should().BeEmpty("it was finished before they agreed");

        await Race(Of(tom), Of(jeri));
        (await _results.ListAsync(tom, community)).Should().ContainSingle();
        await _results.SetSharingAsync(tom, community, true);
        (await _results.ListAsync(tom, community)).Should().ContainSingle("agreeing twice changes nothing");

        await _results.SetSharingAsync(jeri, community, false);
        (await _results.ListAsync(tom, community)).Should().BeEmpty();
        await _results.SetSharingAsync(jeri, community, true);
        (await _results.ListAsync(tom, community)).Should().BeEmpty("it starts again from now");
    }

    [Fact]
    public async Task OnlyMembersSeeResults_AndNeverThoseOfSomebodyBlocked()
    {
        var owner = await Player("owner");
        var community = await Community(owner);
        var (tom, jeri) = (await Member(community, "tom"), await Member(community, "jeri"));
        var eli = await Member(community, "eli", shares: false);
        await Race(Of(tom), Of(jeri));

        (await _results.ListAsync(await Player("stranger"), community)).Should().BeNull();
        (await _results.ListAsync(eli, community)).Should().ContainSingle();
        await _friends.BlockPlayerAsync(jeri, eli);
        (await _results.ListAsync(eli, community)).Should().BeEmpty();

        await _communities.UpdateAsync(community, owner, new CommunityUpdate(ShowsResults: false));
        (await _results.ListAsync(tom, community)).Should().BeNull("the owner switched them off");
    }

    [Fact]
    public async Task APrivateCommunityMadePublic_AsksItsMembersAgain()
    {
        var owner = await Player("owner");
        var community = await Community(owner, CommunityVisibility.Private);
        await _results.SetSharingAsync(owner, community, true);

        await _communities.UpdateAsync(community, owner, new CommunityUpdate(Name: "Renamed", Visibility: CommunityVisibility.Private));
        (await _results.IsSharingAsync(owner, community)).Should().BeTrue();

        await _communities.UpdateAsync(community, owner, new CommunityUpdate(Visibility: CommunityVisibility.Public));
        (await _results.IsSharingAsync(owner, community)).Should().BeFalse();
    }

    [Fact]
    public async Task ANewOwner_AndTheOldOne_KeepTheirChoice()
    {
        var owner = await Player("owner");
        var community = await Community(owner);
        var tom = await Member(community, "tom");
        var transfer = (await _communities.TransferOwnershipAsync(community, tom, owner)).Value!;

        (await _communities.RespondToTransferAsync(transfer.TransferId, tom, accept: true)).Success.Should().BeTrue();

        (await _results.IsSharingAsync(tom, community)).Should().BeTrue();
        (await _results.IsSharingAsync(owner, community)).Should().BeFalse();
    }

    [Fact]
    public async Task AWeightedRace_SaysSo_ButNotWhat()
    {
        var community = await Community(await Player("owner"));
        var (tom, jeri) = (await Member(community, "tom"), await Member(community, "jeri"));
        await Race(Of(tom), Of(jeri), change: s => s.HandicapNote = "Jeri can't make a bank");

        var result = (await _results.ListAsync(tom, community))!.Single();

        result.Handicapped.Should().BeTrue();
        System.Text.Json.JsonSerializer.Serialize(result).Should().NotContain("bank");
    }

    [Fact]
    public async Task ANinetyNineMatch_ShowsItsTotals()
    {
        var community = await Community(await Player("owner"));
        var (tom, jeri) = (await Member(community, "tom"), await Member(community, "jeri"));
        var cards = new[] { (tom, 5), (jeri, 7) }.Select(x => new Game
        {
            PlayerId = x.Item1,
            TableSize = TableSize.SevenFoot,
            GameState = GameState.Completed,
            Frames = [new Frame { FrameNumber = 1, BallCount = x.Item2, IsCompleted = true }],
        }).ToList();
        await _ctx.Games.InsertManyAsync(cards);
        Match Between(params Guid[] players) => new()
        {
            Rotation = MatchRotation.Concurrent,
            PlayerIds = [.. players],
            GameIds = [.. cards.Select(c => c.GameId)],
            Status = MatchStatus.Completed,
            CompletedAt = DateTime.UtcNow,
            WinnerPlayerId = jeri,
        };
        await _ctx.Matches.InsertManyAsync([Between(tom, jeri), Between(tom, jeri, Guid.NewGuid())]);

        var result = (await _results.ListAsync(tom, community))!.Should().ContainSingle("the other had an outsider in it").Subject;

        (result.Game, result.Table).Should().Be((GameDiscipline.Standard99, TableSize.SevenFoot));
        result.Sides.Select(s => (s.Players.Single().Name, s.Score, s.Won)).Should().Equal(("tom", 5, false), ("jeri", 7, true));
    }

    [Fact]
    public async Task OnlyTheSiteOwnersCommunity_IsSuggested()
    {
        var (siteOwner, somebody) = (await Player("siteowner"), await Player("somebody"));
        var player = await Player("player");
        await _communities.CreatePlayerOwnedAsync(somebody, "Free prizes", "free", null, CommunityVisibility.Public, showsResults: true);
        _siteOwners.TriagerPlayerIds.Add(siteOwner);
        (await _results.FindSuggestionAsync(player)).Should().BeNull();

        var community = await Community(siteOwner);
        (await _results.FindSuggestionAsync(player))!.Value.IsMember.Should().BeFalse();
        await _communities.JoinPublicAsync(community, player);
        (await _results.FindSuggestionAsync(player))!.Value.IsMember.Should().BeTrue();
        await _results.SetSharingAsync(player, community, true);
        (await _results.FindSuggestionAsync(player)).Should().BeNull();

        await _communities.RemoveMemberAsync(community, player, siteOwner);
        (await _results.FindSuggestionAsync(player)).Should().BeNull("they cannot come back by themselves");
    }
}
