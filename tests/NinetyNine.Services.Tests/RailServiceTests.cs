using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>The Rail: who may say what, and letting in somebody who is nobody's friend (owner, 2027-01-01).</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class RailServiceTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly GameService _games;
    private readonly FriendService _friends;
    private readonly SweatService _sweat;
    private readonly RailService _rail;

    public RailServiceTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        var games = new GameRepository(_ctx, NullLogger<GameRepository>.Instance);
        var matches = new MatchRepository(_ctx, NullLogger<MatchRepository>.Instance);
        _games = new GameService(games, NullLogger<GameService>.Instance, matches);
        var notifications = new NotificationService(
            new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), players,
            new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
            NullLogger<NotificationService>.Instance);
        _friends = new FriendService(
            new FriendshipRepository(_ctx, NullLogger<FriendshipRepository>.Instance),
            new FriendRequestRepository(_ctx, NullLogger<FriendRequestRepository>.Instance),
            players,
            new PlayerBlockRepository(_ctx, NullLogger<PlayerBlockRepository>.Instance),
            notifications,
            NullLogger<FriendService>.Instance);
        var railRepo = new RailRepository(_ctx);
        _sweat = new SweatService(games, matches, players,
            new PlaySessionRepository(_ctx, NullLogger<PlaySessionRepository>.Instance),
            new RackRepository(_ctx, NullLogger<RackRepository>.Instance), _friends, railRepo);
        _rail = new RailService(railRepo, _sweat, players, _friends, notifications);
    }

    private async Task<Guid> Player(string name, params Guid[] friendsWith)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}-{Guid.NewGuid():N}@example.local" };
        await _ctx.Players.InsertOneAsync(player);
        foreach (var friend in friendsWith)
            await _ctx.Friendships.InsertOneAsync(Friendship.Create(player.PlayerId, friend));
        return player.PlayerId;
    }

    private async Task<RailRef> Table(Guid playerId) =>
        new((await _games.StartNewGameAsync(playerId, Guid.NewGuid(), TableSize.NineFoot)).GameId, false);

    [Fact]
    public async Task The_rail_types_and_the_players_answer_by_voice()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var stranger = await Player("stranger");
        var table = await Table(george);

        (await _rail.SayAsync(friend, table, "  nice out  ")).Value!.Body.Should().Be("nice out");
        (await _rail.SayAsync(george, table, "thanks")).ErrorCode.Should().Be(RailService.PlayersTalk);
        (await _rail.SayAsync(stranger, table, "hi")).ErrorCode.Should().Be(RailService.NotOnTheRail);
        (await _rail.SayAsync(friend, table, "   ")).ErrorCode.Should().Be(RailService.Empty);

        var seen = (await _rail.GetAsync(george, table)).Value!;
        seen.IsPlayer.Should().BeTrue();
        seen.CanSay.Should().BeFalse();
        seen.Messages.Should().ContainSingle().Which.AuthorName.Should().Be("friend");
        (await _rail.GetAsync(stranger, table)).ErrorCode.Should().Be(RailService.NotOnTheRail);
    }

    [Fact]
    public async Task Twenty_messages_an_hour()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var table = await Table(george);

        for (var i = 0; i < IRailService.MaxPerHour; i++)
            (await _rail.SayAsync(friend, table, $"#{i}")).Success.Should().BeTrue();
        (await _rail.SayAsync(friend, table, "one more")).ErrorCode.Should().Be(RailService.TooMany);
    }

    [Fact]
    public async Task Deleting_messages_does_not_give_more_of_the_twenty()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var table = await Table(george);

        for (var i = 0; i < IRailService.MaxPerHour; i++)
        {
            var said = (await _rail.SayAsync(friend, table, $"#{i}")).Value!;
            (await _rail.DeleteAsync(friend, table, said.MessageId)).Success.Should().BeTrue();
        }
        (await _rail.SayAsync(friend, table, "one more")).ErrorCode.Should().Be(RailService.TooMany);
        (await _rail.GetAsync(george, table)).Value!.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Only_somebody_who_may_ask_is_offered_the_button()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var stranger = await Player("stranger");
        var blocked = await Player("blocked");
        var table = await Table(george);
        await _friends.BlockPlayerAsync(george, blocked);

        (await _rail.CanAskAsync(stranger, table)).Should().BeTrue();
        (await _rail.CanAskAsync(friend, table)).Should().BeFalse("already on the rail");
        (await _rail.CanAskAsync(george, table)).Should().BeFalse("playing");
        (await _rail.CanAskAsync(blocked, table)).Should().BeFalse("blocked");
    }

    [Fact]
    public async Task The_author_or_a_player_can_delete_a_message_and_nobody_else()
    {
        var george = await Player("george");
        var jeri = await Player("jeri", george);
        var eli = await Player("eli", george);
        var table = await Table(george);
        var first = (await _rail.SayAsync(jeri, table, "one")).Value!;
        var second = (await _rail.SayAsync(jeri, table, "two")).Value!;

        (await _rail.DeleteAsync(eli, table, first.MessageId)).ErrorCode.Should().Be(RailService.NotYours);
        (await _rail.DeleteAsync(jeri, table, first.MessageId)).Success.Should().BeTrue();
        (await _rail.DeleteAsync(george, table, second.MessageId)).Success.Should().BeTrue();
        (await _rail.GetAsync(eli, table)).Value!.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Two_people_who_have_blocked_each_other_do_not_see_each_others_messages()
    {
        var george = await Player("george");
        var jeri = await Player("jeri", george);
        var eli = await Player("eli", george);
        var table = await Table(george);
        await _rail.SayAsync(jeri, table, "from jeri");
        await _rail.SayAsync(eli, table, "from eli");

        await _friends.BlockPlayerAsync(jeri, eli);

        (await _rail.GetAsync(eli, table)).Value!.Messages.Select(m => m.Message.Body).Should().Equal("from eli");
        (await _rail.GetAsync(jeri, table)).Value!.Messages.Select(m => m.Message.Body).Should().Equal("from jeri");
        (await _rail.GetAsync(george, table)).Value!.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task Somebody_who_is_nobodys_friend_asks_and_any_player_lets_them_in_for_this_game_only()
    {
        var george = await Player("george");
        var stranger = await Player("stranger");
        var table = await Table(george);

        (await _rail.AskAsync(stranger, table)).Success.Should().BeTrue();
        (await _rail.AskAsync(stranger, table)).ErrorCode.Should().Be(RailService.AlreadyAsked);
        (await _rail.HasAskedAsync(stranger, table)).Should().BeTrue();
        (await _ctx.Notifications.Find(n => n.PlayerId == george && n.Type == RailService.JoinRequestType).ToListAsync())
            .Should().ContainSingle().Which.LinkUrl.Should().Be(RailService.RequestsUrl);

        var ask = (await _rail.WaitingAsync(george)).Should().ContainSingle().Subject;
        ask.RequesterName.Should().Be("stranger");
        (await _rail.AnswerAsync(stranger, ask.Pass.PassId, true)).ErrorCode.Should().Be(RailService.NotYours);
        (await _rail.AnswerAsync(george, ask.Pass.PassId, true)).Success.Should().BeTrue();

        (await _sweat.GetAsync(stranger, table.Id)).Success.Should().BeTrue("let in, they may sweat it");
        (await _rail.SayAsync(stranger, table, "thanks for having me")).Success.Should().BeTrue();
        (await _rail.GetAsync(george, table)).Value!.Guests.Should().ContainSingle().Which.Name.Should().Be("stranger");
        (await _rail.WaitingAsync(george)).Should().BeEmpty();

        var tomorrow = await Table(george);
        (await _sweat.GetAsync(stranger, tomorrow.Id)).Success.Should().BeFalse("for this game only");
    }

    [Fact]
    public async Task A_player_can_remove_somebody_let_in_but_not_a_friend()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var stranger = await Player("stranger");
        var table = await Table(george);
        await _rail.AskAsync(stranger, table);
        await _rail.AnswerAsync(george, (await _rail.WaitingAsync(george))[0].Pass.PassId, true);

        (await _rail.RemoveAsync(friend, table, stranger)).ErrorCode.Should().Be(RailService.NotYours);
        (await _rail.RemoveAsync(george, table, friend)).ErrorCode.Should().Be(RailService.NotYours);
        (await _rail.RemoveAsync(george, table, stranger)).Success.Should().BeTrue();

        (await _sweat.GetAsync(stranger, table.Id)).Success.Should().BeFalse();
        (await _rail.AskAsync(stranger, table)).ErrorCode.Should().Be(RailService.AlreadyAsked, "removed is final for the game");
    }

    [Fact]
    public async Task Friends_and_players_do_not_ask_and_a_no_is_final()
    {
        var george = await Player("george");
        var friend = await Player("friend", george);
        var stranger = await Player("stranger");
        var table = await Table(george);

        (await _rail.AskAsync(friend, table)).ErrorCode.Should().Be(RailService.AlreadyOnTheRail);
        (await _rail.AskAsync(george, table)).ErrorCode.Should().Be(RailService.AlreadyOnTheRail);
        (await _rail.AskAsync(stranger, new RailRef(Guid.NewGuid(), false))).ErrorCode.Should().Be(RailService.NotOnTheTable);

        await _rail.AskAsync(stranger, table);
        var pass = (await _rail.WaitingAsync(george))[0].Pass;
        (await _rail.AnswerAsync(george, pass.PassId, false)).Success.Should().BeTrue();
        (await _rail.AnswerAsync(george, pass.PassId, true)).ErrorCode.Should().Be(RailService.Answered);
        (await _sweat.GetAsync(stranger, table.Id)).Success.Should().BeFalse();
    }

    [Fact]
    public async Task Somebody_blocked_either_way_cannot_ask()
    {
        var george = await Player("george");
        var stranger = await Player("stranger");
        var table = await Table(george);
        await _friends.BlockPlayerAsync(george, stranger);

        (await _rail.AskAsync(stranger, table)).ErrorCode.Should().Be(RailService.NotOnTheTable);
        (await _ctx.Notifications.Find(n => n.PlayerId == george && n.Type == RailService.JoinRequestType).ToListAsync())
            .Should().BeEmpty();
    }
}
