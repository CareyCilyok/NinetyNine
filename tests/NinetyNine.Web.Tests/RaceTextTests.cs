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

    [Fact]
    public void Handicaps_SetTheBallsEachSideNeeds()
    {
        var view = View(new SessionOptions(), BreakCount(0));
        RaceText.RackTarget(view, 0).Should().Be(9);
        RaceText.RackTarget(view, 1).Should().Be(7);
    }
}
