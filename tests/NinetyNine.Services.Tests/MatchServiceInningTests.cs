using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services;

namespace NinetyNine.Services.Tests;

/// <summary>
/// The single-call inning path for alternating-innings matches:
/// <see cref="IMatchService.RecordInningAsync"/>, <c>UndoInningAsync</c> and
/// <c>EditInningAsync</c>. The shooter is derived from the games, the caller
/// must be a player in the match, and frames keep their ball set.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class MatchServiceInningTests(MongoFixture fixture)
{
    private IMatchService CreateService()
    {
        var ctx = fixture.CreateDbContext();
        var matchRepo = new MatchRepository(ctx, NullLogger<MatchRepository>.Instance);
        var gameRepo = new GameRepository(ctx, NullLogger<GameRepository>.Instance);
        var gameSvc = new GameService(gameRepo, NullLogger<GameService>.Instance, matchRepo);
        return new MatchService(matchRepo, gameRepo, gameSvc, NullLogger<MatchService>.Instance);
    }

    private static readonly int[] AllNine = [1, 2, 3, 4, 5, 6, 7, 8, 9];

    private static async Task<MatchDetail> Start(IMatchService svc, bool secondIsEfren, params Guid[] ids)
    {
        var setups = ids.Select((id, i) => new ConcurrentMatchPlayerSetup(id, i == 1 && secondIsEfren)).ToList();
        var created = await svc.CreateConcurrentMatchAsync(
            ids[0], setups, Guid.NewGuid(), TableSize.NineFoot, BreakMethod.Lagged);
        return (await svc.GetMatchDetailAsync(created.Value!.MatchId))!;
    }

    /// <summary>The card and frame the match is waiting on.</summary>
    private static (Game Game, int Frame) Up(MatchDetail d)
    {
        var seat = MatchService.ActiveSeat(d.Match, d.Games)!.Value;
        var game = d.Games.First(g => g.PlayerId == d.Match.PlayerIds[seat]);
        return (game, game.CurrentFrameNumber);
    }

    private static async Task<MatchDetail> Record(IMatchService svc, MatchDetail d, FrameEntry entry, Guid by)
    {
        var (game, frame) = Up(d);
        var result = await svc.RecordInningAsync(d.Match.MatchId, game.GameId, frame, entry, by);
        result.Success.Should().BeTrue(result.ErrorMessage);
        return result.Value!;
    }

    [Fact]
    public async Task ActiveSeat_FollowsStrictRotation()
    {
        var svc = CreateService();
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b, c);

        var order = new List<Guid>();
        for (int i = 0; i < 7; i++)
        {
            order.Add(Up(d).Game.PlayerId);
            d = await Record(svc, d, new FrameEntry(false, [1]), a);
        }

        order.Should().Equal(a, b, c, a, b, c, a);
        d.Match.CurrentPlayerSeat.Should().Be(1, "the cached seat tracks the derived one");
    }

    [Fact]
    public async Task RecordInning_StoresTheBallSet_OnAMatchFrame()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);

        d = await Record(svc, d, new FrameEntry(true, [3, 1, 9]), a);

        var frame = d.Games.First(g => g.PlayerId == a).Frames[0];
        frame.BallsPocketed.Should().Equal(1, 3, 9);
        frame.FrameScore.Should().Be(5);
    }

    [Fact]
    public async Task RecordInning_ByANonPlayer_IsRefused()
    {
        var svc = CreateService();
        var d = await Start(svc, false, Guid.NewGuid(), Guid.NewGuid());
        var (game, frame) = Up(d);

        var result = await svc.RecordInningAsync(d.Match.MatchId, game.GameId, frame, new FrameEntry(false, [1]), Guid.NewGuid());

        result.ErrorCode.Should().Be("NotAuthorized");
    }

    [Fact]
    public async Task RecordInning_ForTheWrongCardOrFrame_IsAStaleTurn()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);
        var notUp = d.Games.First(g => g.PlayerId == b);
        var (up, frame) = Up(d);

        (await svc.RecordInningAsync(d.Match.MatchId, notUp.GameId, 1, new FrameEntry(false, [1]), a))
            .ErrorCode.Should().Be("StaleTurn", "it is not that player's turn");
        (await svc.RecordInningAsync(d.Match.MatchId, up.GameId, frame + 1, new FrameEntry(false, [1]), a))
            .ErrorCode.Should().Be("StaleTurn", "that frame is not the current one");

        // A double submit of the same inning: the second one is stale, not a second frame.
        (await svc.RecordInningAsync(d.Match.MatchId, up.GameId, frame, new FrameEntry(false, [1]), a)).Success.Should().BeTrue();
        (await svc.RecordInningAsync(d.Match.MatchId, up.GameId, frame, new FrameEntry(false, [1]), a))
            .ErrorCode.Should().Be("StaleTurn");
    }

    [Fact]
    public async Task RecordInning_BonusWithNoBall_IsRefused()
    {
        var svc = CreateService();
        var a = Guid.NewGuid();
        var d = await Start(svc, false, a, Guid.NewGuid());
        var (game, frame) = Up(d);

        (await svc.RecordInningAsync(d.Match.MatchId, game.GameId, frame, new FrameEntry(true, []), a))
            .ErrorCode.Should().Be("InvalidEntry");
    }

    [Fact]
    public async Task RecordInning_EfrenScratchWithPoints_IsRefusedOnlyForTheEfrenPlayer()
    {
        var svc = CreateService();
        var (standard, efren) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, secondIsEfren: true, standard, efren);
        var scratchWithBalls = new FrameEntry(false, [2, 5], BreakScratch: true);

        d = await Record(svc, d, scratchWithBalls, standard);   // standard: balls kept
        var (game, frame) = Up(d);
        game.PlayerId.Should().Be(efren);

        (await svc.RecordInningAsync(d.Match.MatchId, game.GameId, frame, scratchWithBalls, standard))
            .ErrorCode.Should().Be("InvalidEntry", "an Efren scratch is 0/0/0");
    }

    [Fact]
    public async Task EighteenInnings_CompleteTheMatch_AndPickTheWinner()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);

        for (int i = 0; i < 18; i++)
        {
            var shooter = Up(d).Game.PlayerId;
            d = await Record(svc, d, shooter == b ? new FrameEntry(true, AllNine) : new FrameEntry(false, [1]), a);
        }

        d.Match.Status.Should().Be(MatchStatus.Completed);
        d.Match.WinnerPlayerId.Should().Be(b);
        MatchService.ActiveSeat(d.Match, d.Games).Should().BeNull();
    }

    [Fact]
    public async Task Undo_ReopensTheLastInning_WhoeverItBelongedTo()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);
        d = await Record(svc, d, new FrameEntry(false, [1]), a);          // a, frame 1
        d = await Record(svc, d, new FrameEntry(true, [1, 2, 3]), a);     // b, frame 1

        var undo = await svc.UndoInningAsync(d.Match.MatchId, a);

        undo.Success.Should().BeTrue();
        undo.Value!.FrameNumber.Should().Be(1);
        undo.Value.Entry!.BallsPocketed.Should().Equal(1, 2, 3);
        undo.Value.Entry.BreakBonus.Should().BeTrue();
        Up(undo.Value.Detail).Game.PlayerId.Should().Be(b, "b's frame is open again, so b is up");
        undo.Value.Detail.Games.First(g => g.PlayerId == b).TotalScore.Should().Be(0);

        // Undo again goes one further back, to a.
        var again = await svc.UndoInningAsync(d.Match.MatchId, b);
        Up(again.Value!.Detail).Game.PlayerId.Should().Be(a);
        (await svc.UndoInningAsync(d.Match.MatchId, a)).ErrorCode.Should().Be("NothingToUndo");
    }

    [Fact]
    public async Task Undo_OnACompletedMatch_ReopensIt()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);
        for (int i = 0; i < 18; i++) d = await Record(svc, d, new FrameEntry(false, [1]), a);
        d.Match.Status.Should().Be(MatchStatus.Completed);

        var undo = await svc.UndoInningAsync(d.Match.MatchId, a);

        undo.Value!.Detail.Match.Status.Should().Be(MatchStatus.InProgress);
        undo.Value.Detail.Match.WinnerPlayerId.Should().BeNull();
        undo.Value.FrameNumber.Should().Be(9);
        Up(undo.Value.Detail).Game.PlayerId.Should().Be(b, "the last inning of the match was seat 1's ninth");
    }

    [Fact]
    public async Task Edit_AnyPlayersFrame_ByAnyPlayer_AndRecomputesAFinishedMatch()
    {
        var svc = CreateService();
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var d = await Start(svc, false, a, b);
        for (int i = 0; i < 18; i++)
        {
            var shooter = Up(d).Game.PlayerId;
            d = await Record(svc, d, shooter == a ? new FrameEntry(false, [1, 2]) : new FrameEntry(false, [1]), a);
        }
        d.Match.WinnerPlayerId.Should().Be(a);   // 18 against 9
        var bCard = d.Games.First(g => g.PlayerId == b);

        // a corrects b's frame 4 to a run-out with the break: b now has 9 - 1 + 11 = 19.
        var edited = await svc.EditInningAsync(d.Match.MatchId, bCard.GameId, 4, new FrameEntry(true, AllNine), a);

        edited.Success.Should().BeTrue();
        edited.Value!.Games.First(g => g.PlayerId == b).TotalScore.Should().Be(19);
        edited.Value.Match.Status.Should().Be(MatchStatus.Completed);
        edited.Value.Match.WinnerPlayerId.Should().Be(b, "the result follows the corrected totals");
    }

    [Fact]
    public async Task Edit_ByANonPlayer_OrOnAnUnfinishedFrame_IsRefused()
    {
        var svc = CreateService();
        var a = Guid.NewGuid();
        var d = await Start(svc, false, a, Guid.NewGuid());
        var card = d.Games[0];

        (await svc.EditInningAsync(d.Match.MatchId, card.GameId, 1, new FrameEntry(false, [1]), Guid.NewGuid()))
            .ErrorCode.Should().Be("NotAuthorized");
        (await svc.EditInningAsync(d.Match.MatchId, card.GameId, 1, new FrameEntry(false, [1]), a))
            .ErrorCode.Should().Be("FrameNotCompleted");
        (await svc.UndoInningAsync(d.Match.MatchId, Guid.NewGuid())).ErrorCode.Should().Be("NotAuthorized");
    }
}
