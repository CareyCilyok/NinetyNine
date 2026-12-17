using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Models;
using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Services.Tests;

/// <summary>What counts as a break, and whose it was.</summary>
public class BreakFactTests
{
    private static Game Scored(bool efren, params FrameEntry[] frames)
    {
        var game = new Game { PlayerId = Guid.NewGuid(), TableSize = TableSize.NineFoot, IsEfrenVariant = efren };
        game.InitializeFrames();
        foreach (var f in frames) game.CompleteCurrentFrame(f);
        return game;
    }

    [Fact]
    public void NinetyNine_LeavesTheBallsMadeOnTheBreak_OutOfWhatFollowed()
    {
        var facts = BreakService.Of(Scored(false,
            new FrameEntry(true, [1, 2, 3, 4], BallsOnBreak: 1),           // 3 of the 8 left
            new FrameEntry(false, [1, 2, 3], BallsOnBreak: 0),             // 3 of 9
            new FrameEntry(false, [1, 2], BreakScratch: true),             // nobody said how many
            new FrameEntry(true, [1, 2]))).ToList();                       // one or more

        facts.Select(f => f.Result).Should().Equal(BreakResult.Made, BreakResult.Dry, BreakResult.Fouled, BreakResult.Made);
        facts.Select(f => f.Balls).Should().Equal(1, 0, null, null);
        facts.Select(f => f.After).Should().Equal(3 / 8.0, 3 / 9.0, null, null);
    }

    [Fact]
    public void NinetyNine_SkipsFramesScoredAsANumber()
    {
        var game = Scored(false);
        game.CompleteCurrentFrame(1, 4, null);
        BreakService.Of(game).Should().BeEmpty("a dry break and a scratch look the same there");
    }

    [Fact]
    public void AnEfrenScratch_LeavesNothingMade() =>
        BreakService.Of(Scored(true, new FrameEntry(false, [], true, 1))).Single()
            .Should().Match<BreakFact>(f => f.Game == GameDiscipline.Efren99 && f.Result == BreakResult.Fouled && f.After == 0);

    private static (PlaySession Session, Rack Rack) OneRack(GameDiscipline game, params TableEvent[] events)
    {
        var session = new PlaySession
        {
            Table = new TableSpec { Size = TableSize.SevenFoot },
            Seats =
            [
                new Seat { Players = [new SeatPlayer { GuestName = "Ann" }] },
                new Seat { Players = [new SeatPlayer { GuestName = "Bob" }] },
            ],
            Parts = [new SessionPart { Discipline = game }],
        };
        var rack = new Rack { RackNumber = 1 };
        var setup = SessionScorer.SetupFor(session, session.Parts[0], 1, []);
        foreach (var e in events) RackEngine.Record(rack, setup, e).Problem.Should().BeNull();
        return (session, rack);
    }

    [Fact]
    public void ARace_CountsOnlyYourOwnBreaks_AndWhoWon()
    {
        var (session, rack) = OneRack(GameDiscipline.NineBall, BreakShot(BreakOutcome.Legal, 2, 5), Missed(), RanOut());
        BreakService.Of(session, [rack], 0).Single()
            .Should().Match<BreakFact>(f => f.Result == BreakResult.Made && f.Balls == 2 && f.After == 0);
        BreakService.Of(session, [rack], 1).Should().BeEmpty("they never broke");
    }

    [Fact]
    public void ABreakTakenAgain_BelongsToWhoeverTookIt()
    {
        var (session, rack) = OneRack(GameDiscipline.EightBall,
            BreakShot(BreakOutcome.Illegal), Chose(TableChoice.RebreakSelf), BreakShot(BreakOutcome.Legal, 3), RanOut());

        BreakService.Of(session, [rack], 0).Single()
            .Should().Match<BreakFact>(f => f.Result == BreakResult.Fouled && f.After == null, "it did not stand");
        BreakService.Of(session, [rack], 1).Single()
            .Should().Match<BreakFact>(f => f.Result == BreakResult.Made && f.After == 1);
    }

