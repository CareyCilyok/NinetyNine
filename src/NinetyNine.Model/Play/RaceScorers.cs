namespace NinetyNine.Model;

/// <summary>
/// 9-ball and 10-ball (WPA sections 5 and 6). The rack is won with the highest
/// ball: in 9-ball on any legal shot, in 10-ball only as the last ball, unless
/// <see cref="SessionOptions.EarlyTenWins"/>.
/// </summary>
internal sealed class MoneyBallScorer(RackSetup setup) : RackScorer(setup)
{
    private bool IsTenBall => Setup.Discipline == GameDiscipline.TenBall;
    private int MoneyBall => Rules.BallsRacked;
    private SpotBalls? Spot => Shooter < Setup.Spots.Count ? Setup.Spots[Shooter] : null;

    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        var madeMoneyBall = e.Balls.Contains(MoneyBall);
        foreach (var ball in e.Balls.Where(b => b != MoneyBall)) TakeBall(ball);

        if (outcome == BreakOutcome.Legal)
        {
            foreach (var ball in e.Balls.Where(b => b != MoneyBall)) AddToTurn(ball, 0);

            if (madeMoneyBall && !IsTenBall && Options.NineOnBreakWins)
            {
                TakeBall(MoneyBall);
                AddToTurn(MoneyBall, 0);
                ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.WinningBall);
                return;
            }

            // A wild ball does on the break whatever the 9 would do.
            if (!IsTenBall && Options.NineOnBreakWins && Spot is { } spot && e.Balls.Any(spot.Balls.Contains))
            {
                ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.SpotBall);
                return;
            }
        }

        if (AgainstGhost)
        {
            if (outcome is BreakOutcome.Scratch or BreakOutcome.Foul && Options.GhostWinsOnBreakScratch)
                ShooterLoses(e, RackEndReason.GhostWon);
            else
                KeepTable(Options.NoBallInHandAfterBreak ? BallInHand.None : BallInHand.Anywhere);
            return;
        }

        switch (outcome)
        {
            case BreakOutcome.Legal:
                // Either player may push out on the shot after a legal break.
                if (e.Balls.Count > 0) KeepTable();
                else PassTable(e, TurnEndReason.Miss);
                State.PushOutAvailable = Setup.Seats == 2;
                break;

            case BreakOutcome.Illegal:
                if (e.Balls.Count > 0)
                    throw Refuse("BallsOnIllegalBreak", "A break that pockets a ball is not an illegal break.");

                // The options come from a WPA regulation that has not been
                // read. See 04-game-rules-matrix.md.
                PassForChoice(e, TurnEndReason.IllegalBreak, BallInHand.None,
                    TableChoice.Play, TableChoice.PassBack);
                break;

            default:
                CountFoul(e);
                PassTable(e, outcome == BreakOutcome.Scratch ? TurnEndReason.Scratch : TurnEndReason.Foul,
                    BallInHand.Anywhere);
                break;
        }
    }

    protected override void OnBalls(TableEvent e)
    {
        for (var i = 0; i < e.Balls.Count; i++)
        {
            var ball = e.Balls[i];
            // With EarlyTenWins a 10 recorded here is one that was called. One that
            // only fell along with the called ball is spotted, so it is left out.
            var early = ball == MoneyBall && IsTenBall && !Options.EarlyTenWins && State.BallsOnTable.Count > 1;
            var spot = Spot is { } given
                && (given.Balls.Contains(ball) || State.BallsOnTable.Count <= given.Last);
            if (early && !spot) continue; // An early 10 is spotted and the shooter carries on.

            TakeBall(ball);
            AddToTurn(ball, 0);
            if (ball != MoneyBall && !spot) continue;

            if (i < e.Balls.Count - 1)
                throw Refuse("AfterTheWin", $"The {ball} ends the game, so nothing can follow it.");
            ShooterWins(e, TurnEndReason.RackCleared,
                ball == MoneyBall && !early ? RackEndReason.WinningBall : RackEndReason.SpotBall);
            return;
        }

        KeepTable();
    }

    protected override void OnRunOut(TableEvent e)
    {
        foreach (var ball in State.BallsOnTable.ToList())
        {
            TakeBall(ball);
            AddToTurn(ball, 0);
        }

        ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.WinningBall);
    }

    protected override void OnTurnOver(TableEvent e)
    {
        if (!IsTenBall && e.Balls.Count > 0)
            throw Refuse("BallsCount", "In 9-ball any ball made without a foul counts, so the turn goes on.");

        TakeDown(e);

        // 10-ball: a ball dropped but the called shot was missed, so the
        // other player decides who shoots.
        if (e.Balls.Count > 0)
            PassForChoice(e, EndedBy(e), BallInHand.None, TableChoice.Play, TableChoice.PassBack);
        else
            PassTable(e, EndedBy(e));
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        TakeDown(e);
        if (CountFoul(e)) ShooterLoses(e, RackEndReason.ThreeFouls);
        else PassTable(e, FoulReason(kind), BallInHand.Anywhere);
    }

    protected override void OnPushOut(TableEvent e)
    {
        TakeDown(e);
        PassForChoice(e, TurnEndReason.PushOut, BallInHand.None, TableChoice.Play, TableChoice.PassBack);
    }

    /// <summary>Balls that stay down without earning a shot. The winning ball is spotted.</summary>
    private void TakeDown(TableEvent e)
    {
        foreach (var ball in e.Balls.Where(b => b != MoneyBall)) TakeBall(ball);
    }
}

