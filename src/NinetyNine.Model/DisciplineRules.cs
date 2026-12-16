namespace NinetyNine.Model;

/// <summary>
/// The unit of play that a discipline's score is accumulated in.
/// </summary>
public enum ScoringUnit
{
    /// <summary>
    /// A rack decides the score directly — you win it or you don't
    /// (8-ball, 9-ball, 10-ball, one-pocket, banks, rotation). Match score is racks won.
    /// </summary>
    Rack = 0,

    /// <summary>
    /// Points accumulate across innings and racks replenish underneath
    /// (straight pool, American Rotation, three-cushion). The rack boundary is bookkeeping,
    /// not scoring.
    /// </summary>
    Inning = 1,

    /// <summary>
    /// A frame is point-scored internally and won by whoever has more
    /// when it ends (snooker). NinetyNine uses frames as nine single-inning
    /// scoring slots: the game is compared, not the frame.
    /// </summary>
    Frame = 2,
}

/// <summary>
/// How a single rack is decided.
/// </summary>
public enum RackResolution
{
    /// <summary>
    /// Legally pocketing one ball wins the rack. Pocketing it at the wrong time
    /// may lose the rack (8-ball) or put the ball back (10-ball).
    /// </summary>
    WinningBall = 0,

    /// <summary>First to a ball or point target within the rack (one-pocket's 8, banks' 5 or 8, rotation's 61).</summary>
    TargetWithinRack = 1,

    /// <summary>Highest points when the unit ends (NinetyNine, snooker).</summary>
    HighestScore = 2,

    /// <summary>The rack has no winner of its own; it only feeds a running point total (straight pool).</summary>
    NoRackWinner = 3,
}

/// <summary>
/// Per-turn facts a discipline needs recorded. Flags, because most
/// disciplines need several and no discipline needs all of them.
///
/// <para>
/// This exists to keep discipline knowledge out of the scoring UI. A
/// screen asks what this discipline records and renders those controls,
/// instead of hard-coding NinetyNine's break-bonus-plus-ball-count pair
/// and then growing a switch per discipline.
/// </para>
/// </summary>
[Flags]
public enum TurnRecording
{
    None = 0,

    /// <summary>Which object balls went down this turn.</summary>
    BallsPocketed = 1 << 0,

    /// <summary>A bonus or flag for pocketing on the break (NinetyNine's break bonus).</summary>
    BreakBonus = 1 << 1,

    /// <summary>Fouls, needed wherever they carry a scoring penalty.</summary>
    Fouls = 1 << 2,

    /// <summary>Intentional safeties — the core statistic in one-pocket and straight pool.</summary>
    Safeties = 1 << 3,

    /// <summary>Innings, where the discipline's rate stats are per-inning.</summary>
    Innings = 1 << 4,

    /// <summary>Cue-ball scratches, separately from other fouls.</summary>
    Scratches = 1 << 5,

    /// <summary>Points scored directly, where balls do not map 1:1 to points.</summary>
    Points = 1 << 6,

    /// <summary>Break-and-run, tracked as its own achievement in rotation games.</summary>
    BreakAndRun = 1 << 7,
}

