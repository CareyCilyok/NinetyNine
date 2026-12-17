using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Web.Services;
using static NinetyNine.Model.TableEvent;
using SessionOptions = NinetyNine.Model.SessionOptions;

namespace NinetyNine.Web.Tests;

/// <summary>What the screens say about owed balls, under each way of playing them.</summary>
public class RaceTextTests
{
    private static SessionView View(SessionOptions options, params TableEvent[] events)
    {
        var session = new PlaySession
        {
            Options = options,
            Seats =
            [
                new Seat { Players = [new SeatPlayer { GuestName = "Ann" }], RackTarget = 9 },
                new Seat { Players = [new SeatPlayer { GuestName = "Bob" }], RackTarget = 7 },
            ],
            Parts = [new SessionPart { Discipline = GameDiscipline.OnePocket }],
        };
        var rack = new Rack { RackNumber = 1 };
        var setup = SessionScorer.SetupFor(session, session.Parts[0], 1, []);
        foreach (var e in events) RackEngine.Record(rack, setup, e).Problem.Should().BeNull();
        return new SessionView(session, [rack], SessionScorer.Score(session, session.Parts[0], [rack]), rack,
            RackEngine.Replay(setup, rack.Events).State);
    }

    private static readonly TableEvent[] BothFoul = [BreakCount(0, BreakOutcome.Scratch), Fouled()];

    [Theory]
    [InlineData(false, null, "Owed balls: no limit")]
    [InlineData(true, null, "Owed balls: cancel when both owe")]
    [InlineData(false, 5, "Owed balls: owing 5 loses")]
    [InlineData(true, 5, "Owed balls: cancel, and owing 5 loses")]
    public void TheRule_IsAlwaysNamed(bool cancel, int? limit, string expected) =>
        RaceText.OwedRule(new SessionOptions { OwedBallsCancel = cancel, OwedBallsLose = limit }).Should().Be(expected);

    [Fact]
    public void NoLimit_ShowsWhatEachSideOwes()
    {
        var view = View(new SessionOptions(), BothFoul);
        RaceText.Owes(view, 0).Should().Be("owes 1");
        RaceText.Owes(view, 1).Should().Be("owes 1");
        RaceText.Cancelled(view.State).Should().BeNull();
    }

    [Fact]
    public void Cancelling_SaysWhatHappened_AndNobodyOwes()
    {
        var view = View(new SessionOptions { OwedBallsCancel = true }, BothFoul);
        RaceText.Owes(view, 0).Should().BeNull();
        RaceText.Owes(view, 1).Should().BeNull();
        RaceText.Cancelled(view.State).Should().Be("Both owed, so 1 ball each is cancelled");
    }

    [Fact]
    public void FiveLoses_ShowsHowCloseEachSideIs() =>
        RaceText.Owes(View(new SessionOptions { OwedBallsLose = 5 }, BothFoul), 0).Should().Be("owes 1 of 5");

    private static readonly Dictionary<Guid, string> Nobody = [];

    private static SessionView Ahead(int annScore, int bobScore, int annNeeds = 5, int bobNeeds = 5,
        SessionStatus status = SessionStatus.InProgress, int? winner = null)
    {
        var session = new PlaySession
        {
            Format = SessionFormat.Ahead,
            Status = status,
            WinningSeat = winner,
            Seats =
            [
                new Seat { Players = [new SeatPlayer { GuestName = "Ann" }], Target = annNeeds },
                new Seat { Players = [new SeatPlayer { GuestName = "Bob" }], Target = bobNeeds },
            ],
            Parts = [new SessionPart { Discipline = GameDiscipline.NineBall }],
        };
        return new SessionView(session, [], new SessionScore([annScore, bobScore], winner, 1, 0), null, null);
    }

