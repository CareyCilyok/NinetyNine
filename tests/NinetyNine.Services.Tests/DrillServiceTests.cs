using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class DrillServiceTests(MongoFixture fixture)
{
    private readonly DrillService _service = new(new DrillSessionRepository(
        fixture.CreateDbContext(), NullLogger<DrillSessionRepository>.Instance));
    private readonly Guid _me = Guid.NewGuid();

    private async Task<DrillView> Start(string drill = "stop-ladder", TableSize size = TableSize.NineFoot,
        string? name = null, int? shots = null)
    {
        var result = await _service.StartAsync(_me, new StartDrillRequest
        {
            DrillId = drill,
            Table = new TableSpec { Size = size },
            ShotName = name,
            Shots = shots,
        });
        result.Success.Should().BeTrue(result.ErrorMessage);
        return result.Value!;
    }

    private async Task<DrillView> Shoot(DrillView view, string shots)
    {
        foreach (var c in shots)
        {
            var result = await _service.RecordAsync(_me, view.Session.DrillSessionId, view.Session.Version, c == 'x',
                c == 'p' ? DrillMiss.Position : c == '.' ? DrillMiss.Pot : null);
            result.Success.Should().BeTrue(result.ErrorMessage);
            view = result.Value!;
        }
        return view;
    }

    [Fact]
    public async Task ADrill_EndsAfterItsLastShot_AndUndoReopensIt()
    {
        var view = await Shoot(await Start(), "xxx.xpx.xx");
        view.Session.Status.Should().Be(SessionStatus.Completed);
        var stored = (await _service.GetAsync(_me, view.Session.DrillSessionId)).Value!;
        stored.Session.Shots.Should().HaveCount(10);
        stored.Session.Shots[5].Miss.Should().Be(DrillMiss.Position);

        var back = (await _service.UndoAsync(_me, view.Session.DrillSessionId, view.Session.Version)).Value!;
        back.Session.Status.Should().Be(SessionStatus.InProgress);
        back.State.ShotsLeft.Should().Be(1);
        (await _service.ListInProgressAsync(_me)).Should().ContainSingle();
    }

    [Fact]
    public async Task NobodyElse_CanSeeOrTouchADrill()
    {
        var view = await Shoot(await Start(), "x");
        var id = view.Session.DrillSessionId;
        var stranger = Guid.NewGuid();

        (await _service.GetAsync(stranger, id)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.RecordAsync(stranger, id, view.Session.Version, true)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.UndoAsync(stranger, id, view.Session.Version)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.FinishAsync(stranger, id)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.DeleteAsync(stranger, id)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.ListInProgressAsync(stranger)).Should().BeEmpty();
        (await _service.GetProgressAsync(stranger)).Should().BeEmpty();
        (await _service.GetAsync(_me, id)).Value!.State.ShotsTaken.Should().Be(1);
    }

    [Fact]
    public async Task ABouncedTap_CountsOnce()
    {
        var view = await Start();
        var id = view.Session.DrillSessionId;
        var taps = await Task.WhenAll(
            _service.RecordAsync(_me, id, view.Session.Version, true),
            _service.RecordAsync(_me, id, view.Session.Version, true));
        taps.Count(t => t.Success).Should().Be(1);
        taps.Single(t => !t.Success).ErrorCode.Should().Be("SessionMovedOn");
        (await _service.GetAsync(_me, id)).Value!.State.ShotsTaken.Should().Be(1);
    }

    [Fact]
    public async Task Progress_NeverMixesSizesOrShots_AndWaitsForAnAverage()
    {
        for (var i = 0; i < 4; i++) await Shoot(await Start(), "xxxxxxxxxx");
        await Shoot(await Start(size: TableSize.SevenFoot), "..........");
        await Shoot(await Start("own-shot", name: "Long rail bank", shots: 4), "xx..");
        await Shoot(await Start("own-shot", name: "long rail BANK", shots: 2), "xx");
        await Shoot(await Start("own-shot", name: "Spot shot", shots: 2), "..");

        var progress = await _service.GetProgressAsync(_me);
        progress.Should().HaveCount(4);

        var nine = progress.Single(p => p.Size == TableSize.NineFoot && p.ShotName is null);
        nine.Results.Should().Equal(10, 10, 10, 10);
        nine.Average.Should().BeNull("four results are not enough");

        await Shoot(await Start(), "..........");
        nine = (await _service.GetProgressAsync(_me)).Single(p => p.Size == TableSize.NineFoot && p.ShotName is null);
        nine.Average.Should().Be((1 + 40) / 5.0);
        nine.Best.Should().Be(10);
        nine.Steps.Sum(s => s.Tries).Should().Be(50);

        progress.Single(p => p.ShotName == "long rail BANK").Results.Should().Equal(100, 50);
    }

    [Fact]
    public async Task TheRunoutLadder_CarriesOn_WhereItStopped_OnThatSizeOfTable()
    {
        async Task<DrillView> Ladder(TableSize size, int? level = null)
        {
            var result = await _service.StartAsync(_me, new StartDrillRequest
            {
                DrillId = "runout-ladder",
                Table = new TableSpec { Size = size },
                StartLevel = level,
            });
            result.Success.Should().BeTrue(result.ErrorMessage);
            return result.Value!;
        }

        (await Ladder(TableSize.NineFoot)).State.Score.Should().Be(1, "a new player starts at the bottom");
        var view = await Shoot(await Ladder(TableSize.NineFoot, level: 5), "x.xx");
        view.State.Score.Should().Be(6);
        (await _service.FinishAsync(_me, view.Session.DrillSessionId)).Success.Should().BeTrue();

        (await Ladder(TableSize.NineFoot)).State.Score.Should().Be(6);
        (await Ladder(TableSize.SevenFoot)).State.Score.Should().Be(1, "another size is another ladder");

        var progress = (await _service.GetProgressAsync(_me)).Single();
        progress.Results.Should().Equal([6.0], "stopping is how a ladder ends, so it counts");
        progress.Steps[4].Tries.Should().Be(3);
    }

    [Fact]
    public async Task TheRunoutLadder_ChecksTheLevelAndTheBallsLeft()
    {
        foreach (var level in new[] { 0, 15 })
            (await _service.StartAsync(_me, new StartDrillRequest
            {
                DrillId = "runout-ladder",
                Table = new TableSpec(),
                StartLevel = level,
            })).ErrorCode.Should().Be("BadLevel");

        var view = await Start("runout-ladder");
        var id = view.Session.DrillSessionId;
        foreach (var left in new[] { 0, 4 })
            (await _service.RecordAsync(_me, id, view.Session.Version, false, ballsLeft: left))
                .ErrorCode.Should().Be("BadBallsLeft", "level 1 has three balls");
        view = (await _service.RecordAsync(_me, id, view.Session.Version, false, ballsLeft: 3)).Value!;
        view = (await _service.RecordAsync(_me, id, view.Session.Version, true, ballsLeft: 2)).Value!;
        (await _service.GetAsync(_me, id)).Value!.Session.Shots.Select(s => s.BallsLeft).Should().Equal(3, null);
    }

    [Fact]
    public async Task StoppingHalfWay_KeepsTheShots_ButNotTheScore()
    {
        var view = await Shoot(await Start(), "xx.");
        (await _service.FinishAsync(_me, view.Session.DrillSessionId)).Success.Should().BeTrue();
        var partial = (await _service.GetProgressAsync(_me)).Single();
        partial.Results.Should().BeEmpty();
        partial.Best.Should().BeNull();
        partial.Steps.Sum(s => s.Tries).Should().Be(3);

        var settled = await Shoot(await Start(), "xxxxxxxx");
        await _service.FinishAsync(_me, settled.Session.DrillSessionId);
        (await _service.GetProgressAsync(_me)).Single().Results.Should().Equal([10.0], "ten was already certain");

        var empty = await Start();
        await _service.FinishAsync(_me, empty.Session.DrillSessionId);
        (await _service.GetAsync(_me, empty.Session.DrillSessionId)).ErrorCode.Should().Be("DrillNotFound");
    }

    [Theory]
    [InlineData("nope", null, null, "DrillNotFound")]
    [InlineData("own-shot", "  ", 10, "BadShotName")]
    [InlineData("own-shot", "Bank", 0, "BadShotCount")]
    [InlineData("own-shot", "Bank", 101, "BadShotCount")]
    public async Task Start_RefusesNonsense(string drill, string? name, int? shots, string code) =>
        (await _service.StartAsync(_me, new StartDrillRequest
        {
            DrillId = drill,
            Table = new TableSpec(),
            ShotName = name,
            Shots = shots,
        })).ErrorCode.Should().Be(code);

    [Fact]
    public async Task EveryTableSize_IsAllowed_ForEveryDrill()
    {
        foreach (var drill in DrillCatalog.All)
            foreach (var size in TableSizes.All)
                await Start(drill.Id, size, drill.IsOwnShot ? "Any" : null);
    }
}
