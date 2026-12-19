namespace NinetyNine.Model;

/// <summary>What an 8 made on a legal break does.</summary>
public enum EightOnBreak
{
    /// <summary>WPA: the breaker spots it and plays on, or breaks again.</summary>
    BreakerChooses = 0,

    /// <summary>Common house and league rule: it wins the rack.</summary>
    Wins = 1,
}

/// <summary>
/// The rules a session is played by, where published rule sets differ. Stored
/// with the session, so changing a default never rewrites an old result. Start
/// from <see cref="RuleSet.DefaultOptions"/>.
/// </summary>
public sealed record SessionOptions
{
    /// <summary>The winner of a rack breaks the next. Otherwise the break alternates.</summary>
    public bool WinnerBreaks { get; init; }

    /// <summary>
    /// Only who won each rack is recorded: no balls, breaks or fouls (owner, 2026-12-18).
    /// Each rack is a concession by the loser. Not for games played to points.
    /// </summary>
    public bool JustTheScore { get; init; }

    /// <summary>Three fouls in a row carry the game's penalty.</summary>
    public bool ThreeFouls { get; init; } = true;

    public EightOnBreak EightOnBreak { get; init; }

    /// <summary>9-ball: a 9 made on a legal break wins. Otherwise it is spotted.</summary>
    public bool NineOnBreakWins { get; init; } = true;

    /// <summary>
    /// 10-ball: a called 10 wins at any time after the break, as CueSports
    /// International plays it. Otherwise it has to be the last ball, as the WPA
    /// plays it, and an early one is spotted. On the break it is spotted
    /// either way.
    /// </summary>
    public bool EarlyTenWins { get; init; }

    /// <summary>8-ball: ball in hand after a foul is behind the head string only.</summary>
    public bool EightBallFoulsBehindHeadString { get; init; }

    /// <summary>
    /// One Pocket and banks: owing this many balls loses the rack. Null means
    /// a player may owe any number. Independent of
    /// <see cref="OwedBallsCancel"/>: Derby City plays both, with 5.
    /// </summary>
    public int? OwedBallsLose { get; init; }

    /// <summary>
    /// One Pocket and banks: when both sides owe, the debts cancel ball for
    /// ball until one side owes nothing. Used to speed up play.
    /// </summary>
    public bool OwedBallsCancel { get; init; }

    /// <summary>One Pocket: a ball in the breaker's own pocket on the break means rack and break again.</summary>
    public bool RebreakOnOwnPocketBreak { get; init; }

    /// <summary>The ghost takes the rack when the player scratches on the break.</summary>
    public bool GhostWinsOnBreakScratch { get; init; }

    /// <summary>Against the ghost, the player shoots from where the cue ball stops after the break.</summary>
    public bool NoBallInHandAfterBreak { get; init; }
}
