using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>
/// The table-side entry path added with the December 2026 scoring screen:
/// frames recorded with their ball set, edited after the fact, and games
/// abandoned or resumed.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class GameServiceEntryTests(MongoFixture fixture)
{
    private (IGameService Service, IGameRepository Repo) CreateService()
    {
        var repo = new GameRepository(fixture.CreateDbContext(), NullLogger<GameRepository>.Instance);
        return (new GameService(repo, NullLogger<GameService>.Instance), repo);
    }

    private static readonly int[] AllNine = [1, 2, 3, 4, 5, 6, 7, 8, 9];

    [Fact]
    public async Task RecordFrame_Entry_PersistsBallSetAndScratch()
    {
        var (svc, repo) = CreateService();
        var game = await svc.StartNewGameAsync(Guid.NewGuid(), Guid.NewGuid(), TableSize.NineFoot);

        await svc.RecordFrameAsync(game.GameId, 1, new FrameEntry(false, [5, 2], BreakScratch: true));

        var stored = (await repo.GetByIdAsync(game.GameId))!.Frames[0];
        stored.BallsPocketed.Should().Equal(2, 5);
        stored.BreakScratch.Should().BeTrue();
        stored.BreakBonus.Should().Be(0);
        stored.BallCount.Should().Be(2);
    }

    [Fact]
    public async Task RecordFrame_NineFrames_CompletesTheGame()
    {
        var (svc, _) = CreateService();
        var game = await svc.StartNewGameAsync(Guid.NewGuid(), Guid.NewGuid(), TableSize.NineFoot);

        for (int n = 1; n <= 9; n++)
            game = await svc.RecordFrameAsync(game.GameId, n, new FrameEntry(true, AllNine));

        game.IsCompleted.Should().BeTrue();
        game.TotalScore.Should().Be(99);
        game.IsPerfectGame.Should().BeTrue();
    }

    [Fact]
    public async Task EditFrame_ByOwner_RewritesAndPersists()
    {
        var (svc, repo) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);
        await svc.RecordFrameAsync(game.GameId, 1, new FrameEntry(false, [1]));
        await svc.RecordFrameAsync(game.GameId, 2, new FrameEntry(false, [1, 2]));

        var result = await svc.EditFrameAsync(game.GameId, 1, new FrameEntry(true, [1, 2, 3]), me);

        result.Success.Should().BeTrue();
        var stored = (await repo.GetByIdAsync(game.GameId))!;
        stored.Frames[0].FrameScore.Should().Be(4);
        stored.Frames[1].RunningTotal.Should().Be(6);
        stored.CurrentFrameNumber.Should().Be(3);
    }

    [Fact]
    public async Task EditFrame_CompletedGame_IsAllowed()
    {
        var (svc, _) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);
        for (int n = 1; n <= 9; n++)
            game = await svc.RecordFrameAsync(game.GameId, n, new FrameEntry(false, [1]));

        var result = await svc.EditFrameAsync(game.GameId, 9, new FrameEntry(false, [1, 9]), me);

        result.Success.Should().BeTrue();
        result.Value!.IsCompleted.Should().BeTrue();
        result.Value.TotalScore.Should().Be(11);
    }

    [Fact]
    public async Task EditFrame_ByAnotherPlayer_IsRefused()
    {
        var (svc, _) = CreateService();
        var game = await svc.StartNewGameAsync(Guid.NewGuid(), Guid.NewGuid(), TableSize.NineFoot);
        await svc.RecordFrameAsync(game.GameId, 1, new FrameEntry(false, [1]));

        var result = await svc.EditFrameAsync(game.GameId, 1, new FrameEntry(true, AllNine), Guid.NewGuid());

        result.ErrorCode.Should().Be("NotAuthorized");
    }

    [Fact]
    public async Task EditFrame_UnfinishedFrame_IsRefused()
    {
        var (svc, _) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);

        var result = await svc.EditFrameAsync(game.GameId, 1, FrameEntry.Empty, me);

        result.ErrorCode.Should().Be("FrameNotCompleted");
    }

    [Fact]
    public async Task EditFrame_ImpossibleEntry_IsRefused()
    {
        var (svc, _) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);
        await svc.RecordFrameAsync(game.GameId, 1, new FrameEntry(false, [1]));

        var result = await svc.EditFrameAsync(game.GameId, 1, new FrameEntry(true, []), me);

        result.ErrorCode.Should().Be("InvalidEntry");
    }

    [Fact]
    public async Task Abandon_OwnUnfinishedGame_DeletesIt()
    {
        var (svc, repo) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);

        (await svc.AbandonGameAsync(game.GameId, me)).Success.Should().BeTrue();
        (await repo.GetByIdAsync(game.GameId)).Should().BeNull();
    }

    [Fact]
    public async Task Abandon_SomeoneElsesGame_IsRefused()
    {
        var (svc, repo) = CreateService();
        var game = await svc.StartNewGameAsync(Guid.NewGuid(), Guid.NewGuid(), TableSize.NineFoot);

        (await svc.AbandonGameAsync(game.GameId, Guid.NewGuid())).ErrorCode.Should().Be("NotAuthorized");
        (await repo.GetByIdAsync(game.GameId)).Should().NotBeNull();
    }

    [Fact]
    public async Task Abandon_CompletedGame_IsRefused()
    {
        var (svc, _) = CreateService();
        var me = Guid.NewGuid();
        var game = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);
        for (int n = 1; n <= 9; n++)
            await svc.RecordFrameAsync(game.GameId, n, new FrameEntry(false, [1]));

        (await svc.AbandonGameAsync(game.GameId, me)).ErrorCode.Should().Be("GameCompleted");
    }

    [Fact]
    public async Task InProgressAndMostRecent_ReflectThePlayersGames()
    {
        var (svc, _) = CreateService();
        var me = Guid.NewGuid();
        var done = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.NineFoot);
        for (int n = 1; n <= 9; n++)
            await svc.RecordFrameAsync(done.GameId, n, new FrameEntry(false, [1]));
        var open = await svc.StartNewGameAsync(me, Guid.NewGuid(), TableSize.SevenFoot, isEfrenVariant: true);

        (await svc.GetInProgressGamesAsync(me)).Select(g => g.GameId).Should().Equal(open.GameId);
        (await svc.GetMostRecentGameAsync(me))!.GameId.Should().Be(open.GameId);
        (await svc.GetMostRecentGameAsync(Guid.NewGuid())).Should().BeNull();
    }
}
