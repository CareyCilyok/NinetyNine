using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Model.Tests;

/// <summary>Sessions: who may play, and how racks add up to a result.</summary>
public class PlaySessionTests
{
    private static Seat Player(int? target = null) =>
        new() { Players = [new SeatPlayer { PlayerId = Guid.NewGuid() }], Target = target };

    private static PlaySession Session(GameDiscipline game, params Seat[] seats) => new()
    {
        Seats = [.. seats],
        Options = RuleSet.For(game).DefaultOptions,
        Parts = [new SessionPart { Discipline = game }],
    };

    private static Rack PlayRack(PlaySession session, List<Rack> racks, params TableEvent[] events)
    {
        var part = session.Parts[0];
        var score = SessionScorer.Score(session, part, racks);
        var rack = new Rack { SessionId = session.SessionId, RackNumber = score.NextRackNumber };
        var setup = SessionScorer.SetupFor(session, part, rack.RackNumber, racks);
        foreach (var e in events) RackEngine.Record(rack, setup, e).Problem.Should().BeNull();
        racks.Add(rack);
        return rack;
    }

    private static SessionScore ScoreOf(PlaySession session, List<Rack> racks) =>
        SessionScorer.Score(session, session.Parts[0], racks);

    [Fact]
    public void ARace_IsWonAtEachSidesOwnTarget()
    {
        var session = Session(GameDiscipline.NineBall, Player(3), Player(2));
        var racks = new List<Rack>();

        PlayRack(session, racks, BreakShot(BreakOutcome.Legal, 9)).WinningSeat.Should().Be(0);
        PlayRack(session, racks, BreakShot(BreakOutcome.Legal, 9)).WinningSeat.Should().Be(1, "the break alternates");
        PlayRack(session, racks, BreakShot(BreakOutcome.Legal, 9));
        ScoreOf(session, racks).WinningSeat.Should().BeNull("2-1 is not enough for seat 0");

        PlayRack(session, racks, BreakShot(BreakOutcome.Legal, 9));
        var score = ScoreOf(session, racks);
        score.Scores.Should().Equal(2, 2);
        score.WinningSeat.Should().Be(1);
    }

    [Fact]
    public void TheBreak_AlternatesOrFollowsTheWinner()
    {
        var alternate = Session(GameDiscipline.NineBall, Player(), Player());
        var racks = new List<Rack>();
        PlayRack(alternate, racks, BreakShot(BreakOutcome.Legal, 9));
        ScoreOf(alternate, racks).NextBreakingSeat.Should().Be(1);

        alternate.Options = alternate.Options with { WinnerBreaks = true };
        ScoreOf(alternate, racks).NextBreakingSeat.Should().Be(0);
    }

    [Fact]
    public void TheGhost_NeverBreaks()
    {
        var session = Session(GameDiscipline.NineBall, Player(7), new Seat { IsGhost = true, Target = 7 });
        session.Validate().Should().BeNull();

        var racks = new List<Rack>();
        PlayRack(session, racks, BreakShot(), Missed());
        PlayRack(session, racks, BreakShot(), RanOut());

        var score = ScoreOf(session, racks);
        score.Scores.Should().Equal(1, 1);
        score.NextBreakingSeat.Should().Be(0);
    }

    [Fact]
    public void AmericanRotation_CarriesPointsFromRackToRack()
    {
        var session = Session(GameDiscipline.AmericanRotation, Player(25), Player(25));
        var racks = new List<Rack>();

        PlayRack(session, racks, BreakShot(), RanOut());        // 20 to seat 0
        ScoreOf(session, racks).Scores.Should().Equal(20, 0);

        var second = PlayRack(session, racks, BreakShot(), Missed(), Pocketed(1, 2, 3, 4, 5));
        second.EndReason.Should().Be(RackEndReason.TargetReached);
        second.Turns.Sum(t => t.BallsPocketed.Count).Should().BeLessThan(15, "it stopped at the winning point");
        ScoreOf(session, racks).WinningSeat.Should().Be(0);
    }

    [Fact]
    public void AStartingScore_Counts()
    {
        var session = Session(GameDiscipline.TenBall, Player(3), Player(3) with { StartingScore = 2 });
        var racks = new List<Rack>();
        PlayRack(session, racks, BreakShot(), RanOut());        // seat 1 runs out after a dry break
        ScoreOf(session, racks).WinningSeat.Should().Be(1);
    }

    [Fact]
    public void ConcedingStraightPool_LosesTheGame_WhateverTheScore()
    {
        var session = Session(GameDiscipline.StraightPool, Player(100), Player(100));
        var racks = new List<Rack>();
        PlayRack(session, racks, BreakCount(0), PocketedCount(50), Conceded(1));
        ScoreOf(session, racks).WinningSeat.Should().Be(0);
    }

    [Fact]
    public void EveryTableSize_IsAllowed_ForEveryGame()
    {
        foreach (var rules in RuleSet.Supported)
            foreach (var size in Enum.GetValues<TableSize>())
            {
                var session = Session(rules.Discipline, Player(), Player());
                session.Table = new TableSpec { Size = size };
                session.Validate().Should().BeNull($"{rules.Discipline} on {size} must be playable");
            }
    }

    [Fact]
    public void Validate_FindsWhatIsWrong()
    {
        var one = Player();
        var guest = new Seat { Players = [new SeatPlayer { GuestName = "Sam" }] };
        var ghost = new Seat { IsGhost = true };

        Session(GameDiscipline.NineBall, one, guest).Validate().Should().BeNull();
        Session(GameDiscipline.NineBall, one).Validate().Should().BeNull("practice needs no opponent");

        Session(GameDiscipline.NineBall, guest, guest).Validate()!.Code.Should().Be("BadPlayer");
        Session(GameDiscipline.NineBall, one, one).Validate()!.Code.Should().Be("BadPlayer");
        Session(GameDiscipline.NineBall, ghost).Validate()!.Code.Should().Be("BadSeats");
        Session(GameDiscipline.OnePocket, one, ghost).Validate()!.Code.Should().Be("NoGhost");
        Session(GameDiscipline.NineBall, Player(0), one).Validate()!.Code.Should().Be("BadTarget");
        Session(GameDiscipline.NineBall, Player(3) with { StartingScore = 3 }, one)
            .Validate()!.Code.Should().Be("BadTarget");

        var snooker = Session(GameDiscipline.NineBall, one);
        snooker.Parts = [new SessionPart { Discipline = GameDiscipline.Snooker }];
        snooker.Validate()!.Code.Should().Be("GameNotSupported");
    }
}
