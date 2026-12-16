namespace NinetyNine.Model;

/// <summary>
/// The flow every game shares: who is at the table, when a turn starts and
/// ends, fouls in a row, choices, and how a rack is won. Each game supplies
/// what a break, a ball and a foul mean.
/// </summary>
internal abstract class RackScorer
{
    protected RackScorer(RackSetup setup)
    {
        Setup = setup;
        Rules = RuleSet.For(setup.Discipline);
        State = new RackState(setup.Seats);
        RackTheBalls(setup.BreakingSeat);
    }

    public RackState State { get; }
    protected RackSetup Setup { get; }
    protected RuleSet Rules { get; }
    protected SessionOptions Options => Setup.Options;

    protected int Shooter => State.SeatToAct;
    protected int Other => (Shooter + 1) % Setup.Seats;
    protected bool AgainstGhost => Setup.GhostSeat is not null;

    public static RackScorer Create(RackSetup setup)
    {
        if (setup.Seats is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(setup), "A rack is played by one side or two.");
        if (setup.BreakingSeat < 0 || setup.BreakingSeat >= setup.Seats)
            throw new ArgumentOutOfRangeException(nameof(setup), "The breaking seat is not at the table.");
        if (setup.GhostSeat is { } ghost
            && (!RuleSet.For(setup.Discipline).AllowsGhost || setup.Seats != 2 || ghost == setup.BreakingSeat))
            throw new ArgumentException("The ghost needs a game that allows it, and never breaks.", nameof(setup));

        return setup.Discipline switch
        {
            GameDiscipline.EightBall => new EightBallScorer(setup),
            GameDiscipline.NineBall or GameDiscipline.TenBall => new MoneyBallScorer(setup),
            GameDiscipline.OnePocket => new OnePocketScorer(setup),
            GameDiscipline.NineBallBanks or GameDiscipline.BankPool => new BanksScorer(setup),
            GameDiscipline.StraightPool => new StraightPoolScorer(setup),
            GameDiscipline.Rotation => new RotationScorer(setup),
            GameDiscipline.AmericanRotation => new AmericanRotationScorer(setup),
            _ => throw new ArgumentOutOfRangeException(nameof(setup), setup.Discipline, "No scorer for this game."),
        };
    }

    public void Apply(TableEvent e)
    {
        if (State.IsOver) throw Refuse("RackOver", "This rack is finished.");
        State.JustCancelled = 0;

        switch (e.Kind)
        {
            case TableEventKind.Concede:
                Concede(e);
                return;
            case TableEventKind.Stalemate:
                EndTurn(TurnEndReason.Stalemate, e, onlyIfOpen: true);
                OnStalemate(e.Seat ?? Setup.BreakingSeat);
                return;
            case TableEventKind.Choice:
                Choose(e);
                return;
            case TableEventKind.Stop:
                // Elsewhere an unfinished rack has no score worth keeping.
                if (!Rules.IsOneLongRack) throw Refuse("NotSupported", "Stop between racks in this game.");
                EndTurn(TurnEndReason.Stopped, e, onlyIfOpen: true);
                Finish(null, RackEndReason.Stopped);
                return;
        }

        if (State.Phase == RackPhase.Choosing)
            throw Refuse("ChoiceNeeded", "A choice has to be made before the next shot.");
        if (State.Phase == RackPhase.Break != (e.Kind == TableEventKind.Break))
            throw Refuse("OutOfOrder", State.Phase == RackPhase.Break
                ? "The rack has not been broken yet."
                : "The rack has already been broken.");

        CheckBalls(e);
        OpenTurn(e);

        var pushOutWasAvailable = State.PushOutAvailable;
        State.PushOutAvailable = false;
        State.BallInHand = BallInHand.None;

        switch (e.Kind)
        {
            case TableEventKind.Break:
                OnBreak(e, e.Break ?? throw Refuse("BreakOutcomeNeeded", "Say how the break went."));
                break;
            case TableEventKind.Balls:
                if (e.Balls.Count + e.Count == 0)
                    throw Refuse("NoBalls", "Say which balls went down.");
                State.ConsecutiveFouls[Shooter] = 0;
                OnBalls(e);
                break;
            case TableEventKind.RunOut:
                State.ConsecutiveFouls[Shooter] = 0;
                OnRunOut(e);
                break;
            case TableEventKind.Miss:
            case TableEventKind.Safety:
                State.ConsecutiveFouls[Shooter] = 0;
                OnTurnOver(e);
                break;
            case TableEventKind.Foul:
                OnFoul(e, e.Foul ?? FoulKind.Standard);
                break;
            case TableEventKind.PushOut:
                if (!pushOutWasAvailable)
                    throw Refuse("NoPushOut", "A push-out is only allowed on the shot after a legal break.");
                OnPushOut(e);
                break;
            default:
                throw Refuse("NotSupported", "That cannot be recorded here.");
        }
    }

