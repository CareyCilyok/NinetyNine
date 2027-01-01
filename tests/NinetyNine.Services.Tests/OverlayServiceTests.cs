using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>The score footer for streaming: who its address belongs to, and what it shows.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class OverlayServiceTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly PlayerRepository _players;
    private readonly GameService _games;
    private readonly PlaySessionService _sets;
    private readonly Clock _clock = new();
    private readonly OverlayService _service;

    public OverlayServiceTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        _players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        var games = new GameRepository(_ctx, NullLogger<GameRepository>.Instance);
        var matches = new MatchRepository(_ctx, NullLogger<MatchRepository>.Instance);
        _games = new GameService(games, NullLogger<GameService>.Instance, matches);
        var friends = new FriendService(
            new FriendshipRepository(_ctx, NullLogger<FriendshipRepository>.Instance),
            new FriendRequestRepository(_ctx, NullLogger<FriendRequestRepository>.Instance),
            _players,
            new PlayerBlockRepository(_ctx, NullLogger<PlayerBlockRepository>.Instance),
            new NotificationService(
                new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), _players,
                new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
                NullLogger<NotificationService>.Instance),
            NullLogger<FriendService>.Instance);
        var sessions = new PlaySessionRepository(_ctx, NullLogger<PlaySessionRepository>.Instance);
        var racks = new RackRepository(_ctx, NullLogger<RackRepository>.Instance);
        var sweat = new SweatService(games, matches, _players, sessions, racks, friends, new RailRepository(_ctx));
        _sets = new PlaySessionService(sessions, racks, friends, NullLogger<PlaySessionService>.Instance);
        _service = new OverlayService(_players, games, sessions, sweat, _clock);
    }

    private async Task<Guid> Player(string name, bool sweatable = true)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}@example.local", FriendsCanSweat = sweatable };
        await _ctx.Players.InsertOneAsync(player);
        return player.PlayerId;
    }

    [Fact]
    public async Task AnAddress_BelongsToItsOwner_UntilRenewedOrRemoved()
    {
        var carey = await Player("carey");
        (await _service.TokenAsync(carey)).Should().BeNull("nobody has one until they ask");

        var first = await _service.RenewAsync(carey);
        first.Length.Should().BeGreaterThanOrEqualTo(43, "32 random bytes");
        (await _service.OwnerAsync(first)).Should().Be(carey);

        var second = await _service.RenewAsync(carey);
        second.Should().NotBe(first);
        (await _service.OwnerAsync(first)).Should().BeNull("a new address stops the old one");
        (await _service.OwnerAsync(second)).Should().Be(carey);

        await _service.RemoveAsync(carey);
        (await _service.OwnerAsync(second)).Should().BeNull();
        (await _service.OwnerAsync("")).Should().BeNull();
        (await _service.OwnerAsync("not-an-address")).Should().BeNull();
    }

    [Fact]
    public async Task ADeletedAccount_HasNoFooter()
    {
        var carey = await Player("carey");
        var token = await _service.RenewAsync(carey);
        var player = (await _players.GetByIdAsync(carey))!;
        player.RetiredAt = DateTime.UtcNow;
        await _players.UpdateAsync(player);

        (await _service.OwnerAsync(token)).Should().BeNull();
    }

    [Fact]
    public async Task ItShowsTheOwnersLatestGame_AsTheRailSeesIt()
    {
        var carey = await Player("carey", sweatable: false);
        (await _service.ScoreAsync(carey)).Should().Be(OverlayScore.Nothing);

        var game = await _games.StartNewGameAsync(carey, Guid.NewGuid(), TableSize.NineFoot);
        await _games.RecordFrameAsync(game.GameId, 1, new FrameEntry(true, [1, 2, 9], false, 1));

        var score = await _service.ScoreAsync(carey);
        score.Set.Should().BeNull();
        score.Game!.Cards.Should().ContainSingle().Which.Game.TotalScore.Should().Be(5,
            "its owner is streaming it, so friends-can-sweat being off does not hide it");

        _clock.Advance(ISweatService.LiveFor + TimeSpan.FromMinutes(1));
        (await _service.ScoreAsync(carey)).Should().Be(OverlayScore.Nothing, "a game nobody has touched for hours is off");
    }

    [Fact]
    public async Task ASetStartedAfterAGame_TakesItsPlace()
    {
        var carey = await Player("carey");
        var tom = await Player("tom");
        await _ctx.Friendships.InsertOneAsync(Friendship.Create(carey, tom));
        await _games.StartNewGameAsync(carey, Guid.NewGuid(), TableSize.NineFoot);
        // Stored times are to the millisecond: started in the same one, the two would tie.
        await Task.Delay(20);

        var set = await _sets.StartAsync(carey, new StartSessionRequest
        {
            Discipline = GameDiscipline.NineBall,
            Table = new TableSpec { Size = TableSize.NineFoot },
            Opponent = OpponentKind.Friend,
            FriendId = tom,
            MyTarget = 5,
        });
        set.Success.Should().BeTrue(set.ErrorMessage);

        var score = await _service.ScoreAsync(carey);
        score.Game.Should().BeNull();
        score.Set!.Names.Values.Should().BeEquivalentTo(["carey", "tom"]);
    }

    [Fact]
    public async Task EveryonePlaying_IsNamedOnTheStream_WhateverTheirSweatSwitch()
    {
        var carey = await Player("carey", sweatable: false);
        var tom = await Player("tom", sweatable: false);
        await _ctx.Friendships.InsertOneAsync(Friendship.Create(carey, tom));
        var set = await _sets.StartAsync(carey, new StartSessionRequest
        {
            Discipline = GameDiscipline.NineBall,
            Table = new TableSpec { Size = TableSize.NineFoot },
            Opponent = OpponentKind.Friend,
            FriendId = tom,
            MyTarget = 5,
        });
        set.Success.Should().BeTrue(set.ErrorMessage);

        (await _service.ScoreAsync(carey)).Set!.Names.Should().BeEquivalentTo(new Dictionary<Guid, string>
        {
            [carey] = "carey",
            [tom] = "tom",
        }, "everyone playing is named, as on the rail");
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