    [Fact]
    public void ARackNotYetWon_SaysNothingAboutWinning()
    {
        var (session, rack) = OneRack(GameDiscipline.NineBall, BreakShot());
        BreakService.Of(session, [rack], 0).Single().After.Should().BeNull();
    }

    [Fact]
    public void Records_CoverTheLatestHundred_WithTheHundredBefore_PerTableSize()
    {
        BreakFact Fact(int n, BreakResult result, TableSize size = TableSize.NineFoot) =>
            new(GameDiscipline.NineBall, size, false, DateTime.UnixEpoch.AddDays(n), result,
                result == BreakResult.Made ? 2 : 0, result == BreakResult.Made ? 1 : 0);

        var old = Enumerable.Range(0, 100).Select(n => Fact(n, n < 40 ? BreakResult.Made : BreakResult.Dry));
        var recent = Enumerable.Range(100, 100).Select(n => Fact(n, n < 150 ? BreakResult.Made : n < 175 ? BreakResult.Dry : BreakResult.Fouled));
        var records = BreakRecord.From([.. recent, .. old, Fact(500, BreakResult.Made, TableSize.SevenFoot)]);

        records.Should().HaveCount(2, "sizes are never mixed");
        records[0].Should().BeEquivalentTo(new BreakRecord(
            GameDiscipline.NineBall, TableSize.NineFoot, false, 100, 50, 25, 25,
            100 / 75.0, 0.4, new BreakOutcomeRate(50, 1), new BreakOutcomeRate(50, 0)));
        records[1].MadeBefore.Should().BeNull();
    }
}

/// <summary>The same through the database.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class BreakServiceTests(MongoFixture fixture)
{
    [Fact]
    public async Task Breaks_ComeFrom99AndRaces_ButNotFromSafetyBreaks()
    {
        var ctx = fixture.CreateDbContext();
        var games = new GameRepository(ctx, NullLogger<GameRepository>.Instance);
        var sessions = new PlaySessionRepository(ctx, NullLogger<PlaySessionRepository>.Instance);
        var racks = new RackRepository(ctx, NullLogger<RackRepository>.Instance);
        var me = Guid.NewGuid();

        var game = new Game { PlayerId = me, VenueId = Guid.NewGuid(), TableSize = TableSize.NineFoot };
        game.InitializeFrames();
        game.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 3], BallsOnBreak: 2));
        await games.CreateAsync(game);

        foreach (var (discipline, shot) in new[]
                 {
                     (GameDiscipline.NineBall, BreakShot(BreakOutcome.Scratch)),
                     (GameDiscipline.OnePocket, BreakCount(0)),
                 })
        {
            var session = new PlaySession
            {
                Table = new TableSpec { Size = TableSize.NineFoot },
                Seats = [new Seat { Players = [new SeatPlayer { PlayerId = me }] }, new Seat { Players = [new SeatPlayer { GuestName = "Bob" }] }],
                Parts = [new SessionPart { Discipline = discipline }],
            };
            var rack = new Rack { SessionId = session.SessionId, RackNumber = 1 };
            RackEngine.Record(rack, SessionScorer.SetupFor(session, session.Parts[0], 1, []), shot);
            await sessions.CreateAsync(session);
            await racks.CreateAsync(rack);
        }

        var service = new BreakService(games, sessions, racks);
        var records = await service.GetBreaksAsync(me);
        records.Select(r => r.Game).Should().BeEquivalentTo([GameDiscipline.Standard99, GameDiscipline.NineBall]);
        records.Single(r => r.Game == GameDiscipline.Standard99).BallsPerBreak.Should().Be(2, "the count is stored with the frame");
        records.Single(r => r.Game == GameDiscipline.NineBall).Fouled.Should().Be(1);
        (await service.GetBreaksAsync(Guid.NewGuid())).Should().BeEmpty();
    }
}