    // What each game decides.

    protected abstract void OnBreak(TableEvent e, BreakOutcome outcome);
    protected abstract void OnBalls(TableEvent e);
    protected abstract void OnFoul(TableEvent e, FoulKind kind);

    /// <summary>A miss or a safety.</summary>
    protected virtual void OnTurnOver(TableEvent e) => PassTable(e, EndedBy(e));

    protected virtual void OnRunOut(TableEvent e) =>
        throw Refuse("NotSupported", "A run-out cannot be recorded in this game.");

    protected virtual void OnPushOut(TableEvent e) =>
        throw Refuse("NoPushOut", "There is no push-out in this game.");

    protected virtual void OnStalemate(int breaker)
    {
        Array.Clear(State.ConsecutiveFouls);
        RackTheBalls(breaker);
    }

    /// <summary>What <see cref="TableChoice.Play"/> and the other choices do beyond moving the table.</summary>
    protected virtual void OnChoice(TableChoice choice) { }

    // Shared pieces.

    protected static RackRuleException Refuse(string code, string message) => new(code, message);

    protected Turn CurrentTurn => State.Turns[^1];

    protected static TurnEndReason EndedBy(TableEvent e) =>
        e.Kind == TableEventKind.Safety ? TurnEndReason.Safety : TurnEndReason.Miss;

    protected void RackTheBalls(int breaker)
    {
        State.BallsOnTable.Clear();
        if (Rules.NumbersMatter)
            State.BallsOnTable.UnionWith(Enumerable.Range(1, Rules.BallsRacked));
        State.CountOnTable = Rules.BallsRacked;
        Array.Clear(State.Groups);
        State.Phase = RackPhase.Break;
        State.SeatToAct = breaker;
        State.BreakingSeat = breaker;
        State.BallInHand = BallInHand.BehindHeadString;
        State.PushOutAvailable = false;
        State.Choices = [];
    }

    /// <summary>Takes a numbered ball off the table.</summary>
    protected void TakeBall(int ball)
    {
        State.BallsOnTable.Remove(ball);
        State.CountOnTable = State.BallsOnTable.Count;
    }

    protected void AddToTurn(int ball, int points)
    {
        CurrentTurn.BallsPocketed.Add(ball);
        CurrentTurn.Points += points;
    }

    /// <summary>The shooter stays at the table.</summary>
    protected void KeepTable(BallInHand ballInHand = BallInHand.None)
    {
        State.Phase = RackPhase.Shooting;
        State.BallInHand = ballInHand;
    }

    /// <summary>
    /// The turn is over. Against the ghost that loses the rack; alone, the same
    /// player starts a new turn.
    /// </summary>
    protected void PassTable(TableEvent e, TurnEndReason reason, BallInHand ballInHand = BallInHand.None)
    {
        EndTurn(reason, e);
        if (Setup.GhostSeat is { } ghost)
        {
            Finish(ghost, RackEndReason.GhostWon);
            return;
        }

        State.SeatToAct = Other;
        KeepTable(ballInHand);
    }

    /// <summary>The turn is over and the other side decides what happens.</summary>
    protected void PassForChoice(
        TableEvent e, TurnEndReason reason, BallInHand ballInHand, params TableChoice[] choices)
    {
        if (AgainstGhost || Setup.Seats == 1)
        {
            PassTable(e, reason, ballInHand);
            return;
        }

        EndTurn(reason, e);
        State.SeatToAct = Other;
        AskFor(ballInHand, choices);
    }

    protected void AskFor(BallInHand ballInHand, params TableChoice[] choices)
    {
        State.Phase = RackPhase.Choosing;
        State.Choices = choices;
        State.BallInHand = ballInHand;
    }

