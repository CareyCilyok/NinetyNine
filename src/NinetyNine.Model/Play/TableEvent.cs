namespace NinetyNine.Model;

/// <summary>What was recorded at the table. Stored by name: append, never rename.</summary>
public enum TableEventKind
{
    /// <summary>The break. <see cref="TableEvent.Break"/> says how it went.</summary>
    Break = 0,

    /// <summary>Balls legally pocketed; the shooter keeps the table. May cover several shots.</summary>
    Balls = 1,

    /// <summary>The shooter pocketed everything that was left and won or finished the rack.</summary>
    RunOut = 2,

    /// <summary>
    /// The turn ended without a foul. Balls listed here dropped without
    /// earning another shot: a wrong pocket in 10-ball, an opponent's ball in
    /// 8-ball, an uncalled ball in American Rotation.
    /// </summary>
    Miss = 3,

    /// <summary>An intentional safety ended the turn. Balls listed here dropped on it.</summary>
    Safety = 4,

    /// <summary>A foul ended the turn. Balls listed here dropped on it.</summary>
    Foul = 5,

    /// <summary>A push-out, straight after the break in 9- and 10-ball.</summary>
    PushOut = 6,

    /// <summary>The seat to act took one of <see cref="RackState.Choices"/>.</summary>
    Choice = 7,

    /// <summary>Nobody can make progress: the balls are racked again.</summary>
    Stalemate = 8,

    /// <summary><see cref="TableEvent.Seat"/> gave up the rack.</summary>
    Concede = 9,

    /// <summary>The players stopped. Only a game that is one long rack needs it, so that its score is kept.</summary>
    Stop = 10,
}

/// <summary>How a break went.</summary>
public enum BreakOutcome
{
    Legal = 0,

    /// <summary>No foul, but the break did not do enough, so the other side chooses.</summary>
    Illegal = 1,

    /// <summary>A foul other than a scratch. In straight pool, a breaking foul.</summary>
    Foul = 2,

    Scratch = 3,
}

/// <summary>Kinds of foul that change what happens next.</summary>
public enum FoulKind
{
    Standard = 0,

    /// <summary>Cue ball pocketed or off the table.</summary>
    Scratch = 1,
}

/// <summary>A decision the rules give to one side.</summary>
public enum TableChoice
{
    /// <summary>The chooser shoots, from the position as it is.</summary>
    Play = 0,

    /// <summary>The other side has to shoot.</summary>
    PassBack = 1,

    /// <summary>Rack again; the chooser breaks.</summary>
    RebreakSelf = 2,

    /// <summary>Rack again; the other side breaks.</summary>
    RebreakOther = 3,

    /// <summary>Spot the 8 that fell on the break, then the chooser shoots.</summary>
    SpotAndPlay = 4,

    /// <summary>Accept the break; the breaker carries on.</summary>
    LetStand = 5,
}

/// <summary>Where the incoming shooter may place the cue ball.</summary>
public enum BallInHand
{
    None = 0,
    BehindHeadString = 1,
    Anywhere = 2,
}

/// <summary>
/// One fact recorded at the table. A rack is an ordered list of these; every
/// score, turn and penalty is worked out from them by <see cref="RackEngine"/>.
///
/// <para>
/// An event never says who shot. The engine knows whose turn it is, and
/// storing it as well would allow the two to disagree.
/// </para>
/// </summary>
public sealed record TableEvent
{
    public TableEventKind Kind { get; init; }

    /// <summary>Ball numbers, in the order they fell, for games where the number matters.</summary>
    public List<int> Balls { get; init; } = [];

    /// <summary>How many balls, for games where any ball is as good as another.</summary>
    public int Count { get; init; }

    /// <summary>One Pocket: balls that went into the opponent's pocket.</summary>
    public int OpponentCount { get; init; }

    public BreakOutcome? Break { get; init; }

    public FoulKind? Foul { get; init; }

    /// <summary>
    /// The shooter was on two fouls and nobody warned them, so this foul
    /// cannot be the third.
    /// </summary>
    public bool Unwarned { get; init; }

    public TableChoice? Choice { get; init; }

    /// <summary>Who conceded, or who breaks after a stalemate.</summary>
    public int? Seat { get; init; }

    public DateTime At { get; init; } = DateTime.UtcNow;

    // Short forms, so calling code reads like a score sheet.

    public static TableEvent BreakShot(BreakOutcome outcome = BreakOutcome.Legal, params int[] balls) =>
        new() { Kind = TableEventKind.Break, Break = outcome, Balls = [.. balls] };

    public static TableEvent BreakCount(int count, BreakOutcome outcome = BreakOutcome.Legal, int opponent = 0) =>
        new() { Kind = TableEventKind.Break, Break = outcome, Count = count, OpponentCount = opponent };

    public static TableEvent Pocketed(params int[] balls) =>
        new() { Kind = TableEventKind.Balls, Balls = [.. balls] };

    public static TableEvent PocketedCount(int count, int opponent = 0) =>
        new() { Kind = TableEventKind.Balls, Count = count, OpponentCount = opponent };

    public static TableEvent RanOut() => new() { Kind = TableEventKind.RunOut };

    public static TableEvent Missed(params int[] balls) =>
        new() { Kind = TableEventKind.Miss, Balls = [.. balls] };

    public static TableEvent MissedCount(int opponent) =>
        new() { Kind = TableEventKind.Miss, OpponentCount = opponent };

    public static TableEvent Safe(params int[] balls) =>
        new() { Kind = TableEventKind.Safety, Balls = [.. balls] };

    public static TableEvent Fouled(FoulKind kind = FoulKind.Standard, params int[] balls) =>
        new() { Kind = TableEventKind.Foul, Foul = kind, Balls = [.. balls] };

    public static TableEvent Pushed(params int[] balls) =>
        new() { Kind = TableEventKind.PushOut, Balls = [.. balls] };

    public static TableEvent Chose(TableChoice choice) =>
        new() { Kind = TableEventKind.Choice, Choice = choice };

    public static TableEvent Rerack(int? breaker = null) =>
        new() { Kind = TableEventKind.Stalemate, Seat = breaker };

    public static TableEvent Stopped() => new() { Kind = TableEventKind.Stop };

    public static TableEvent Conceded(int seat) =>
        new() { Kind = TableEventKind.Concede, Seat = seat };
}