/// <summary>
/// The scoring shape of one <see cref="GameDiscipline"/> — the single place
/// that knows how a discipline is played.
///
/// <para>
/// <b>Why this exists.</b> NinetyNine's stored shape is nine frames of
/// break-bonus-plus-ball-count, with <see cref="Game.PlayerId"/> a single
/// owner. That is correct for NinetyNine, which is genuinely competitive
/// solitaire — two people playing each other keep two disjoint scorecards and
/// compare at the end. It is wrong for every other discipline here, all of
/// which turn on a shared rack that players alternate control of: you cannot
/// split a one-pocket game into "his" and "mine".
/// </para>
///
/// <para>
/// So the generalisation is not a <c>Discipline</c> field on <c>Game</c>. It
/// is <see cref="Rack"/> (shared, ownerless) holding ordered <see cref="Turn"/>s
/// (attributed, each with an end reason), with NinetyNine as the degenerate
/// case: nine racks, one turn each, one player. This table is what lets the
/// same aggregate serve both without a discipline switch in the scoring code.
/// </para>
/// </summary>
public sealed record DisciplineRules(
    GameDiscipline Discipline,
    string DisplayName,
    ScoringUnit ScoringUnit,
    RackResolution RackResolution,
    TurnRecording Records,
    int? RacksPerGame,
    int? DefaultPointTarget,
    bool UsesCallShot,
    bool IsPlayable)
{
    /// <summary>
    /// True when each rack holds exactly one turn by one seat, ending at the
    /// first miss or foul.
    /// NinetyNine is the only such discipline here.
    /// </summary>
    public bool IsSingleTurnPerRack => RacksPerGame is not null && ScoringUnit == ScoringUnit.Frame;

    private static readonly IReadOnlyDictionary<GameDiscipline, DisciplineRules> All =
        new Dictionary<GameDiscipline, DisciplineRules>
        {
            [GameDiscipline.Standard99] = new(
                GameDiscipline.Standard99, "Standard 99",
                ScoringUnit.Frame, RackResolution.HighestScore,
                TurnRecording.Points | TurnRecording.BallsPocketed
                    | TurnRecording.BreakBonus | TurnRecording.Scratches,
                RacksPerGame: 9, DefaultPointTarget: null,
                UsesCallShot: false, IsPlayable: true),

            [GameDiscipline.Efren99] = new(
                GameDiscipline.Efren99, "Efren 99",
                ScoringUnit.Frame, RackResolution.HighestScore,
                TurnRecording.Points | TurnRecording.BallsPocketed
                    | TurnRecording.BreakBonus | TurnRecording.Scratches,
                RacksPerGame: 9, DefaultPointTarget: null,
                UsesCallShot: false, IsPlayable: true),

            [GameDiscipline.EightBall] = new(
                GameDiscipline.EightBall, "8-ball",
                ScoringUnit.Rack, RackResolution.WinningBall,
                TurnRecording.BallsPocketed | TurnRecording.Fouls | TurnRecording.Safeties
                    | TurnRecording.Innings | TurnRecording.Scratches | TurnRecording.BreakAndRun,
                RacksPerGame: null, DefaultPointTarget: null,
                UsesCallShot: true, IsPlayable: false),

            [GameDiscipline.NineBall] = new(
                GameDiscipline.NineBall, "9-ball",
                ScoringUnit.Rack, RackResolution.WinningBall,
                TurnRecording.BallsPocketed | TurnRecording.Fouls | TurnRecording.Safeties
                    | TurnRecording.Innings | TurnRecording.Scratches | TurnRecording.BreakAndRun,
                RacksPerGame: null, DefaultPointTarget: null,
                UsesCallShot: false, IsPlayable: false),

            [GameDiscipline.TenBall] = new(
                GameDiscipline.TenBall, "10-ball",
                ScoringUnit.Rack, RackResolution.WinningBall,
                TurnRecording.BallsPocketed | TurnRecording.Fouls | TurnRecording.Safeties
                    | TurnRecording.Innings | TurnRecording.Scratches | TurnRecording.BreakAndRun,
                RacksPerGame: null, DefaultPointTarget: null,
                UsesCallShot: true, IsPlayable: false),

            [GameDiscipline.OnePocket] = new(
                GameDiscipline.OnePocket, "One Pocket",
                ScoringUnit.Rack, RackResolution.TargetWithinRack,
                TurnRecording.BallsPocketed | TurnRecording.Points | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings
                    | TurnRecording.Scratches | TurnRecording.BreakAndRun,
                RacksPerGame: null, DefaultPointTarget: 8,
                UsesCallShot: false, IsPlayable: false),

            [GameDiscipline.StraightPool] = new(
                GameDiscipline.StraightPool, "Straight pool (14.1)",
                ScoringUnit.Inning, RackResolution.NoRackWinner,
                TurnRecording.Points | TurnRecording.BallsPocketed | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings
                    | TurnRecording.Scratches,
                RacksPerGame: null, DefaultPointTarget: 100,
                UsesCallShot: true, IsPlayable: false),

            [GameDiscipline.BankPool] = new(
                GameDiscipline.BankPool, "Full-rack banks",
                ScoringUnit.Rack, RackResolution.TargetWithinRack,
                TurnRecording.BallsPocketed | TurnRecording.Points | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings | TurnRecording.Scratches,
                RacksPerGame: null, DefaultPointTarget: 8,
                UsesCallShot: true, IsPlayable: false),

            [GameDiscipline.Rotation] = new(
                GameDiscipline.Rotation, "Rotation (61)",
                ScoringUnit.Rack, RackResolution.TargetWithinRack,
                TurnRecording.BallsPocketed | TurnRecording.Points | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings | TurnRecording.Scratches,
                RacksPerGame: null, DefaultPointTarget: 61,
                UsesCallShot: false, IsPlayable: false),

            [GameDiscipline.Snooker] = new(
                GameDiscipline.Snooker, "Snooker",
                ScoringUnit.Frame, RackResolution.HighestScore,
                TurnRecording.Points | TurnRecording.BallsPocketed | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings,
                RacksPerGame: null, DefaultPointTarget: null,
                UsesCallShot: false, IsPlayable: false),

            [GameDiscipline.ThreeCushion] = new(
                GameDiscipline.ThreeCushion, "Three-cushion",
                ScoringUnit.Inning, RackResolution.NoRackWinner,
                TurnRecording.Points | TurnRecording.Innings,
                RacksPerGame: null, DefaultPointTarget: 25,
                UsesCallShot: false, IsPlayable: false),

            [GameDiscipline.AmericanRotation] = new(
                GameDiscipline.AmericanRotation, "American Rotation",
                ScoringUnit.Inning, RackResolution.NoRackWinner,
                TurnRecording.BallsPocketed | TurnRecording.Points | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings | TurnRecording.Scratches,
                RacksPerGame: null, DefaultPointTarget: 100,
                UsesCallShot: true, IsPlayable: false),

            [GameDiscipline.NineBallBanks] = new(
                GameDiscipline.NineBallBanks, "9-Ball Banks",
                ScoringUnit.Rack, RackResolution.TargetWithinRack,
                TurnRecording.BallsPocketed | TurnRecording.Points | TurnRecording.Fouls
                    | TurnRecording.Safeties | TurnRecording.Innings | TurnRecording.Scratches,
                RacksPerGame: null, DefaultPointTarget: 5,
                UsesCallShot: true, IsPlayable: false),
        };

    /// <summary>Rules for one discipline. Every enum member has an entry.</summary>
    public static DisciplineRules For(GameDiscipline discipline) => All[discipline];

    /// <summary>
    /// Disciplines a player can actually start today. Use this to build
    /// pickers and to fan out ratings — enumerating <see cref="GameDiscipline"/>
    /// directly surfaces disciplines that are declared but not implemented.
    /// </summary>
    public static IReadOnlyList<GameDiscipline> Playable { get; } =
        All.Values.Where(r => r.IsPlayable).Select(r => r.Discipline).ToList();

    /// <summary>Every declared discipline, playable or not.</summary>
    public static IReadOnlyCollection<DisciplineRules> AllRules => All.Values.ToList();

    /// <summary>True when this discipline records the given fact per turn.</summary>
    public bool Tracks(TurnRecording fact) => (Records & fact) == fact;
}