    [Fact]
    public void AnAheadSet_IsSaidAsALead()
    {
        RaceText.Race(Ahead(0, 0).Session).Should().Be("5 ahead");
        RaceText.Race(Ahead(0, 0, 10, 8).Session).Should().Be("10–8 ahead");
        RaceText.Standing(Ahead(3, 3), Nobody).Should().Be("Even");
        RaceText.Standing(Ahead(3, 5), Nobody).Should().Be("Bob 2 up");
        RaceText.Standing(Ahead(6, 2), Nobody).Should().Be("Ann 4 up · Ann needs one");
        RaceText.Standing(Ahead(2, 2, 5, 1), Nobody).Should().Be("Even · Bob needs one");
        RaceText.Standing(View(new SessionOptions(), BreakCount(0)), Nobody).Should().BeNull("a race is not a lead");

        RaceText.Result(Ahead(8, 3, status: SessionStatus.Completed, winner: 0), Nobody).Should().Be("Ann won 5 ahead, 8–3");
        RaceText.Result(Ahead(8, 5, status: SessionStatus.Completed), Nobody).Should().Be("Stopped: Ann 3 up, 8–5");
    }

    [Fact]
    public void AHandicap_IsSaidTheWayPlayersSayIt()
    {
        var view = Ahead(0, 2);
        view.Session.Seats[1] = view.Session.Seats[1] with
        {
            StartingScore = 2,
            HasTheBreaks = true,
            Spot = new SpotBalls { Balls = [6, 7, 8] },
        };
        RaceText.Handicap(view, Nobody).Should().Be("Bob gets 2 on the wire, the 6 out and the breaks");
        view.Session.HandicapNote = "Rack your own";
        RaceText.HandicapAndNotes(view, Nobody).Should().Be("Bob gets 2 on the wire, the 6 out and the breaks\nRack your own");
        RaceText.HandicapAndNotes(Ahead(0, 0), Nobody).Should().BeEmpty();
    }

    [Theory]
    [InlineData(GameDiscipline.NineBall, "the 8", "the 7 out", "the 6 out", "the 5 out", "the 7", "the last 2", "the last 3")]
    [InlineData(GameDiscipline.TenBall, "the 9", "the 8 out", "the 7 out", "the 6 out", "the 8", "the last 2", "the last 3")]
    public void EverySpotOffered_IsAllowed_AndNamed(GameDiscipline game, params string[] names)
    {
        var spots = RaceText.SpotsFor(game);
        spots.Select(s => RaceText.Spot(s.Spot, RuleSet.For(game).BallsRacked)).Should().Equal(names);
        foreach (var (_, spot) in spots)
            new PlaySession
            {
                Seats =
                [
                    new Seat { Players = [new SeatPlayer { PlayerId = Guid.NewGuid() }] },
                    new Seat { Players = [new SeatPlayer { GuestName = "Bob" }], Spot = spot },
                ],
                Parts = [new SessionPart { Discipline = game }],
            }.Validate().Should().BeNull();
        RaceText.SpotsFor(GameDiscipline.EightBall).Should().BeEmpty();
    }

    [Fact]
    public void AmericanRotation_IsSaidInPoints()
    {
        const GameDiscipline game = GameDiscipline.AmericanRotation;
        RaceText.PlaysToPoints(game).Should().BeTrue();
        RaceText.Games.Where(RaceText.PlaysToPoints).Should().Equal(GameDiscipline.StraightPool, game);
        RaceText.Worth(game, [1, 10, 11, 15]).Should().Be(6);
        RuleSet.For(game).RackValue.Should().Be(20);
        RaceText.UsualRace(game).Should().Be(50);

        var session = Ahead(0, 0, 50, 40).Session;
        session.Format = SessionFormat.Race;
        session.Parts = [new SessionPart { Discipline = game }];
        RaceText.Race(session).Should().Be("Race 50–40 points");

        RaceText.Choice(TableChoice.Play, "Bob", 3).Should().Be("Take the shot, and the 3 points");
        RaceText.Choice(TableChoice.PassBack, "Bob", 1).Should().Be("Make Bob shoot, and give up the 1 point");
        RaceText.Choice(TableChoice.PassBack, "Bob").Should().Be("Make Bob shoot");
    }