    /// <summary>
    /// Counts a foul against the shooter. Returns true when it was the third in
    /// a row and the rule applies.
    /// </summary>
    protected bool CountFoul(TableEvent e)
    {
        CurrentTurn.Fouls++;
        var count = State.ConsecutiveFouls[Shooter] + 1;

        // WPA 3.13: without a warning, a third foul only counts as the second.
        if (count >= 3 && e.Unwarned) count = 2;
        State.ConsecutiveFouls[Shooter] = count;
        return count >= 3 && Options.ThreeFouls;
    }

    protected static TurnEndReason FoulReason(FoulKind kind) =>
        kind == FoulKind.Scratch ? TurnEndReason.Scratch : TurnEndReason.Foul;

    protected void ShooterWins(TableEvent e, TurnEndReason reason, RackEndReason rackReason)
    {
        EndTurn(reason, e);
        Finish(Shooter, rackReason);
    }

    protected void ShooterLoses(TableEvent e, RackEndReason rackReason)
    {
        EndTurn(TurnEndReason.LostRack, e);
        Finish(Setup.GhostSeat ?? (Setup.Seats == 1 ? null : Other), rackReason);
    }

    protected void Finish(int? winner, RackEndReason reason)
    {
        State.Phase = RackPhase.Over;
        State.WinningSeat = winner;
        State.EndReason = reason;
        State.Choices = [];
        State.BallInHand = BallInHand.None;
    }

    protected void EndTurn(TurnEndReason reason, TableEvent e, bool onlyIfOpen = false)
    {
        if (State.Turns.Count == 0 || State.Turns[^1].IsComplete)
        {
            if (onlyIfOpen) return;
            throw new InvalidOperationException("There is no open turn to end.");
        }

        CurrentTurn.EndReason = reason;
        CurrentTurn.EndedAt = e.At;
    }

    /// <summary>The shooter breaks again in the same turn, so what fell no longer counts.</summary>
    protected void VoidOpenTurn()
    {
        if (State.Turns.Count == 0 || CurrentTurn.IsComplete) return;
        CurrentTurn.BallsPocketed.Clear();
        CurrentTurn.Points = 0;
    }

    private void OpenTurn(TableEvent e)
    {
        if (State.Turns.Count > 0 && !State.Turns[^1].IsComplete) return;
        State.Turns.Add(new Turn
        {
            TurnNumber = State.Turns.Count + 1,
            Seat = Shooter,
            IsBreak = e.Kind == TableEventKind.Break,
            StartedAt = e.At,
        });
    }

    private void CheckBalls(TableEvent e)
    {
        if (e.Count < 0 || e.OpponentCount < 0)
            throw Refuse("BadCount", "A ball count cannot be negative.");

        if (Rules.NumbersMatter)
        {
            if (e.Count > 0 || e.OpponentCount > 0)
                throw Refuse("NumbersNeeded", "This game needs the ball numbers.");
            if (e.Balls.Distinct().Count() != e.Balls.Count)
                throw Refuse("BallTwice", "The same ball is listed twice.");
            foreach (var ball in e.Balls)
                if (!State.BallsOnTable.Contains(ball))
                    throw Refuse("BallNotOnTable", $"The {ball} is not on the table.");
        }
        else if (e.Balls.Count > 0)
        {
            throw Refuse("CountNeeded", "This game counts balls; their numbers do not matter.");
        }
    }

    private void Choose(TableEvent e)
    {
        if (State.Phase != RackPhase.Choosing)
            throw Refuse("NothingToChoose", "There is nothing to choose here.");
        if (e.Choice is not { } choice || !State.Choices.Contains(choice))
            throw Refuse("NotAChoice", "That is not one of the choices.");

        var chooser = State.SeatToAct;
        var other = Other;
        var ballInHand = State.BallInHand;
        State.Choices = [];
        OnChoice(choice);
        if (State.IsOver) return;

        switch (choice)
        {
            case TableChoice.RebreakSelf:
                VoidOpenTurn();
                RackTheBalls(chooser);
                return;
            case TableChoice.RebreakOther:
                RackTheBalls(other);
                return;
            case TableChoice.PassBack or TableChoice.LetStand:
                State.SeatToAct = other;
                break;
        }

        KeepTable(ballInHand);
    }

    private void Concede(TableEvent e)
    {
        if (e.Seat is not { } seat || seat < 0 || seat >= Setup.Seats)
            throw Refuse("SeatNeeded", "Say who conceded.");
        EndTurn(TurnEndReason.Conceded, e, onlyIfOpen: true);
        Finish(Setup.Seats == 1 ? null : (seat + 1) % 2, RackEndReason.Conceded);
    }
}
