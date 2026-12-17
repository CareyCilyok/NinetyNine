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

    private async Task<DrillView> FinishPart(DrillView part) =>
        await Shoot(part, new string('x', part.State.ShotsLeft));

    [Fact]
    public async Task AnExam_RunsItsPartsInOrder_OnOneTable_AndAddsThemUp()
    {
        var part = (await _service.StartExamAsync(_me, "fundamentals", new TableSpec { Size = TableSize.EightFoot })).Value!;
        var run = part.Session.Exam!.RunId;
        var order = new List<string>();
        while (true)
        {
            order.Add(part.Drill.Id);
            part.Session.Table.Size.Should().Be(TableSize.EightFoot);
            await FinishPart(part);
            var next = await _service.NextExamPartAsync(_me, run);
            if (next.Value is null)
            {
                next.ErrorCode.Should().Be("ExamOver");
                break;
            }
            part = next.Value;
        }

        order.Should().Equal(ExamCatalog.Find("fundamentals")!.Parts.Select(p => p.Id));
        var exam = (await _service.GetExamAsync(_me, run)).Value!;
        exam.IsComplete.Should().BeTrue();
        exam.Total.Should().Be(100);

        // Each part is a result for its own drill too.
        (await _service.GetProgressAsync(_me)).Should().HaveCount(8)
            .And.OnlyContain(p => p.Size == TableSize.EightFoot && p.Results.Count == 1);
        (await _service.ListExamsAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    [Fact]
    public async Task AnExam_CanBeLeftAndPickedUp_AndAPartStoppedShortIsShotAgain()
    {
        var first = (await _service.StartExamAsync(_me, "fundamentals", new TableSpec())).Value!;
        var run = first.Session.Exam!.RunId;
        first = await Shoot(first, "x.x");

        var back = (await _service.NextExamPartAsync(_me, run)).Value!;
        back.Session.DrillSessionId.Should().Be(first.Session.DrillSessionId, "it is the part in hand");
        back.State.ShotsTaken.Should().Be(3);

        await _service.FinishAsync(_me, first.Session.DrillSessionId);
        (await _service.GetExamAsync(_me, run)).Value!.Done.Should().Be(0);
        var again = (await _service.NextExamPartAsync(_me, run)).Value!;
        again.Drill.Id.Should().Be("cut-ladder");
        again.State.ShotsTaken.Should().Be(0);

        // A ladder that is already worth ten may stop early.
        again = await Shoot(again, "xxxxxxxx");
        await _service.FinishAsync(_me, again.Session.DrillSessionId);
        var exam = (await _service.GetExamAsync(_me, run)).Value!;
        exam.Total.Should().Be(10);
        exam.Next!.Drill.Id.Should().Be("stop-ladder");
        exam.Parts.Should().HaveCount(8);
    }

    [Fact]
    public async Task NobodyElse_CanSeeOrTouchAnExam()
    {
        var part = (await _service.StartExamAsync(_me, "fundamentals", new TableSpec())).Value!;
        var run = part.Session.Exam!.RunId;
        var stranger = Guid.NewGuid();
        (await _service.GetExamAsync(stranger, run)).ErrorCode.Should().Be("ExamNotFound");
        (await _service.NextExamPartAsync(stranger, run)).ErrorCode.Should().Be("ExamNotFound");
        (await _service.DeleteExamAsync(stranger, run)).ErrorCode.Should().Be("ExamNotFound");
        (await _service.StartExamAsync(_me, "nope", new TableSpec())).ErrorCode.Should().Be("ExamNotFound");

        var other = await Shoot(await Start(), "x");
        (await _service.DeleteExamAsync(_me, run)).Success.Should().BeTrue();
        (await _service.ListExamsAsync(_me)).Should().BeEmpty();
        (await _service.GetAsync(_me, other.Session.DrillSessionId)).Success.Should().BeTrue("it was not part of the exam");
    }

    [Fact]
    public async Task AGrid_TakesACellAtATime_AndAPaperExamOnlyItsTotal()
    {
        var view = await Start("draw-grid");
        var id = view.Session.DrillSessionId;
        foreach (var bad in new int?[] { null, -1, 4 })
            (await _service.RecordAsync(_me, id, view.Session.Version, true, points: bad)).ErrorCode.Should().Be("BadPoints");
        for (var i = 0; i < 16; i++)
            view = (await _service.RecordAsync(_me, id, view.Session.Version, false, points: i % 4)).Value!;
        view.Session.Status.Should().Be(SessionStatus.Completed);
        view.State.Score.Should().Be(50);
        view = (await _service.UndoAsync(_me, id, view.Session.Version)).Value!;
        view.State.Made.Should().Be(21, "undo takes back the whole cell");

        (await _service.StartAsync(_me, new StartDrillRequest { DrillId = "skills-1", Table = new TableSpec() }))
            .ErrorCode.Should().Be("PaperOnly");
        foreach (var bad in new[] { -1, 55 })
            (await _service.LogPaperAsync(_me, "skills-1", new TableSpec(), bad)).ErrorCode.Should().Be("BadPoints");
        (await _service.LogPaperAsync(_me, "draw-grid", new TableSpec(), 5)).ErrorCode.Should().Be("DrillNotFound");
        (await _service.LogPaperAsync(_me, "skills-1", new TableSpec(), 31)).Success.Should().BeTrue();
        (await _service.GetProgressAsync(_me)).Single(p => p.Drill.Id == "skills-1").Results.Should().Equal(31);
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
                if (drill.Kind == DrillKind.Paper)
                    (await _service.LogPaperAsync(_me, drill.Id, new TableSpec { Size = size }, 1)).Success.Should().BeTrue();
                else
                    await Start(drill.Id, size, drill.IsOwnShot ? "Any" : null);
    }

    [Fact]
    public async Task RandomToRotation_KeepsBothNumbers_AndRefusesTooManyBalls()
    {
        var view = await Start("random-rotation");
        Task<ServiceResult<DrillView>> Rack(int? any, int? ordered) => _service.RecordAsync(
            _me, view.Session.DrillSessionId, view.Session.Version, made: false, points: any, inOrder: ordered);

        (await Rack(8, 8)).ErrorCode.Should().Be("BadPoints");
        (await Rack(-1, 3)).ErrorCode.Should().Be("BadPoints");
        (await Rack(4, null)).ErrorCode.Should().Be("BadPoints");

        view = (await Rack(4, 11)).Value!;
        view.Session.Shots[0].Made.Should().BeTrue("fifteen balls is a cleared table, whatever the caller said");
        for (var i = 0; i < 9; i++) view = (await Rack(3, 0)).Value!;
        view.Session.Status.Should().Be(SessionStatus.Completed);

        var stored = (await _service.GetAsync(_me, view.Session.DrillSessionId)).Value!;
        (stored.Session.Shots[0].Points, stored.Session.Shots[0].InOrder).Should().Be((4, 11));
        (await _service.GetProgressAsync(_me)).Single().Results.Should().Equal(26 + 27);

        var ladder = await Start("cut-ladder");
        (await _service.RecordAsync(_me, ladder.Session.DrillSessionId, 0, true, points: 5, inOrder: 5))
            .Value!.Session.Shots[0].InOrder.Should().BeNull("other drills have no second number");
    }

    [Theory]
    [InlineData("ten-ball-balls", 10)]
    [InlineData("equal-offense", 20)]
    public async Task AGameByBalls_TakesNoughtToTheMost_AndNoMore(string drill, int most)
    {
        var view = await Start(drill);
        Task<ServiceResult<DrillView>> Rack(int? balls) => _service.RecordAsync(
            _me, view.Session.DrillSessionId, view.Session.Version, made: false, points: balls);

        (await Rack(most + 1)).ErrorCode.Should().Be("BadPoints");
        (await Rack(null)).ErrorCode.Should().Be("BadPoints");
        view = (await Rack(most)).Value!;
        view.Session.Shots[0].Made.Should().BeTrue();
        for (var i = 0; i < 9; i++) view = (await Rack(5)).Value!;
        view.Session.Status.Should().Be(SessionStatus.Completed);
        (await _service.GetProgressAsync(_me)).Single().Results.Should().Equal(most + 45);
    }

    [Fact]
    public async Task RunDrills_KeepTheirLengthsApart()
    {
        async Task<DrillView> Runs(int? balls, params int[] runs)
        {
            var view = (await _service.StartAsync(_me, new StartDrillRequest
            {
                DrillId = "rail-cuts",
                Table = new TableSpec { Size = TableSize.NineFoot },
                Balls = balls,
            })).Value!;
            foreach (var run in runs)
                view = (await _service.RecordAsync(_me, view.Session.DrillSessionId, view.Session.Version, false, points: run)).Value!;
            return view;
        }

        (await _service.StartAsync(_me, new StartDrillRequest
        {
            DrillId = "rail-cuts",
            Table = new TableSpec(),
            Balls = 8,
        })).ErrorCode.Should().Be("BadLength");

        var shortOne = await Runs(7, 3, 4, 0, 6);
        (await _service.RecordAsync(_me, shortOne.Session.DrillSessionId, shortOne.Session.Version, false, points: 8))
            .ErrorCode.Should().Be("BadPoints", "only seven are up");
        shortOne = (await _service.RecordAsync(_me, shortOne.Session.DrillSessionId, shortOne.Session.Version, false, points: 7)).Value!;
        shortOne.Session.Shots[^1].Made.Should().BeTrue();
        shortOne.Result.Should().Be(4);

        (await Runs(null, 12, 0, 1, 1, 1)).Drill.BallsEach.Should().Be(15);
        var progress = await _service.GetProgressAsync(_me);
        progress.Should().HaveCount(2);
        progress.Single(p => p.Drill.BallsEach == 7).Should().Match<DrillProgress>(p => p.Results[0] == 4 && p.MiddleRun == 4);
        progress.Single(p => p.Drill.BallsEach == 15).Should().Match<DrillProgress>(p => p.Results[0] == 3 && p.MiddleRun == 1);
    }
}
