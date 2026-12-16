using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>Who may sweat whose game, and what the rail gets to see.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class SweatServiceTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly GameRepository _games;
    private readonly MatchRepository _matches;
    private readonly GameService _gameService;
    private readonly MatchService _matchService;
    private readonly SweatService _service;

    public SweatServiceTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        _games = new GameRepository(_ctx, NullLogger<GameRepository>.Instance);
        _matches = new MatchRepository(_ctx, NullLogger<MatchRepository>.Instance);
        _gameService = new GameService(_games, NullLogger<GameService>.Instance, _matches);
        _matchService = new MatchService(_matches, _games, _gameService, NullLogger<MatchService>.Instance);
        var friends = new FriendService(
            new FriendshipRepository(_ctx, NullLogger<FriendshipRepository>.Instance),
            new FriendRequestRepository(_ctx, NullLogger<FriendRequestRepository>.Instance),
            players,
            new PlayerBlockRepository(_ctx, NullLogger<PlayerBlockRepository>.Instance),
            new NotificationService(
                new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), players,
                new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
                NullLogger<NotificationService>.Instance),
            NullLogger<FriendService>.Instance);
        _service = new SweatService(_games, _matches, players, friends);
    }

    private async Task<Guid> Player(string name, params Guid[] friendsWith)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}@example.local" };
        await _ctx.Players.InsertOneAsync(player);
        foreach (var friend in friendsWith)
            await _ctx.Friendships.InsertOneAsync(Friendship.Create(player.PlayerId, friend));
        return player.PlayerId;
    }

    private Task<Game> Play(Guid playerId) =>
        _gameService.StartNewGameAsync(playerId, Guid.NewGuid(), TableSize.NineFoot);

    private async Task Finish(Game game, int frames, params int[] balls)
    {
        for (var i = 1; i <= frames; i++)
            await _gameService.RecordFrameAsync(game.GameId, i, new FrameEntry(false, [.. balls], false));
    }

    [Fact]
    public async Task OnlyFriends_CanSweatAGame()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var stranger = await Player("stranger");
        var game = await Play(george);

        (await _service.OnTheTableAsync(friend)).Should().ContainSingle().Which.ShooterId.Should().Be(george);
        (await _service.GetAsync(friend, game.GameId)).Success.Should().BeTrue();

        (await _service.OnTheTableAsync(stranger)).Should().BeEmpty();
        (await _service.GetAsync(stranger, game.GameId)).ErrorCode.Should().Be("NotOnTheTable");
        (await _service.GetAsync(friend, Guid.NewGuid())).ErrorCode.Should().Be("NotOnTheTable");
    }

    [Fact]
    public async Task APlayerCanStopIt_InTheMiddleOfAGame()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var game = await Play(george);

        await _service.SetFriendsCanSweatAsync(george, false);
        (await _service.OnTheTableAsync(friend)).Should().BeEmpty();
        (await _service.GetAsync(friend, game.GameId)).ErrorCode.Should().Be("NotOnTheTable");

        await _service.SetFriendsCanSweatAsync(george, true);
        (await _service.GetAsync(friend, game.GameId)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task AGameWalkedAwayFrom_IsNotOnTheTable()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var game = await Play(george);
        game.WhenPlayed = DateTime.UtcNow.AddDays(-2);
        await _games.UpdateAsync(game);

        (await _service.OnTheTableAsync(friend)).Should().BeEmpty();

        // Picked up again: a frame finished just now puts it back.
        await Finish(game, 1, 1, 2);
        (await _service.OnTheTableAsync(friend)).Should().ContainSingle();
    }

    [Fact]
    public async Task AMatch_IsOneTable_AndOnePlayerSayingNo_TakesItOff()
    {
        var george = await Player("george");
        var tom = await Player("tom");
        var friend = await Player("friend", george, tom);
        var match = (await _matchService.CreateConcurrentMatchAsync(
            george, [new(george, false), new(tom, false)], Guid.NewGuid(), TableSize.NineFoot, BreakMethod.Lagged)).Value!;

        var view = (await _service.OnTheTableAsync(friend)).Should().ContainSingle(
            "both players are friends, but it is one match").Subject;
        view.Id.Should().Be(match.MatchId);
        view.Cards.Select(c => c.Name).Should().Equal("george", "tom");
        view.ShooterId.Should().Be(george);

        await _matchService.RecordInningAsync(
            match.MatchId, match.GameIds[0], 1, new FrameEntry(false, [1, 2, 3], false), george);
        (await _service.GetAsync(friend, match.GameIds[0])).Value!.ShooterId.Should().Be(tom);

        (await _service.OnTheTableAsync(george)).Should().BeEmpty("players are not on their own rail");

        await _service.SetFriendsCanSweatAsync(tom, false);
        (await _service.OnTheTableAsync(friend)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnAbandonedMatch_IsGone()
    {
        var george = await Player("george");
        var tom = await Player("tom");
        var friend = await Player("friend", george);
        var match = (await _matchService.CreateConcurrentMatchAsync(
            george, [new(george, false), new(tom, false)], Guid.NewGuid(), TableSize.NineFoot, BreakMethod.Lagged)).Value!;

        await _matchService.AbandonMatchAsync(match.MatchId, george);

        (await _service.OnTheTableAsync(friend)).Should().BeEmpty();
        (await _service.GetAsync(friend, match.GameIds[0])).ErrorCode.Should().Be("NotOnTheTable");
    }

    [Fact]
    public async Task Pace_IsOnlyShown_WhenItIsNearTheirBest()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        await Finish(await Play(george), 9, 1, 2, 3, 4, 5);             // best: 45

        var bad = await Play(george);
        await Finish(bad, 3, 1);
        (await _service.GetAsync(friend, bad.GameId)).Value!.Pace.Should().BeNull("nobody needs a 9 projected");

        var good = await Play(george);
        await Finish(good, 2, 1, 2, 3, 4, 5, 6);
        (await _service.GetAsync(friend, good.GameId)).Value!.Pace.Should().BeNull("two frames say nothing yet");
        await _gameService.RecordFrameAsync(good.GameId, 3, new FrameEntry(false, [1, 2, 3, 4, 5, 6], false));

        var view = (await _service.GetAsync(friend, good.GameId)).Value!;
        view.BestBefore.Should().Be(45);
        view.Pace.Should().Be(54);
    }

    [Fact]
    public async Task AFinishedGame_CanStillBeSeenByTheRail()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var game = await Play(george);
        await Finish(game, 9, 1);

        (await _service.OnTheTableAsync(friend)).Should().BeEmpty();
        (await _service.GetAsync(friend, game.GameId)).Value!.IsOver.Should().BeTrue();
    }
}
