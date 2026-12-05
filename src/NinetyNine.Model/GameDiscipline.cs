namespace NinetyNine.Model;

/// <summary>
/// Identifies a distinct rating-bearing pool-game discipline. The
/// per-player rating system tracks an independent rating for each
/// discipline a player participates in; a player who's a 75 in
/// <see cref="Standard99"/> may be a 65 in <see cref="Efren99"/> (the
/// no-ball-in-hand variant is harder).
///
/// <para>
/// <b>Backing values are stable and must never be renumbered</b> — they are
/// persisted on rating records and (once the Rack/Turn aggregate is wired to
/// storage) on <see cref="Rack.Discipline"/>. Append only.
/// </para>
///
/// <para>
/// <b>Only <see cref="Standard99"/> and <see cref="Efren99"/> are playable
/// today.</b> The rest are declared so that <see cref="DisciplineRules"/> can
/// describe their scoring shape and the Rack/Turn aggregate can be validated
/// against real disciplines before any of them ship. Ask
/// <see cref="DisciplineRules.IsPlayable"/> rather than assuming every enum
/// member is offerable — enumerating this type to build UI or to fan out
/// ratings will surface disciplines nobody can play yet.
/// </para>
/// </summary>
public enum GameDiscipline
{
    /// <summary>
    /// NinetyNine standard rules: ball-in-hand placement after the
    /// break. The default scoring discipline; what most players play.
    /// </summary>
    Standard99 = 0,

    /// <summary>
    /// NinetyNine "Efren" variant: no ball-in-hand placement after
    /// the break — the player runs from where the cue ball stops.
    /// Same scoring math; harder. Named for Efren Reyes.
    /// </summary>
    Efren99 = 1,

    /// <summary>Eight-ball: pocket your group, then the 8. Rack-based, race to N.</summary>
    EightBall = 2,

    /// <summary>Nine-ball: rotation to the 9. Rack-based, race to N.</summary>
    NineBall = 3,

    /// <summary>Ten-ball: called-shot rotation to the 10. Rack-based, race to N.</summary>
    TenBall = 4,

    /// <summary>
    /// One-pocket: each player owns one corner pocket; first to a ball
    /// target (usually 8) wins the rack. Inning-based and heavily
    /// defensive — the discipline the Rack/Turn shape matters most for.
    /// </summary>
    OnePocket = 5,

    /// <summary>
    /// Straight pool (14.1 continuous): every ball scores one, racks
    /// replenish, play continues to a point target (100, 150). Runs
    /// span racks, so the scoring unit is the inning, not the rack.
    /// </summary>
    StraightPool = 6,

    /// <summary>Bank pool: every scoring shot must be banked. Rack- or point-based.</summary>
    BankPool = 7,

    /// <summary>Rotation: pocket in ascending order, ball number scores its own value.</summary>
    Rotation = 8,

    /// <summary>
    /// Snooker: 15 reds plus six colours, frame-based, point-scored.
    /// Included because its frame/point shape stresses the aggregate
    /// differently from every pool discipline above.
    /// </summary>
    Snooker = 9,

    /// <summary>
    /// Three-cushion billiards: no pockets, one point per successful
    /// carom. Point-target, inning-based. The furthest thing from 99
    /// this model has to accommodate.
    /// </summary>
    ThreeCushion = 10,
}
