namespace NinetyNine.Model;

/// <summary>
/// Why a player's visit to the table ended. This is the fact NinetyNine's
/// <see cref="Frame"/> has no room for, and the reason the existing shape
/// cannot express any other discipline: a frame records what was scored but
/// not how control changed hands, so "ran out" and "missed" and "played a
/// safe" are indistinguishable after the fact.
///
/// <para>
/// Several disciplines' headline statistics are counts of these — safety
/// percentage in one-pocket, break-and-run in rotation games, fouls per
/// inning almost everywhere.
/// </para>
/// </summary>
public enum TurnEndReason
{
    /// <summary>Still at the table; the turn has not ended.</summary>
    InProgress = 0,

    /// <summary>Missed a shot. The ordinary way a turn ends.</summary>
    Miss = 1,

    /// <summary>Played an intentional safety.</summary>
    Safety = 2,

    /// <summary>Fouled (bad hit, no rail, ball off table) without scratching.</summary>
    Foul = 3,

    /// <summary>Scratched the cue ball. Tracked separately from other fouls.</summary>
    Scratch = 4,

    /// <summary>Cleared the table or pocketed the winning ball — the turn ended by winning the rack.</summary>
    RackCleared = 5,

    /// <summary>Reached the discipline's point or ball target within the rack.</summary>
    TargetReached = 6,

    /// <summary>
    /// The rack ran out of object balls and needs re-racking with play
    /// continuing (straight pool). Not a miss — the shooter keeps the table.
    /// </summary>
    RackExhausted = 7,

    /// <summary>Conceded the rack or frame.</summary>
    Conceded = 8,

    // Stored by name: append, never rename.

    /// <summary>Pushed out after the break.</summary>
    PushOut = 9,

    /// <summary>The break did not meet the rules, without being a foul.</summary>
    IllegalBreak = 10,

    /// <summary>
    /// The turn lost the rack: an early 8, a third foul, or a ball that won it
    /// for the opponent.
    /// </summary>
    LostRack = 11,

    /// <summary>Cut short because the balls were racked again.</summary>
    Stalemate = 12,

    /// <summary>Cut short because the players stopped.</summary>
    Stopped = 13,
}

/// <summary>
/// One player's visit to the table inside a <see cref="Rack"/>.
///
/// <para>
/// A Turn is <b>attributed</b> — it belongs to a seat — while the
/// <see cref="Rack"/> that holds it is shared and ownerless. That split is
/// the whole point of the aggregate. NinetyNine's <see cref="Game"/> has a
/// single <see cref="Game.PlayerId"/> owner, which is right for NinetyNine
/// (two players keep two disjoint scorecards and compare totals) and wrong
/// for every discipline played on one shared rack.
/// </para>
///
/// <para>
/// Which of these fields carry meaning is discipline-dependent — ask
/// <see cref="DisciplineRules.Tracks"/> rather than assuming. A three-cushion
/// turn uses <see cref="Points"/> and nothing else; a one-pocket turn uses
/// <see cref="BallsPocketed"/>, <see cref="EndReason"/> and the foul flags.
/// </para>
/// </summary>
public sealed class Turn
{
    public Guid TurnId { get; set; } = Guid.NewGuid();

    public Guid RackId { get; set; }

    /// <summary>1-based order within the rack.</summary>
    public int TurnNumber { get; set; }

    /// <summary>
    /// Seat index into the owning match's roster. Seat rather than player id
    /// so a turn stays meaningful when the same person appears in a match
    /// twice (scotch doubles) or plays as a guest without an account.
    /// </summary>
    public int Seat { get; set; }

    /// <summary>
    /// The player who shot this turn, when they have an account.
    /// Null for a guest seat.
    /// </summary>
    public Guid? PlayerId { get; set; }

    /// <summary>True when this turn began with the break.</summary>
    public bool IsBreak { get; set; }

    /// <summary>
    /// Object balls pocketed during this turn. Ball numbers, not counts —
    /// which ball went down matters in rotation, one-pocket and 8-ball.
    /// </summary>
    public List<int> BallsPocketed { get; set; } = [];

    /// <summary>
    /// Points scored this turn. For disciplines where balls do not map 1:1
    /// to points this is authoritative and <see cref="BallsPocketed"/> is
    /// supporting detail; NinetyNine's 9-ball-scores-2 rule is exactly that
    /// case, and three-cushion has no balls to record at all.
    ///
    /// <para>
    /// <b>Signed.</b> A straight-pool foul is −1 and a third consecutive foul
    /// is −16 (the foul, then fifteen more); one-pocket and bank pool spot a ball back on a foul, which can
    /// leave a turn net-negative and can leave a player owing balls. A
    /// non-negative guard here made those disciplines unscoreable outright.
    /// </para>
    /// </summary>
    public int Points { get; set; }

    /// <summary>
    /// Straight pool: balls in a row this turn. Unlike <see cref="Points"/> a
    /// foul takes nothing off it, so it is what a high run is read from.
    /// </summary>
    public int Run { get; set; }

    /// <summary>Bonus for pocketing on the break, where the discipline awards one.</summary>
    public int BreakBonus { get; set; }

    /// <summary>Fouls committed during this turn.</summary>
    public int Fouls { get; set; }

    public TurnEndReason EndReason { get; set; } = TurnEndReason.InProgress;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }

    /// <summary>Total credited to this turn: points plus any break bonus.</summary>
    public int TotalScore => Points + BreakBonus;

    public bool IsComplete => EndReason != TurnEndReason.InProgress;

    /// <summary>
    /// True when the shooter kept the table rather than surrendering it —
    /// used by run-length and break-and-run statistics.
    /// </summary>
    public bool RetainedTable =>
        EndReason is TurnEndReason.RackCleared
                  or TurnEndReason.TargetReached
                  or TurnEndReason.RackExhausted;

    /// <summary>
    /// Validates the invariants that hold for every discipline. Per-discipline
    /// limits (NinetyNine's 0-10 ball points, snooker's break maximum) belong
    /// with the discipline's own scorer, not here.
    ///
    /// <para>
    /// Two rules that look universal are deliberately absent, because each one
    /// silently excluded a real discipline:
    /// </para>
    /// <list type="bullet">
    ///   <item><b>Points may be negative.</b> Straight pool fouls are −1, and
    ///   a third consecutive foul is −16.</item>
    ///   <item><b>Balls pocketed may repeat.</b> Snooker's fifteen reds are
    ///   interchangeable, so a three-red visit is a legitimate [1, 1, 1]. A
    ///   distinctness rule is correct for 8-, 9- and 10-ball and belongs in
    ///   those scorers.</item>
    /// </list>
    /// </summary>
    public bool ValidateTurn()
    {
        if (TurnNumber < 1) return false;
        if (Seat < 0) return false;
        if (BreakBonus < 0) return false;
        if (Run < 0) return false;
        if (Fouls < 0) return false;
        if (BreakBonus > 0 && !IsBreak) return false;
        if (BallsPocketed.Any(b => b < 1)) return false;
        if (IsComplete && EndedAt is null) return false;
        return true;
    }
}
