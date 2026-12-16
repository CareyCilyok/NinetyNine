using NinetyNine.Model;

namespace NinetyNine.Model.Tests;

/// <summary>
/// Proves the Rack/Turn aggregate can express the disciplines NinetyNine
/// wants to grow into, and that NinetyNine itself falls out of it as the
/// degenerate case rather than being special-cased.
///
/// <para>
/// The claim under test: the reason the app cannot support 8-ball or
/// one-pocket is not a missing <c>Discipline</c> field on <see cref="Game"/>.
/// It is that <see cref="Game.PlayerId"/> makes table state single-owner, so
/// the model can only represent disciplines where each player has their own
/// separate rack. That is true of NinetyNine and of nothing else.
/// </para>
///
/// <para>
/// Nothing here is persisted yet. These tests exist to validate the shape
/// before a migration is designed.
/// </para>
/// </summary>
public class RackTurnAggregateTests
{
    private static Turn Shot(
        int turnNumber,
        int seat,
        TurnEndReason endReason,
        int points = 0,
        int[]? balls = null,
        bool isBreak = false,
        int breakBonus = 0) =>
        new()
        {
            TurnNumber = turnNumber,
            Seat = seat,
            Points = points,
            BallsPocketed = [.. balls ?? []],
            IsBreak = isBreak,
            BreakBonus = breakBonus,
            EndReason = endReason,
            EndedAt = endReason == TurnEndReason.InProgress ? null : DateTime.UtcNow,
        };

    // ─── NinetyNine as the degenerate case ────────────────────────────────────

    [Fact]
    public void NinetyNine_Frame_IsARackWithExactlyOneTurn()
    {
        // A NinetyNine frame: one player breaks, runs what they can, frame
        // over. Nobody else ever shoots into it.
        var rack = new Rack
        {
            RackNumber = 1,
            Discipline = GameDiscipline.Standard99,
            BreakingSeat = 0,
            CompletedAt = DateTime.UtcNow,
        };
        rack.Turns.Add(Shot(1, seat: 0, TurnEndReason.RackCleared,
            points: 4, balls: [1, 2, 3, 4], isBreak: true, breakBonus: 1));

        rack.ValidateRack().Should().BeTrue();
        rack.IsSingleTurnRack.Should().BeTrue(
            "a NinetyNine frame is a rack nobody had to share");
        rack.SeatsPlayed.Should().ContainSingle();
        rack.ScoreForSeat(0).Should().Be(5, "4 ball points plus the break bonus");
    }

    [Fact]
    public void NinetyNine_FullGame_IsNineSingleTurnRacks()
    {
        var racks = Enumerable.Range(1, 9).Select(n =>
        {
            var r = new Rack
            {
                RackNumber = n,
                Discipline = GameDiscipline.Standard99,
                BreakingSeat = 0,
                CompletedAt = DateTime.UtcNow,
            };
            r.Turns.Add(Shot(1, 0, TurnEndReason.RackCleared, points: 10, isBreak: true, breakBonus: 1));
            return r;
        }).ToList();

        racks.Should().OnlyContain(r => r.ValidateRack());
        racks.Should().OnlyContain(r => r.IsSingleTurnRack);
        racks.Sum(r => r.ScoreForSeat(0)).Should().Be(99,
            "nine frames at the 11-point maximum is the perfect game");
    }

    // ─── What the existing model cannot express ───────────────────────────────

    [Fact]
    public void OnePocket_OneSharedRack_BothSeatsShootIntoIt()
    {
        // The case Game cannot represent: a single rack, alternating control,
        // no owner. Asking "whose rack is this?" has no answer.
        var rack = new Rack
        {
            RackNumber = 1,
            Discipline = GameDiscipline.OnePocket,
            BreakingSeat = 0,
        };
        rack.Turns.Add(Shot(1, seat: 0, TurnEndReason.Safety, isBreak: true));
        rack.Turns.Add(Shot(2, seat: 1, TurnEndReason.Safety));
        rack.Turns.Add(Shot(3, seat: 0, TurnEndReason.Miss, points: 2, balls: [3, 7]));
        rack.Turns.Add(Shot(4, seat: 1, TurnEndReason.TargetReached, points: 8,
            balls: [1, 2, 4, 5, 6, 9, 10, 11]));
        rack.WinningSeat = 1;
        rack.CompletedAt = DateTime.UtcNow;

        rack.ValidateRack().Should().BeTrue();
        rack.IsSingleTurnRack.Should().BeFalse();
        rack.SeatsPlayed.Should().BeEquivalentTo([0, 1]);
        rack.ScoreForSeat(0).Should().Be(2);
        rack.ScoreForSeat(1).Should().Be(8);
    }

