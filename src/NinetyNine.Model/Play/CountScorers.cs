namespace NinetyNine.Model;

/// <summary>
/// What One Pocket and banks share: balls count one each to a target, a foul
/// costs a ball, and a player with none to give back owes one.
/// </summary>
internal abstract class OwedBallScorer(RackSetup setup) : RackScorer(setup)
{
    private int TargetFor(int seat) =>
        (seat < Setup.RackTargets.Count ? Setup.RackTargets[seat] : null)
        ?? Rules.DefaultRackTarget!.Value;

    protected bool HasReachedTarget(int seat) => State.Scores[seat] >= TargetFor(seat);

    /// <summary>
    /// When the two targets add up to more than the rack allows, as at 10-7,
    /// the player who needs more spots that many of their first balls
    /// (OnePocket.org 9.3). They still count.
    /// </summary>
    private int SpottedFirst(int seat)
    {
        if (Setup.Seats != 2) return 0;
        var extra = TargetFor(0) + TargetFor(1) - (Rules.BallsRacked + 1);
        return extra > 0 && TargetFor(seat) > TargetFor(1 - seat) ? extra : 0;
    }

    protected void Score(int seat, int count)
    {
        for (var i = 0; i < count; i++)
        {
            // A ball that pays a debt goes back on the table, and so do the
            // first few of a target the rack is too small for.
            if (State.Scores[seat] >= SpottedFirst(seat)) State.CountOnTable--;
            State.Scores[seat]++;
        }

        if (seat == Shooter) CurrentTurn.Points += count;
    }

    protected void CheckCount(TableEvent e)
    {
        if (e.Count + e.OpponentCount > State.CountOnTable)
            throw Refuse("TooManyBalls", $"There are only {State.CountOnTable} balls on the table.");
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        var third = CountFoul(e);
        var spotted = State.Scores[Shooter] > SpottedFirst(Shooter);
        State.Scores[Shooter]--;
        CurrentTurn.Points--;
        if (spotted) State.CountOnTable = Math.Min(State.CountOnTable + 1, Rules.BallsRacked);

        if (third)
        {
            ShooterLoses(e, RackEndReason.ThreeFouls);
            return;
        }

        // Cancel before looking at the limit: a ball that is cancelled is not
        // owed any more.
        if (Options.OwedBallsCancel && Setup.Seats == 2 && State.Scores[0] < 0 && State.Scores[1] < 0)
        {
            var shared = Math.Min(-State.Scores[0], -State.Scores[1]);
            State.Scores[0] += shared;
            State.Scores[1] += shared;
            State.JustCancelled = shared;
        }

        if (State.Scores[Shooter] <= -Options.OwedBallsLose)
        {
            ShooterLoses(e, RackEndReason.OwedTooMany);
            return;
        }

        PassTable(e, FoulReason(kind), kind == FoulKind.Scratch ? BallInHand.BehindHeadString : BallInHand.None);
    }

    protected override void OnRunOut(TableEvent e)
    {
        while (!HasReachedTarget(Shooter)) Score(Shooter, 1);
        ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
    }

    // Scores and debts carry over a stalemate (WPA 12.10, 13.11), so the base
    // behavior of racking again without touching the scores is right.
}

/// <summary>One Pocket (OnePocket.org rules; WPA section 12).</summary>
internal sealed class OnePocketScorer(RackSetup setup) : OwedBallScorer(setup)
{
    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        CheckCount(e);
        switch (outcome)
        {
            case BreakOutcome.Illegal:
                throw Refuse("NotSupported", "One Pocket has no illegal break: record a foul instead.");
            case BreakOutcome.Foul:
                FoulWith(e, FoulKind.Standard);
                return;
            case BreakOutcome.Scratch:
                FoulWith(e, FoulKind.Scratch);
                return;
        }

        if (e.Count > 0 && Options.RebreakOnOwnPocketBreak)
        {
            VoidOpenTurn();
            RackTheBalls(Shooter);
            return;
        }

        Pocket(e, TurnEndReason.Miss);
    }

    protected override void OnBalls(TableEvent e)
    {
        CheckCount(e);
        Pocket(e, TurnEndReason.Miss);
    }

    protected override void OnTurnOver(TableEvent e)
    {
        CheckCount(e);
        if (e.Count > 0)
            throw Refuse("BallsCount", "A ball in your own pocket keeps the turn going.");
        Pocket(e, EndedBy(e));
    }

    protected override void OnFoul(TableEvent e, FoulKind kind) => FoulWith(e, kind);

    private void FoulWith(TableEvent e, FoulKind kind)
    {
        CheckCount(e);

        // Balls in the shooter's own pocket are spotted. Balls in the
        // opponent's pocket count for them, unless the foul was a scratch.
        var opponentScored = kind != FoulKind.Scratch && Setup.Seats == 2 && e.OpponentCount > 0;
        if (opponentScored) Score(Other, e.OpponentCount);
        if (opponentScored && HasReachedTarget(Other))
        {
            CountFoul(e);
            ShooterLoses(e, RackEndReason.TargetReached);
            return;
        }

        base.OnFoul(e, kind);
    }

    private void Pocket(TableEvent e, TurnEndReason ifTurnOver)
    {
        Score(Shooter, e.Count);
        if (Setup.Seats == 2 && e.OpponentCount > 0) Score(Other, e.OpponentCount);

        // Both on one stroke: the shooter wins (WPA 12.11).
        if (HasReachedTarget(Shooter))
            ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
        else if (Setup.Seats == 2 && HasReachedTarget(Other))
            ShooterLoses(e, RackEndReason.TargetReached);
        else if (e.Count > 0)
            KeepTable();
        else
            PassTable(e, ifTurnOver);
    }
}