/// <summary>8-ball (WPA section 4).</summary>
internal sealed class EightBallScorer(RackSetup setup) : RackScorer(setup)
{
    private const int Eight = 8;

    private BallInHand AfterFoul =>
        Options.EightBallFoulsBehindHeadString ? BallInHand.BehindHeadString : BallInHand.Anywhere;

    private static BallGroup GroupOf(int ball) => ball < Eight ? BallGroup.Solids : BallGroup.Stripes;

    protected override void OnBreak(TableEvent e, BreakOutcome outcome)
    {
        var madeEight = e.Balls.Contains(Eight);
        foreach (var ball in e.Balls.Where(b => b != Eight))
        {
            TakeBall(ball);
            if (outcome == BreakOutcome.Legal) AddToTurn(ball, 0);
        }

        if (outcome == BreakOutcome.Illegal && e.Balls.Count > 0)
            throw Refuse("BallsOnIllegalBreak", "A break that pockets a ball is not an illegal break.");

        if (madeEight && outcome == BreakOutcome.Legal)
        {
            if (Options.EightOnBreak == EightOnBreak.Wins)
            {
                TakeBall(Eight);
                AddToTurn(Eight, 0);
                ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.WinningBall);
                return;
            }

            // The breaker decides, so the turn stays open.
            AskFor(AgainstGhost && !Options.NoBallInHandAfterBreak ? BallInHand.Anywhere : BallInHand.None,
                TableChoice.SpotAndPlay, TableChoice.RebreakSelf);
            return;
        }

        // Where the 8 on the break wins, the 8 with a scratch loses (owner, 2026-12-18,
        // as APA and most rooms play it). By the WPA the other player chooses instead.
        if (madeEight && outcome == BreakOutcome.Scratch && Options.EightOnBreak == EightOnBreak.Wins)
        {
            TakeBall(Eight);
            CountFoul(e);
            ShooterLoses(e, RackEndReason.EightLost);
            return;
        }

        if (AgainstGhost)
        {
            if (outcome is BreakOutcome.Scratch or BreakOutcome.Foul && Options.GhostWinsOnBreakScratch)
                ShooterLoses(e, RackEndReason.GhostWon);
            else
                KeepTable(Options.NoBallInHandAfterBreak ? BallInHand.None : BallInHand.Anywhere);
            return;
        }

