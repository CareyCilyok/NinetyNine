using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Services.Tests;

/// <summary>Matches and ghost races through the service and a real database.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class PlaySessionServiceTests
{
    private readonly PlaySessionService _service;
    private readonly RackRepository _racks;
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _friend = Guid.NewGuid();

    public PlaySessionServiceTests(MongoFixture fixture)
    {
        var ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var friendships = new FriendshipRepository(ctx, NullLogger<FriendshipRepository>.Instance);
        var friends = new FriendService(
            friendships,
            new FriendRequestRepository(ctx, NullLogger<FriendRequestRepository>.Instance),
            players,
            new PlayerBlockRepository(ctx, NullLogger<PlayerBlockRepository>.Instance),
            new NotificationService(
                new NotificationRepository(ctx, NullLogger<NotificationRepository>.Instance), players,
                new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
                NullLogger<NotificationService>.Instance),
            NullLogger<FriendService>.Instance);
        ctx.Friendships.InsertOne(Friendship.Create(_me, _friend, _me, default));

        _racks = new RackRepository(ctx, NullLogger<RackRepository>.Instance);
        _service = new PlaySessionService(
            new PlaySessionRepository(ctx, NullLogger<PlaySessionRepository>.Instance),
            _racks, friends, NullLogger<PlaySessionService>.Instance);
    }

    private static StartSessionRequest Ghost(int? target = null, TableSize size = TableSize.NineFoot) => new()
    {
        Discipline = GameDiscipline.NineBall,
        Table = new TableSpec { Size = size },
        Opponent = OpponentKind.Ghost,
        MyTarget = target,
    };

    private StartSessionRequest Friend(int target) => Ghost(target) with
    {
        Opponent = OpponentKind.Friend,
        FriendId = _friend,
    };

    private async Task<SessionView> Start(StartSessionRequest request)
    {
        var result = await _service.StartAsync(_me, request);
        result.Success.Should().BeTrue(result.ErrorMessage);
        return result.Value!;
    }

    private async Task<SessionView> Record(SessionView view, params TableEvent[] events)
    {
        foreach (var e in events)
        {
            var result = await _service.RecordAsync(
                _me, view.Session.SessionId, view.ActiveRack!.RackId, view.ActiveRack.Version, e);
            result.Success.Should().BeTrue(result.ErrorMessage);
            view = result.Value!;
        }
        return view;
    }

    private async Task<SessionView> Undo(SessionView view)
    {
        var rack = view.ActiveRack ?? view.Racks[^1];
        var result = await _service.UndoAsync(_me, view.Session.SessionId, rack.RackId, rack.Version);
        result.Success.Should().BeTrue(result.ErrorMessage);
        return result.Value!;
    }

    [Fact]
    public async Task AGhostRace_RacksTheNextOne_AndEndsAtTheTarget()
    {
        var view = await Start(Ghost(target: 2));
        view.ActiveRack!.RackNumber.Should().Be(1);

        view = await Record(view, BreakShot(), RanOut());
        view.ActiveRack!.RackNumber.Should().Be(2);
        view.State!.Phase.Should().Be(RackPhase.Break);
        view.Score.Scores.Should().Equal(1, 0);

        view = await Record(view, BreakShot(), Missed(), BreakShot(), RanOut());
        view.Session.Status.Should().Be(SessionStatus.Completed);
        view.Session.WinningSeat.Should().Be(0);
        view.ActiveRack.Should().BeNull();
        view.Score.Scores.Should().Equal(2, 1);
    }

    [Fact]
    public async Task Undo_ReopensAFinishedSession_ThenTheRackBefore()
    {
        var view = await Record(await Start(Ghost(target: 2)), BreakShot(), RanOut(), BreakShot(), RanOut());
        view.Session.Status.Should().Be(SessionStatus.Completed);

        view = await Undo(view);
        view.Session.Status.Should().Be(SessionStatus.InProgress);
        view.Session.WinningSeat.Should().BeNull();
        view.ActiveRack!.RackNumber.Should().Be(2);

        view = await Undo(await Undo(view)); // the second break, then the first run-out
        view.ActiveRack!.RackNumber.Should().Be(1);
        view.Racks.Should().ContainSingle("the empty second rack is gone");
        view.Score.Scores.Should().Equal(0, 0);

        // Play goes on as if nothing had happened.
        view = await Record(view, RanOut(), BreakShot(), RanOut());
        view.Session.WinningSeat.Should().Be(0);
    }

    [Fact]
    public async Task ADoubleTap_RecordsOnce()
    {
        var view = await Record(await Start(Ghost()), BreakShot());
        var (session, rack) = (view.Session.SessionId, view.ActiveRack!);

        var first = await _service.RecordAsync(_me, session, rack.RackId, rack.Version, RanOut());
        var second = await _service.RecordAsync(_me, session, rack.RackId, rack.Version, RanOut());

        first.Success.Should().BeTrue();
        second.ErrorCode.Should().Be("SessionMovedOn");
        (await _service.GetAsync(_me, session)).Value!.Score.Scores.Should().Equal(1, 0);
    }

    [Fact]
    public async Task TwoTapsAtTheSameMoment_RecordOnce()
    {
        var view = await Record(await Start(Ghost()), BreakShot());
        var rack = view.ActiveRack!;

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            _service.RecordAsync(_me, view.Session.SessionId, rack.RackId, rack.Version, RanOut())));

        results.Count(r => r.Success).Should().Be(1);
        var after = (await _service.GetAsync(_me, view.Session.SessionId)).Value!;
        after.Score.Scores.Should().Equal(1, 0);
        after.Racks.Should().HaveCount(2);
    }

    [Fact]
    public async Task AnEventTheRulesRefuse_ChangesNothing()
    {
        var view = await Start(Ghost());
        var result = await _service.RecordAsync(
            _me, view.Session.SessionId, view.ActiveRack!.RackId, view.ActiveRack.Version, RanOut());

        result.ErrorCode.Should().Be("OutOfOrder");
        (await _racks.GetByIdAsync(view.ActiveRack.RackId))!.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task OnlySomeoneWithASeat_CanSeeOrScoreIt()
    {
        var view = await Start(Friend(3));
        var id = view.Session.SessionId;
        var stranger = Guid.NewGuid();

        (await _service.GetAsync(_friend, id)).Success.Should().BeTrue();
        (await _service.GetAsync(stranger, id)).ErrorCode.Should().Be("SessionNotFound");
        (await _service.RecordAsync(stranger, id, view.ActiveRack!.RackId, 0, BreakShot()))
            .ErrorCode.Should().Be("SessionNotFound");
        (await _service.UndoAsync(stranger, id, view.ActiveRack.RackId, 0)).ErrorCode.Should().Be("SessionNotFound");
        (await _service.AbandonAsync(stranger, id)).ErrorCode.Should().Be("SessionNotFound");
        (await _service.FinishAsync(stranger, id)).ErrorCode.Should().Be("SessionNotFound");
    }

    [Fact]
    public async Task AnOpponent_IsAFriendOrANamedGuest()
    {
        (await _service.StartAsync(_me, Friend(3) with { FriendId = Guid.NewGuid() }))
            .ErrorCode.Should().Be("NotAFriend");
        (await _service.StartAsync(_me, Ghost() with { Opponent = OpponentKind.Guest, GuestName = "  " }))
            .ErrorCode.Should().Be("BadPlayer");
        (await _service.StartAsync(_me, Ghost() with { Opponent = OpponentKind.Guest, GuestName = "Sam" }))
            .Success.Should().BeTrue();
    }

    [Theory]
    [InlineData(GameDiscipline.OnePocket, 9, 7, true)]
    [InlineData(GameDiscipline.OnePocket, 10, 7, true)]
    [InlineData(GameDiscipline.OnePocket, 9, 9, false)]
    [InlineData(GameDiscipline.OnePocket, 16, 2, false)]
    [InlineData(GameDiscipline.NineBallBanks, 6, 4, true)]
    [InlineData(GameDiscipline.NineBallBanks, 6, 5, false)]
    [InlineData(GameDiscipline.BankPool, null, null, true)]
    public async Task ABallHandicap_IsKept_AndCannotRunTheTableOut(GameDiscipline game, int? mine, int? theirs, bool allowed)
    {
        var result = await _service.StartAsync(_me, Friend(3) with
        {
            Discipline = game,
            MyRackTarget = mine,
            OpponentRackTarget = theirs,
            Options = new SessionOptions { OwedBallsCancel = true, OwedBallsLose = 5 },
        });

        if (!allowed)
        {
            result.ErrorCode.Should().Be("HandicapTooHigh");
            return;
        }

        var stored = (await _service.GetAsync(_me, result.Value!.Session.SessionId)).Value!.Session;
        stored.Seats.Select(s => s.RackTarget).Should().Equal(mine, theirs);
        stored.Options.OwedBallsCancel.Should().BeTrue();
        stored.Options.OwedBallsLose.Should().Be(5);
    }

    [Fact]
    public async Task AnAheadSet_WithWeight_RunsToTheLead_AndUndoReopensIt()
    {
        var view = await Start(Friend(2) with
        {
            Format = SessionFormat.Ahead,
            OpponentHandicap = new SeatHandicap
            {
                GamesOnTheWire = 1,
                HasTheBreaks = true,
                Spot = new SpotBalls { Balls = [6, 7, 8] },
            },
            HandicapNote = "  Ball in hand once a rack \u202E ",
        });
        view.Session.HandicapNote.Should().Be("Ball in hand once a rack");
        view.Score.Scores.Should().Equal(0, 1);

        view = await Record(view, Conceded(1));                      // 1-1
        view.ActiveRack!.BreakingSeat.Should().Be(1, "they were given the breaks");
        view = await Record(view, Conceded(1));                      // 2-1: one ahead
        view.Session.Status.Should().Be(SessionStatus.InProgress);
        view = await Record(view, BreakShot(BreakOutcome.Legal, 6)); // the spot: 2-2
        view.Racks.Single(r => r.RackNumber == 3).EndReason.Should().Be(RackEndReason.SpotBall);
        view = await Record(view, Conceded(1));
        view = await Record(view, Conceded(1));                      // 4-2: two ahead

        view.Session.WinningSeat.Should().Be(0);
        view.Score.Scores.Should().Equal(4, 2);
        (await Undo(view)).Session.Status.Should().Be(SessionStatus.InProgress);
    }

    [Fact]
    public async Task TheHandicapNote_CanBeChangedByEitherPlayer_WhilePlaying()
    {
        var view = await Start(Friend(1));
        var id = view.Session.SessionId;

        (await _service.SetNoteAsync(_friend, id, "Last-pocket 8")).Success.Should().BeTrue();
        (await _service.SetNoteAsync(Guid.NewGuid(), id, "mine now")).ErrorCode.Should().Be("SessionNotFound");
        (await _service.SetNoteAsync(_me, id, new string('x', PlaySessionService.MaxNote + 1)))
            .ErrorCode.Should().Be("NoteTooLong");
        view = (await _service.GetAsync(_me, id)).Value!;
        view.Session.HandicapNote.Should().Be("Last-pocket 8");

        (await _service.SetNoteAsync(_me, id, "  ")).Value!.Session.HandicapNote.Should().BeNull();
        await Record(view, BreakShot(BreakOutcome.Legal, 9));
        (await _service.SetNoteAsync(_me, id, "after the fact")).ErrorCode.Should().Be("SessionMovedOn");
    }

    [Fact]
    public async Task AmericanRotation_CountsAsItGoes_AndItsRacksAreAveraged_NotWon()
    {
        var view = await Start(Friend(50) with { Discipline = GameDiscipline.AmericanRotation });

        view = await Record(view, BreakShot(BreakOutcome.Legal, 11), Pocketed(1, 2), Missed());
        view.Score.Scores.Should().Equal([0, 0], "no rack is finished");
        view.Totals.Should().Equal(4, 0);

        view = await Record(view, RanOut());                          // 4-16
        view.ActiveRack!.RackNumber.Should().Be(2);
        view.ActiveRack.BreakingSeat.Should().Be(1, "the break alternates");
        view.Totals.Should().Equal(4, 16);

        view = await Record(view, BreakShot(), Missed(), RanOut());   // 24-16
        view = await Record(view, BreakShot(), RanOut());             // 44-16: break and run
        view = await Record(view, BreakShot(), Missed(), RanOut());   // 50 comes up mid-rack
        view.Session.WinningSeat.Should().Be(0);
        view.Totals.Should().Equal(50, 16);

        (await _service.GetRecordsAsync(_me)).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new RackRecord(GameDiscipline.AmericanRotation, TableSize.NineFoot, false, 3, 0, 1, (4 + 20 + 20) / 3.0),
            "the last rack stopped at the winning point, so it is left out");
        (await _service.GetRecordsAsync(_friend)).Single().PointsPerRack.Should().BeApproximately(16 / 3.0, 0.001);
    }

    [Fact]
    public async Task Rotation_WinsRacksAtSixtyOne_AndStartsTheNextFromNothing()
    {
        var view = await Start(Friend(2) with { Discipline = GameDiscipline.Rotation });
        view = await Record(view, BreakShot(BreakOutcome.Legal, 15), Pocketed(14, 13, 12), Pocketed(7));
        view.Totals.Should().Equal(1, 0);
        view.Racks[0].SeatScores.Should().Equal(61, 0);
        view.ActiveRack!.RackNumber.Should().Be(2);
        view.ActiveRack.BreakingSeat.Should().Be(1, "the break alternates");
        view.State!.Scores.Should().Equal(0, 0);

        view = await Record(view, BreakShot(), RanOut());
        view.Racks[1].SeatScores.Should().Equal(66, 0);
        view.Session.WinningSeat.Should().Be(0);
    }

    [Theory]
    [InlineData(61, 50, true)]
    [InlineData(72, 50, true)]      // one short each is settled by the last ball
    [InlineData(73, 50, false)]
    [InlineData(121, 1, false)]
    public async Task Rotation_TakesATargetEach_AsLongAsSomebodyMustGetThere(int mine, int theirs, bool allowed)
    {
        var result = await _service.StartAsync(_me, Friend(2) with
        {
            Discipline = GameDiscipline.Rotation,
            MyRackTarget = mine,
            OpponentRackTarget = theirs,
        });
        result.Success.Should().Be(allowed);
        if (!allowed) result.ErrorCode.Should().Be("HandicapTooHigh");
    }

    private StartSessionRequest StraightPool(int target) => Friend(target) with { Discipline = GameDiscipline.StraightPool };

    [Fact]
    public async Task StraightPool_EndsAtTheTarget_AndItsRunsAreKept()
    {
        var view = await Start(StraightPool(20));
        view = await Record(view, BreakCount(0), PocketedCount(6), Fouled(), PocketedCount(14), PocketedCount(2));
        view.Runs[0].Should().Be(new SeatRuns(16, 16, 16, 2));
        view.Runs[1].Should().Be(new SeatRuns(6, 0, 6, 1));
        view.Totals.Should().Equal(16, 5);

        view = await Record(view, Missed(), Missed(), PocketedCount(4));
        view.Session.WinningSeat.Should().Be(0);
        view.Racks.Should().ContainSingle("the whole game is one rack");

        var mine = (await _service.GetRunRecordsAsync(_me)).Should().ContainSingle().Subject;
        (mine.Size, mine.Alone, mine.Games, mine.HighRun).Should().Be((TableSize.NineFoot, false, 1, 16));
        mine.BallsPerInning.Should().BeApproximately(20 / 3.0, 0.001);
        (await _service.GetRunRecordsAsync(_friend)).Single().HighRun.Should().Be(6);
        (await _service.GetRecordsAsync(_me)).Should().BeEmpty("it has no racks to win");
    }

    [Fact]
    public async Task StraightPool_StoppedPartWay_KeepsItsScore_AndCanBeTakenBack()
    {
        var view = await Record(await Start(StraightPool(100)), BreakCount(0), PocketedCount(9));
        var id = view.Session.SessionId;
        (await _service.FinishAsync(_friend, id)).Success.Should().BeTrue();

        view = (await _service.GetAsync(_me, id)).Value!;
        view.Session.Status.Should().Be(SessionStatus.Completed);
        view.Session.WinningSeat.Should().BeNull();
        view.Totals.Should().Equal(0, 9);
        (await _service.AbandonAsync(_me, id)).ErrorCode.Should().Be("SessionFinished");

        view = await Undo(view);
        view.Session.Status.Should().Be(SessionStatus.InProgress);
        view.Totals.Should().Equal(0, 9);
        view.Runs[1].Now.Should().Be(9, "the run goes on");
    }

    [Fact]
    public async Task StraightPoolPractice_HasNoEnd_AndIsNeverMixedWithGames()
    {
        var practice = StraightPool(1) with { Opponent = OpponentKind.None, FriendId = null, MyTarget = null };
        var view = await Record(await Start(practice), BreakCount(3), PocketedCount(11), PocketedCount(14), Missed(), PocketedCount(2), Missed());
        view.Session.Status.Should().Be(SessionStatus.InProgress);
        (await _service.GetRunRecordsAsync(_me)).Should().BeEmpty("it is not finished");
        (await _service.FinishAsync(_me, view.Session.SessionId)).Success.Should().BeTrue();

        await Record(await Start(practice with { Table = new TableSpec { Size = TableSize.SevenFoot } }), BreakCount(0));
        var other = await Record(await Start(StraightPool(2)), BreakCount(2));
        other.Session.WinningSeat.Should().Be(0);

        var records = await _service.GetRunRecordsAsync(_me);
        records.Select(r => (r.Size, r.Alone, r.HighRun, r.BallsPerInning)).Should().Equal(
            (TableSize.NineFoot, false, 2, 2.0), (TableSize.NineFoot, true, 28, 15.0));

        // Nothing was shot, so there is nothing to keep.
        var empty = await Start(practice);
        (await _service.FinishAsync(_me, empty.Session.SessionId)).Success.Should().BeTrue();
        (await _service.GetAsync(_me, empty.Session.SessionId)).ErrorCode.Should().Be("SessionNotFound");
    }

    [Fact]
    public async Task Finish_KeepsFinishedRacks_AndAnUnplayedSessionIsDeleted()
    {
        var played = await Record(await Start(Ghost()), BreakShot(), RanOut(), BreakShot());
        (await _service.FinishAsync(_me, played.Session.SessionId)).Success.Should().BeTrue();

        var after = (await _service.GetAsync(_me, played.Session.SessionId)).Value!;
        after.Session.Status.Should().Be(SessionStatus.Completed);
        after.Session.WinningSeat.Should().BeNull();
        after.Racks.Should().ContainSingle();
        (await _service.AbandonAsync(_me, played.Session.SessionId)).ErrorCode.Should().Be("SessionFinished");

        var unplayed = await Start(Ghost());
        (await _service.FinishAsync(_me, unplayed.Session.SessionId)).Success.Should().BeTrue();
        (await _service.GetAsync(_me, unplayed.Session.SessionId)).ErrorCode.Should().Be("SessionNotFound");
    }

    [Fact]
    public async Task UndoingAFinishedRace_DoesNotMakeItDeletable()
    {
        var view = await Record(await Start(Friend(1)), BreakShot(BreakOutcome.Legal, 1), RanOut());
        view.Session.Status.Should().Be(SessionStatus.Completed);
        var id = view.Session.SessionId;

        // The loser reopens it, then tries to make it disappear.
        var rack = view.Racks[^1];
        (await _service.UndoAsync(_friend, id, rack.RackId, rack.Version)).Success.Should().BeTrue();
        (await _service.AbandonAsync(_friend, id)).ErrorCode.Should().Be("SessionFinished");

        (await _service.FinishAsync(_friend, id)).Success.Should().BeTrue("it can still be closed");
        (await _service.GetAsync(_me, id)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Records_NeverMixTableSizes_OrTheGhostWithPeople()
    {
        await Record(await Start(Ghost(size: TableSize.NineFoot)), BreakShot(), RanOut(), BreakShot(), Missed());
        await Record(await Start(Ghost(size: TableSize.SevenFoot)), BreakShot(), RanOut());
        await Record(await Start(Friend(5)), BreakShot(), Missed(), Missed(), RanOut());

        var records = await _service.GetRecordsAsync(_me);

        records.Should().BeEquivalentTo(
        [
            new RackRecord(GameDiscipline.NineBall, TableSize.NineFoot, true, 2, 1, 1),
            new RackRecord(GameDiscipline.NineBall, TableSize.SevenFoot, true, 1, 1, 1),
            // Against the friend: a dry break, then a loss in the third inning.
            new RackRecord(GameDiscipline.NineBall, TableSize.NineFoot, false, 1, 0, 0),
        ]);
        (await _service.GetRecordsAsync(_friend)).Should().ContainSingle().Which.Won.Should().Be(1);
    }
}
