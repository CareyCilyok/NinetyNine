namespace NinetyNine.Model;

/// <summary>What the rack is waiting for.</summary>
public enum RackPhase
{
    Break = 0,
    Shooting = 1,

    /// <summary>The seat to act picks one of <see cref="RackState.Choices"/>.</summary>
    Choosing = 2,

    Over = 3,
}

/// <summary>Why a rack ended. Stored by name: append, never rename.</summary>
public enum RackEndReason
{
    /// <summary>The winning ball went down legally.</summary>
    WinningBall = 0,

    /// <summary>A side reached its target.</summary>
    TargetReached = 1,

    /// <summary>The table was cleared and the rack has no winner of its own.</summary>
    Cleared = 2,

    /// <summary>8-ball: the 8 went down early, on a foul, or in the wrong pocket.</summary>
    EightLost = 3,

    ThreeFouls = 4,

    /// <summary>One Pocket and banks: the loser owed too many balls.</summary>
    OwedTooMany = 5,

    Conceded = 6,

    /// <summary>The player did not run out against the ghost.</summary>
    GhostWon = 7,

    /// <summary>9-ball and 10-ball: a ball the winner had been spotted went down.</summary>
    SpotBall = 8,

    /// <summary>The players stopped before anybody won.</summary>
    Stopped = 9,
}

/// <summary>What the engine needs to know before the first shot of a rack.</summary>
public sealed record RackSetup
{
    public required GameDiscipline Discipline { get; init; }
    public SessionOptions Options { get; init; } = new();

    /// <summary>One side for solo play, otherwise two.</summary>
    public int Seats { get; init; } = 2;

    /// <summary>The seat that wins any rack the player fails to run.</summary>
    public int? GhostSeat { get; init; }

    public int BreakingSeat { get; init; }

    /// <summary>Target inside this rack for each seat, such as 9 and 7 in One Pocket.</summary>
    public IReadOnlyList<int?> RackTargets { get; init; } = [];

    /// <summary>Extra winning balls each seat was given.</summary>
    public IReadOnlyList<SpotBalls?> Spots { get; init; } = [];

    /// <summary>Points each seat brought into this rack, where points carry over.</summary>
    public IReadOnlyList<int> CarriedPoints { get; init; } = [];

    /// <summary>Points that win the session for each seat, where points carry over.</summary>
    public IReadOnlyList<int?> PointTargets { get; init; } = [];
}

/// <summary>
/// Everything that follows from the events recorded so far. Built by
/// <see cref="RackEngine"/> and never stored.
/// </summary>
public sealed class RackState
{
    internal RackState(int seats)
    {
        Scores = new int[seats];
        ConsecutiveFouls = new int[seats];
        Groups = new BallGroup?[seats];
    }

    public RackPhase Phase { get; internal set; } = RackPhase.Break;

    /// <summary>The seat that shoots, breaks or chooses next.</summary>
    public int SeatToAct { get; internal set; }

    public IReadOnlyList<TableChoice> Choices { get; internal set; } = [];
    public BallInHand BallInHand { get; internal set; }

    /// <summary>
    /// Points in this rack, by seat. Below zero in One Pocket and banks means
    /// balls owed. All zero in games that are only won or lost.
    /// </summary>
    public int[] Scores { get; }

    public int[] ConsecutiveFouls { get; }

    /// <summary>8-ball: which group each seat has, once the table is no longer open.</summary>
    public BallGroup?[] Groups { get; }

    /// <summary>Numbers still on the table, where the number matters.</summary>
    public SortedSet<int> BallsOnTable { get; } = [];

    /// <summary>How many object balls are on the table.</summary>
    public int CountOnTable { get; internal set; }

    public bool PushOutAvailable { get; internal set; }

    /// <summary>How many owed balls the last event cancelled on each side.</summary>
    public int JustCancelled { get; internal set; }

    /// <summary>
    /// American Rotation: points that fell on a missed call or a safety. They
    /// go to whoever takes the next shot.
    /// </summary>
    public int PointsWaiting { get; internal set; }

    /// <summary>The seat whose break stood.</summary>
    public int BreakingSeat { get; internal set; }

    public int? WinningSeat { get; internal set; }
    public RackEndReason? EndReason { get; internal set; }
    public bool IsOver => Phase == RackPhase.Over;

    public List<Turn> Turns { get; } = [];
}

/// <summary>The two groups in 8-ball.</summary>
public enum BallGroup
{
    Solids = 0,
    Stripes = 1,
}

/// <summary>Why an event could not be recorded.</summary>
/// <param name="Code">Stable code for a screen to switch on.</param>
/// <param name="Message">Plain English fallback.</param>
public sealed record RackProblem(string Code, string Message);

/// <summary>The result of replaying a rack.</summary>
/// <param name="State">The state after the last event that could be applied.</param>
/// <param name="FailedAt">Index of the event that could not be applied, if any.</param>
/// <param name="Problem">Why it could not be applied.</param>
public sealed record RackReplay(RackState State, int? FailedAt = null, RackProblem? Problem = null)
{
    public bool Succeeded => Problem is null;
}