        switch (outcome)
        {
            case BreakOutcome.Legal when e.Balls.Count > 0:
                KeepTable();
                break;
            case BreakOutcome.Legal:
                PassTable(e, TurnEndReason.Miss);
                break;
            case BreakOutcome.Illegal:
                PassForChoice(e, TurnEndReason.IllegalBreak, BallInHand.None,
                    TableChoice.Play, TableChoice.RebreakSelf, TableChoice.RebreakOther);
                break;
            default:
                var reason = outcome == BreakOutcome.Scratch ? TurnEndReason.Scratch : TurnEndReason.Foul;
                CountFoul(e);
                if (madeEight)
                    PassForChoice(e, reason, BallInHand.BehindHeadString,
                        TableChoice.SpotAndPlay, TableChoice.RebreakSelf);
                else
                    PassTable(e, reason, BallInHand.BehindHeadString);
                break;
        }
    }

    protected override void OnBalls(TableEvent e)
    {
        // The first ball listed is the called one, so it has to be the
        // shooter's. On an open table it decides the groups.
        var called = e.Balls[0];
        if (called != Eight && State.Groups[Shooter] is { } mine && GroupOf(called) != mine)
            throw Refuse("NotYourBall", $"The {called} belongs to the other player, so the turn is over.");

        for (var i = 0; i < e.Balls.Count; i++)
        {
            var ball = e.Balls[i];
            if (ball == Eight)
            {
                var mayShootEight = ShooterIsOnTheEight();
                TakeBall(Eight);
                if (!mayShootEight)
                {
                    ShooterLoses(e, RackEndReason.EightLost);
                    return;
                }

                AddToTurn(Eight, 0);
                if (i < e.Balls.Count - 1)
                    throw Refuse("AfterTheWin", "The 8 ends the game, so nothing can follow it.");
                ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.WinningBall);
                return;
            }

            if (State.Groups[Shooter] is null) TakeGroup(GroupOf(ball));
            TakeBall(ball);
            AddToTurn(ball, 0);
        }

        KeepTable();
    }

    protected override void OnRunOut(TableEvent e)
    {
        if (State.Groups[Shooter] is { } group)
        {
            foreach (var ball in State.BallsOnTable.Where(b => b != Eight && GroupOf(b) == group).ToList())
            {
                TakeBall(ball);
                AddToTurn(ball, 0);
            }
        }

        // On an open table nobody said which group was run, so only the 8 is
        // listed.
        TakeBall(Eight);
        AddToTurn(Eight, 0);
        ShooterWins(e, TurnEndReason.RackCleared, RackEndReason.WinningBall);
    }

    protected override void OnTurnOver(TableEvent e)
    {
        TakeDown(e);
        if (e.Balls.Contains(Eight)) ShooterLoses(e, RackEndReason.EightLost);
        else PassTable(e, EndedBy(e));
    }

    protected override void OnFoul(TableEvent e, FoulKind kind)
    {
        TakeDown(e);
        if (e.Balls.Contains(Eight)) ShooterLoses(e, RackEndReason.EightLost);
        else if (CountFoul(e)) ShooterLoses(e, RackEndReason.ThreeFouls);
        else PassTable(e, FoulReason(kind), AfterFoul);
    }

    private void TakeDown(TableEvent e)
    {
        foreach (var ball in e.Balls) TakeBall(ball);
    }

    private void TakeGroup(BallGroup group)
    {
        State.Groups[Shooter] = group;
        if (Setup.Seats == 2)
            State.Groups[Other] = group == BallGroup.Solids ? BallGroup.Stripes : BallGroup.Solids;
    }

    /// <summary>
    /// The shooter's group is gone. On an open table either group will do: the
    /// shooter may claim one that is already cleared (WPA 4.4).
    /// </summary>
    private bool ShooterIsOnTheEight()
    {
        bool Cleared(BallGroup g) => !State.BallsOnTable.Any(b => b != Eight && GroupOf(b) == g);
        return State.Groups[Shooter] is { } group
            ? Cleared(group)
            : Cleared(BallGroup.Solids) || Cleared(BallGroup.Stripes);
    }
}