    [Fact]
    public void ThreeCushion_RecordsPointsWithNoBallsAtAll()
    {
        // No pockets, so BallsPocketed stays empty and Points carries
        // everything. A Frame cannot express this: BallCount IS the score.
        var rack = new Rack
        {
            RackNumber = 1,
            Discipline = GameDiscipline.ThreeCushion,
            BreakingSeat = 0,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.Miss, points: 3, isBreak: true));
        rack.Turns.Add(Shot(2, 1, TurnEndReason.Miss, points: 1));

        rack.ValidateRack().Should().BeTrue();
        rack.Turns.Should().OnlyContain(t => t.BallsPocketed.Count == 0);
        rack.ScoreForSeat(0).Should().Be(3);
    }

    [Fact]
    public void StraightPool_RackExhausted_KeepsTheShooterAtTheTable()
    {
        // The distinction Frame has no room for: running out of object balls
        // is not a miss. The shooter re-racks and continues.
        var turn = Shot(1, 0, TurnEndReason.RackExhausted, points: 14, isBreak: true);

        turn.ValidateTurn().Should().BeTrue();
        turn.RetainedTable.Should().BeTrue(
            "exhausting the rack does not surrender the table");

        Shot(2, 0, TurnEndReason.Miss).RetainedTable.Should().BeFalse();
        Shot(3, 0, TurnEndReason.Safety).RetainedTable.Should().BeFalse();
    }

    // ─── Turn invariants ──────────────────────────────────────────────────────

    [Fact]
    public void Turn_BreakBonusWithoutTheBreak_IsInvalid()
    {
        var turn = Shot(2, 0, TurnEndReason.Miss, breakBonus: 1);
        turn.IsBreak = false;

        turn.ValidateTurn().Should().BeFalse(
            "a break bonus can only be earned on the break");
    }

    [Fact]
    public void Turn_DuplicateBallsPocketed_IsNotRejectedHere()
    {
        // This assertion used to be the opposite, and it was wrong: it made
        // snooker unrecordable, because the fifteen reds are interchangeable
        // and a three-red visit is a legitimate [1, 1, 1].
        //
        // "The same ball cannot go down twice" IS correct for 8-, 9- and
        // 10-ball, one-pocket and rotation — but it is a per-discipline rule
        // and belongs in those scorers, not in a cross-discipline invariant.
        var turn = Shot(1, 0, TurnEndReason.Miss, balls: [3, 3]);

        turn.ValidateTurn().Should().BeTrue(
            "ball distinctness is discipline-specific, not universal");
    }

    [Fact]
    public void Turn_BallNumbersMustBePositive()
    {
        // What IS universal: there is no ball zero and no negative ball.
        Shot(1, 0, TurnEndReason.Miss, balls: [0]).ValidateTurn().Should().BeFalse();
        Shot(1, 0, TurnEndReason.Miss, balls: [-3]).ValidateTurn().Should().BeFalse();
    }

    [Fact]
    public void Turn_CompletedWithoutEndTimestamp_IsInvalid()
    {
        var turn = Shot(1, 0, TurnEndReason.Miss);
        turn.EndedAt = null;

        turn.ValidateTurn().Should().BeFalse();
    }

    [Fact]
    public void Turn_InProgress_IsNotComplete()
    {
        Shot(1, 0, TurnEndReason.InProgress).IsComplete.Should().BeFalse();
    }

    // ─── Rack invariants ──────────────────────────────────────────────────────

    [Fact]
    public void Rack_TurnNumbersMustBeContiguousFromOne()
    {
        var rack = new Rack { RackNumber = 1, BreakingSeat = 0 };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.Miss, isBreak: true));
        rack.Turns.Add(Shot(3, 1, TurnEndReason.Miss));   // gap

        rack.ValidateRack().Should().BeFalse(
            "turn order is load-bearing for every run-length and inning statistic");
    }

    [Fact]
    public void Rack_OnlyTheLastTurnMayBeOpen()
    {
        var rack = new Rack { RackNumber = 1, BreakingSeat = 0 };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.InProgress, isBreak: true));
        rack.Turns.Add(Shot(2, 1, TurnEndReason.Miss));

        rack.ValidateRack().Should().BeFalse(
            "an earlier turn cannot still be open once a later one exists");
    }

    [Fact]
    public void Rack_CompletedRackCannotHoldAnOpenTurn()
    {
        var rack = new Rack
        {
            RackNumber = 1,
            BreakingSeat = 0,
            CompletedAt = DateTime.UtcNow,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.InProgress, isBreak: true));

        rack.ValidateRack().Should().BeFalse();
    }

    [Fact]
    public void Rack_BreakFlagMustBelongToTheBreakingSeat()
    {
        var rack = new Rack { RackNumber = 1, BreakingSeat = 0 };
        rack.Turns.Add(Shot(1, seat: 1, TurnEndReason.Miss, isBreak: true));

        rack.ValidateRack().Should().BeFalse(
            "the breaking seat and the seat flagged as breaking must agree");
    }

    [Fact]
    public void Rack_CanBeBrokenAgain_AndTheLastBreakStands()
    {
        // An illegal 8-ball break may be taken again by either player.
        var rack = new Rack { RackNumber = 1, BreakingSeat = 1 };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.IllegalBreak, isBreak: true));
        rack.Turns.Add(Shot(2, 1, TurnEndReason.Miss, isBreak: true));
        rack.ValidateRack().Should().BeTrue();

        rack.BreakingSeat = 0;
        rack.ValidateRack().Should().BeFalse("seat 0's break did not stand");
    }

    // ─── Regressions caught in domain review ──────────────────────────────────
    //
    // Each of these was a rule that looked universal and silently made a real
    // discipline unscoreable.

    [Fact]
    public void Turn_PointsMayBeNegative_ForStraightPoolFouls()
    {
        // A 14.1 foul is −1; a third consecutive foul is −16. A non-negative
        // guard on Points made straight pool impossible to record at all.
        var foul = Shot(2, 0, TurnEndReason.Foul, points: -1);
        foul.ValidateTurn().Should().BeTrue("a straight-pool foul scores −1");

        var thirdFoul = Shot(3, 0, TurnEndReason.Foul, points: -16);
        thirdFoul.ValidateTurn().Should().BeTrue("the third costs the foul and fifteen more");
        thirdFoul.TotalScore.Should().Be(-16);
    }

    [Fact]
    public void Turn_RepeatedBallNumbers_AreValid_ForSnookerReds()
    {
        // Snooker's fifteen reds are interchangeable, so a three-red visit is
        // a legitimate [1, 1, 1]. A distinctness rule is correct for 8-, 9-
        // and 10-ball and belongs in those scorers, not here.
        var visit = Shot(1, 0, TurnEndReason.Miss, points: 3, balls: [1, 1, 1]);

        visit.ValidateTurn().Should().BeTrue();
        visit.BallsPocketed.Should().HaveCount(3);
    }

    [Fact]
    public void Rack_MayHaveNoBreakingSeat()
    {
        // Three-cushion and snooker have no break; in straight pool only the
        // opening rack is broken, and racks 2..N are re-racked mid-run. A
        // non-nullable seat would have recorded seat 0 as breaking all of them.
        var rack = new Rack
        {
            RackNumber = 4,
            Discipline = GameDiscipline.StraightPool,
            BreakingSeat = null,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.RackExhausted, points: 14));

        rack.ValidateRack().Should().BeTrue();
        rack.BreakingSeat.Should().BeNull();
    }

    [Fact]
    public void Rack_WithNoBreakingSeat_CannotContainABreakTurn()
    {
        var rack = new Rack { RackNumber = 2, BreakingSeat = null };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.Miss, isBreak: true));

        rack.ValidateRack().Should().BeFalse(
            "a rack nobody broke cannot hold a turn flagged as the break");
    }

    [Fact]
    public void Rack_HasNoOwner()
    {
        // Guard against someone "helpfully" reintroducing single ownership.
        // Losing this property is exactly what makes the current model
        // unable to represent any discipline but NinetyNine.
        typeof(Rack).GetProperties()
            .Select(p => p.Name)
            .Should().NotContain("PlayerId",
                "a Rack is shared; ownership belongs on Turn, which is attributed to a seat");
    }
}