    [Fact]
    public void Rotation_IsARaceOfRacks_EachPlayedToPoints()
    {
        const GameDiscipline game = GameDiscipline.Rotation;
        RaceText.Games.Should().Contain(game);
        RaceText.PlaysToPoints(game).Should().BeFalse("racks are won, and the points start again");
        RaceText.HasRackTarget(game).Should().BeTrue();
        RaceText.CountsBalls(game).Should().BeFalse("nobody owes balls here");
        RaceText.Worth(game, [3, 15]).Should().Be(18);
        RaceText.UsualRace(game).Should().Be(5);
        RaceText.Games.Where(g => RuleSet.For(g).BallsHaveValues)
            .Should().Equal(game, GameDiscipline.AmericanRotation);

        var session = Ahead(0, 0).Session;
        session.Format = SessionFormat.Race;
        session.Seats[1] = session.Seats[1] with { RackTarget = 50 };
        session.Parts = [new SessionPart { Discipline = game }];
        var rack = new Rack { RackNumber = 1 };
        var setup = SessionScorer.SetupFor(session, session.Parts[0], 1, []);
        var state = RackEngine.Record(rack, setup, BreakShot(BreakOutcome.Legal, 12)).State;
        var view = new SessionView(session, [rack], SessionScorer.Score(session, session.Parts[0], [rack]), rack, state);
        RaceText.InTheRack(view, 0).Should().Be("12 of 61 points");
        RaceText.InTheRack(view, 1).Should().Be("0 of 50 points");
        RaceText.Race(session).Should().Be("Race to 5");
    }

    [Fact]
    public void StraightPool_IsSaidInRuns()
    {
        const GameDiscipline game = GameDiscipline.StraightPool;
        RaceText.IsRuns(game).Should().BeTrue();
        RaceText.Games.Where(RaceText.IsRuns).Should().Equal(game);
        RaceText.CountsBalls(game).Should().BeFalse("nobody owes balls here");
        RaceText.UsualRace(game).Should().Be(100);

        var session = Ahead(0, 0, 100, 75).Session;
        session.Format = SessionFormat.Race;
        session.Parts = [new SessionPart { Discipline = game }];
        RaceText.Race(session).Should().Be("Game 100–75");
        session.Seats[1] = session.Seats[1] with { Target = 100 };
        RaceText.Race(session).Should().Be("Game to 100");
        session.Seats.RemoveAt(1);
        RaceText.Race(session).Should().Be("Practice");

        RaceText.Run(new SeatRuns(23, 12, 43, 5)).Should().Be("on 12 · high run 23");
        RaceText.Run(new SeatRuns(23, 0, 43, 5)).Should().Be("high run 23");
        RaceText.Innings(new SeatRuns(1, 0, 1, 1)).Should().Be("1 ball in 1 inning");
        RaceText.Innings(new SeatRuns(23, 0, 43, 5)).Should().Be("43 balls in 5 innings");
        RaceText.Score([62, 45]).Should().Be("62–45");
        RaceText.Score([62, -3]).Should().Be("62 to -3");
    }

    [Fact]
    public void Handicaps_SetTheBallsEachSideNeeds()
    {
        var view = View(new SessionOptions(), BreakCount(0));
        RaceText.RackTarget(view, 0).Should().Be(9);
        RaceText.RackTarget(view, 1).Should().Be(7);
    }

    [Fact]
    public void AnUnusualRule_IsNamed_AndTheUsualOnesAreNot()
    {
        RaceText.UnusualRule(new SessionOptions { EarlyTenWins = true }).Should().Contain("10 wins any time");
        RaceText.UnusualRule(new SessionOptions()).Should().BeNull();
    }
}