/// <summary>
/// Bank pool, short and full rack (WPA section 13). Only valid banks are
/// recorded; anything else that falls is spotted and changes nothing.
/// </summary>
internal sealed class BanksScorer(RackSetup setup) : OwedBallScorer(setup)
{
    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        RefuseOpponentBalls(e);
        switch (outcome)
        {
            // A ball made on the break is not a called bank, so it keeps the
            // table but does not score. WPA is silent on this.
            case BreakOutcome.Legal when e.Count > 0:
                KeepTable();
                break;
            case BreakOutcome.Legal:
                PassTable(e, TurnEndReason.Miss);
                break;
            case BreakOutcome.Illegal:
                PassForChoice(e, TurnEndReason.IllegalBreak, BallInHand.None,
                    TableChoice.Play, TableChoice.RebreakOther);
                break;
            default:
                OnFoul(e, outcome == BreakOutcome.Scratch ? FoulKind.Scratch : FoulKind.Standard);
                break;
        }
    }

    protected override void OnBalls(TableEvent e)
    {
        RefuseOpponentBalls(e);
        CheckCount(e);
        Score(Shooter, e.Count);
        if (HasReachedTarget(Shooter))
            ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
        else
            KeepTable();
    }

    protected override void OnTurnOver(TableEvent e)
    {
        if (e.Count + e.OpponentCount > 0)
            throw Refuse("NotABank", "A ball that was not banked is spotted and does not count.");
        base.OnTurnOver(e);
    }

    private static void RefuseOpponentBalls(TableEvent e)
    {
        if (e.OpponentCount > 0)
            throw Refuse("NotSupported", "Only One Pocket scores balls for the opponent.");
    }
}

/// <summary>
/// Straight pool (WPA section 7). The whole game is one rack here: the balls
/// are racked again whenever one is left, and a run carries on.
/// </summary>
internal sealed class StraightPoolScorer(RackSetup setup) : RackScorer(setup)
{
    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        switch (outcome)
        {
            case BreakOutcome.Legal when e.Count > 0:
                Pocket(e);
                break;
            case BreakOutcome.Legal:
                PassTable(e, TurnEndReason.Miss);
                break;
            case BreakOutcome.Scratch:
                OnFoul(e, FoulKind.Scratch);
                break;
            default:
                // A breaking foul costs two and is not one of the three in a
                // row. The other player may insist on another break.
                CurrentTurn.Fouls++;
                AddPoints(-2);
                PassForChoice(e, TurnEndReason.Foul,
                    e.Foul == FoulKind.Scratch ? BallInHand.BehindHeadString : BallInHand.None,
                    TableChoice.Play, TableChoice.RebreakOther);
                break;
        }
    }

    protected override void OnBalls(TableEvent e) => Pocket(e);

    protected override void OnTurnOver(TableEvent e)
    {
        if (e.Count > 0)
            throw Refuse("SpottedBalls", "Balls that drop on a miss or a safety are spotted and do not count.");
        base.OnTurnOver(e);
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        var third = CountFoul(e);
        AddPoints(-1);
        if (!third)
        {
            PassTable(e, FoulReason(kind), kind == FoulKind.Scratch ? BallInHand.BehindHeadString : BallInHand.None);
            return;
        }

        // Fifteen more, and the offender opens a new rack (WPA 7.11).
        AddPoints(-15);
        State.ConsecutiveFouls[Shooter] = 0;
        var offender = Shooter;
        EndTurn(FoulReason(kind), e);
        RackTheBalls(offender);
    }

    private void Pocket(TableEvent e)
    {
        AddPoints(e.Count);
        CurrentTurn.Run += e.Count;

        // Fourteen are racked again around the last ball, or all fifteen when
        // the last two fell together.
        if (e.Count == State.CountOnTable)
            State.CountOnTable = Rules.BallsRacked;
        else
            for (var i = 0; i < e.Count; i++)
                if (--State.CountOnTable <= 1)
                    State.CountOnTable = Rules.BallsRacked;

        var target = Shooter < Setup.PointTargets.Count ? Setup.PointTargets[Shooter] : null;
        var carried = Shooter < Setup.CarriedPoints.Count ? Setup.CarriedPoints[Shooter] : 0;
        if (carried + State.Scores[Shooter] >= target)
            ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
        else
            KeepTable();
    }

    private void AddPoints(int points)
    {
        State.Scores[Shooter] += points;
        CurrentTurn.Points += points;
    }
}
