namespace NinetyNine.Model;

/// <summary>Rotation to 61: each ball is worth its number (BCA rules).</summary>
internal sealed class RotationScorer(RackSetup setup) : RackScorer(setup)
{
    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        switch (outcome)
        {
            case BreakOutcome.Legal when e.Balls.Count > 0:
                Pocket(e, e.Balls);
                break;
            case BreakOutcome.Legal:
                PassTable(e, TurnEndReason.Miss);
                break;
            case BreakOutcome.Illegal:
                if (e.Balls.Count > 0)
                    throw Refuse("BallsOnIllegalBreak", "A break that pockets a ball is not an illegal break.");
                PassForChoice(e, TurnEndReason.IllegalBreak, BallInHand.Anywhere,
                    TableChoice.Play, TableChoice.RebreakOther);
                break;
            default:
                OnFoul(e, outcome == BreakOutcome.Scratch ? FoulKind.Scratch : FoulKind.Standard);
                break;
        }
    }

    protected override void OnBalls(TableEvent e) => Pocket(e, e.Balls);
    protected override void OnRunOut(TableEvent e) => Pocket(e, [.. State.BallsOnTable]);

    protected override void OnTurnOver(TableEvent e)
    {
        if (e.Kind == TableEventKind.Miss && e.Balls.Count > 0)
            throw Refuse("BallsCount", "In rotation any ball made without a foul counts, so the turn goes on.");
        if (e.Balls.Count > 0) Pocket(e, e.Balls);
        else base.OnTurnOver(e);
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        // Balls made on a foul are spotted, so they stay on the table here.
        if (CountFoul(e))
        {
            ShooterLoses(e, RackEndReason.ThreeFouls);
            return;
        }

        PassForChoice(e, FoulReason(kind),
            kind == FoulKind.Scratch ? BallInHand.BehindHeadString : BallInHand.None,
            TableChoice.Play, TableChoice.PassBack);
    }

    protected override void OnStalemate(int breaker)
    {
        Array.Clear(State.Scores);
        base.OnStalemate(breaker);
    }

    private void Pocket(TableEvent e, IReadOnlyList<int> balls)
    {
        var target = (Shooter < Setup.RackTargets.Count ? Setup.RackTargets[Shooter] : null)
                     ?? Rules.DefaultRackTarget!.Value;

        foreach (var ball in balls)
        {
            var value = Rules.BallValue(ball);
            TakeBall(ball);
            AddToTurn(ball, value);
            State.Scores[Shooter] += value;
            if (State.Scores[Shooter] < target) continue;

            ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
            return;
        }

        if (State.BallsOnTable.Count > 0)
        {
            KeepTable();
            return;
        }

        // Nobody reached the target. At 60 each, the last ball decides it.
        EndTurn(TurnEndReason.RackCleared, e);
        var winner = Setup.Seats == 1 || State.Scores[Shooter] >= State.Scores[Other] ? Shooter : Other;
        Finish(winner, RackEndReason.TargetReached);
    }
}

/// <summary>
/// American Rotation (the inventor's rules, with his 2014 change). Balls 1 to
/// 10 are worth one and 11 to 15 two, carried from rack to rack.
/// </summary>
internal sealed class AmericanRotationScorer(RackSetup setup) : RackScorer(setup)
{
    /// <summary>Points from balls that fell on a missed call or a safety.</summary>
    private int _unclaimed;

    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        switch (outcome)
        {
            // The breaker has ball in hand after every break, dry or not.
            case BreakOutcome.Legal:
                if (Pocket(e, e.Balls)) return;
                KeepTable(BallInHand.Anywhere);
                break;

            case BreakOutcome.Illegal:
                PassForChoice(e, TurnEndReason.IllegalBreak, BallInHand.Anywhere,
                    TableChoice.LetStand, TableChoice.RebreakOther);
                break;

            default:
                OnFoul(e, outcome == BreakOutcome.Scratch ? FoulKind.Scratch : FoulKind.Standard);
                break;
        }
    }

    protected override void OnBalls(TableEvent e)
    {
        if (!Pocket(e, e.Balls)) KeepTable();
    }

    protected override void OnRunOut(TableEvent e) => Pocket(e, [.. State.BallsOnTable]);

    protected override void OnTurnOver(TableEvent e)
    {
        if (e.Balls.Count == 0)
        {
            base.OnTurnOver(e);
            return;
        }

        // The balls stay down and go to whoever takes the next shot, which the
        // other player now decides.
        _unclaimed = e.Balls.Sum(Rules.BallValue);
        foreach (var ball in e.Balls) TakeBall(ball);

        if (Setup.Seats == 1 || State.BallsOnTable.Count == 0)
        {
            EndTurn(EndedBy(e), e);
            Claim(Other);
            return;
        }

        PassForChoice(e, EndedBy(e), BallInHand.None, TableChoice.Play, TableChoice.PassBack);
    }

    protected override void OnChoice(TableChoice choice)
    {
        if (_unclaimed > 0) Claim(choice == TableChoice.PassBack ? Other : Shooter);
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        // Three in a row only gives the other player an unrestricted shot, so
        // it changes no score.
        if (CountFoul(e)) State.ConsecutiveFouls[Shooter] = 0;

        foreach (var ball in e.Balls) TakeBall(ball);
        EndTurn(FoulReason(kind), e);

        if (Setup.Seats == 2) State.Scores[Other] += e.Balls.Sum(Rules.BallValue);
        State.SeatToAct = Other;
        KeepTable(BallInHand.Anywhere);
        FinishIfDone(Shooter);
    }

    protected override void OnStalemate(int breaker) =>
        throw Refuse("NotSupported", "American Rotation has no stalemate rule.");

    private void Claim(int seat)
    {
        State.Scores[seat] += _unclaimed;
        _unclaimed = 0;
        FinishIfDone(seat);
    }

    /// <summary>Scores balls for the shooter. Returns true when that ended the rack.</summary>
    private bool Pocket(TableEvent e, IReadOnlyList<int> balls)
    {
        foreach (var ball in balls)
        {
            var value = Rules.BallValue(ball);
            TakeBall(ball);
            AddToTurn(ball, value);
            State.Scores[Shooter] += value;
            if (!HasWon(Shooter)) continue;

            ShooterWins(e, TurnEndReason.TargetReached, RackEndReason.TargetReached);
            return true;
        }

        if (State.BallsOnTable.Count > 0) return false;

        EndTurn(TurnEndReason.RackCleared, e);
        Finish(null, RackEndReason.Cleared);
        return true;
    }

    private void FinishIfDone(int seat)
    {
        if (HasWon(seat)) Finish(seat, RackEndReason.TargetReached);
        else if (State.BallsOnTable.Count == 0) Finish(null, RackEndReason.Cleared);
    }

    private bool HasWon(int seat)
    {
        var target = seat < Setup.PointTargets.Count ? Setup.PointTargets[seat] : null;
        var carried = seat < Setup.CarriedPoints.Count ? Setup.CarriedPoints[seat] : 0;
        return carried + State.Scores[seat] >= target;
    }
}
