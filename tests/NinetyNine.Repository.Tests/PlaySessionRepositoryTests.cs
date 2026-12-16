using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Repository.Tests;

/// <summary>Sessions and engine-scored racks against a real MongoDB.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class PlaySessionRepositoryTests(MongoFixture fixture)
{
    private readonly INinetyNineDbContext _context = fixture.CreateDbContext();

    private PlaySessionRepository Sessions => new(_context, NullLogger<PlaySessionRepository>.Instance);
    private RackRepository Racks => new(_context, NullLogger<RackRepository>.Instance);

    private static PlaySession NewSession(Guid player, DateTime? startedAt = null) => new()
    {
        StartedAt = startedAt ?? DateTime.UtcNow,
        Table = new TableSpec { Size = TableSize.ProEight, Pockets = PocketClass.Tight },
        Options = new SessionOptions { WinnerBreaks = true, OwedBallsLose = 5 },
        Seats =
        [
            new Seat { Players = [new SeatPlayer { PlayerId = player }], Target = 3, RackTarget = 9 },
            new Seat { Players = [new SeatPlayer { GuestName = "Sam" }], Target = 2, RackTarget = 7 },
        ],
        Parts = [new SessionPart { Discipline = GameDiscipline.OnePocket, FirstBreakingSeat = 1 }],
    };

    [Fact]
    public async Task Session_RoundTrips()
    {
        var session = NewSession(Guid.NewGuid());
        await Sessions.CreateAsync(session);

        var back = (await Sessions.GetByIdAsync(session.SessionId))!;

        back.Validate().Should().BeNull();
        back.Table.Should().Be(session.Table);
        back.Options.Should().Be(session.Options);
        back.Parts.Should().Equal(session.Parts);
        back.Seats.Should().BeEquivalentTo(session.Seats);
        back.PlayerIds.Should().Equal(session.PlayerIds);
    }

    [Fact]
    public async Task Sessions_AreFoundByAnyoneWithASeat_NewestFirst()
    {
        var me = Guid.NewGuid();
        var older = NewSession(me, DateTime.UtcNow.AddDays(-1));
        older.Status = SessionStatus.Completed;
        var newer = NewSession(me);
        await Sessions.CreateAsync(older);
        await Sessions.CreateAsync(newer);
        await Sessions.CreateAsync(NewSession(Guid.NewGuid()));

        (await Sessions.GetForPlayerAsync(me)).Select(s => s.SessionId)
            .Should().Equal(newer.SessionId, older.SessionId);
        (await Sessions.GetInProgressForPlayerAsync(me)).Select(s => s.SessionId)
            .Should().Equal(newer.SessionId);
    }

    [Fact]
    public async Task Session_Update_FromAStaleCopy_IsRefused()
    {
        var session = NewSession(Guid.NewGuid());
        await Sessions.CreateAsync(session);
        var first = (await Sessions.GetByIdAsync(session.SessionId))!;
        var second = (await Sessions.GetByIdAsync(session.SessionId))!;

        first.Status = SessionStatus.Completed;
        (await Sessions.TryUpdateAsync(first)).Should().BeTrue();
        second.Status = SessionStatus.Abandoned;
        (await Sessions.TryUpdateAsync(second)).Should().BeFalse();

        (await Sessions.GetByIdAsync(session.SessionId))!.Status.Should().Be(SessionStatus.Completed);
    }

    [Fact]
    public async Task ARack_ScoredAfterAReload_IsTheSameAsOneScoredInOneGo()
    {
        var session = NewSession(Guid.NewGuid());
        var setup = SessionScorer.SetupFor(session, session.Parts[0], 1, []);
        var rack = new Rack { SessionId = session.SessionId, RackNumber = 1 };
        await Racks.CreateAsync(rack);

        TableEvent[] events =
        [
            BreakCount(0), Fouled(FoulKind.Scratch), PocketedCount(2, opponent: 1), Missed(),
            PocketedCount(3), Safe(), RanOut(),
        ];
        foreach (var e in events)
        {
            // Every tap goes through the database, as it will on a phone.
            var stored = (await Racks.GetByIdAsync(rack.RackId))!;
            RackEngine.Record(stored, setup, e).Problem.Should().BeNull();
            (await Racks.TryUpdateAsync(stored)).Should().BeTrue();
        }

        var back = (await Racks.GetByIdAsync(rack.RackId))!;
        var expected = RackEngine.Replay(setup, events).State;
        back.SeatScores.Should().Equal(expected.Scores);
        back.WinningSeat.Should().Be(expected.WinningSeat);
        back.EndReason.Should().Be(RackEndReason.TargetReached);
        back.Events.Select(e => e.Kind).Should().Equal(events.Select(e => e.Kind));
        back.Version.Should().Be(events.Length);
        back.ValidateRack().Should().BeTrue();
    }

    [Fact]
    public async Task TheSameRackNumber_CannotBeStartedTwice()
    {
        await NinetyNineIndexes.EnsureAsync(_context);
        var sessionId = Guid.NewGuid();
        await Racks.CreateAsync(new Rack { SessionId = sessionId, RackNumber = 1 });

        var again = () => Racks.CreateAsync(new Rack { SessionId = sessionId, RackNumber = 1 });

        (await again.Should().ThrowAsync<MongoWriteException>())
            .Which.WriteError.Category.Should().Be(ServerErrorCategory.DuplicateKey);
    }
}
