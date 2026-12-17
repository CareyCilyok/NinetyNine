namespace NinetyNine.Model;

/// <summary>
/// What a player enters for one frame at the table: which balls went in,
/// whether a ball dropped on the break, and whether the break was a scratch.
/// The scoring screen builds one of these and the model derives the points,
/// so the "9 counts double" rule lives in exactly one place.
/// </summary>
/// <param name="BreakBonus">A ball was legally pocketed on the break (worth 1).</param>
/// <param name="BallsPocketed">Ball numbers (1–9) pocketed in the frame.</param>
/// <param name="BreakScratch">
/// The break was a scratch. In a standard game that forfeits the break bonus
/// and nothing else; in an Efren game the frame is over at zero.
/// </param>
/// <param name="BallsOnBreak">
/// How many balls went down on the break (3 means three or more), or null when
/// that is not known. It never changes the score.
/// </param>
public sealed record FrameEntry(
    bool BreakBonus,
    IReadOnlyCollection<int> BallsPocketed,
    bool BreakScratch = false,
    int? BallsOnBreak = null)
{
    /// <summary>An empty frame: nothing pocketed, no bonus.</summary>
    public static FrameEntry Empty { get; } = new(false, []);

    /// <summary>
    /// Points for a set of pocketed balls: 1 each, except the 9-ball, which
    /// scores 2. All nine is 10, the per-frame <see cref="Frame.BallCount"/> ceiling.
    /// </summary>
    public static int BallPoints(IEnumerable<int>? balls) =>
        balls?.Distinct().Sum(b => b == 9 ? 2 : 1) ?? 0;

    /// <summary>Ball-derived points for this entry (0–10).</summary>
    public int BallCount => BallPoints(BallsPocketed);

    /// <summary>Break bonus as the model stores it (0 or 1).</summary>
    public int BreakBonusPoints => BreakBonus ? 1 : 0;

    /// <summary>Total the frame will score (0–11).</summary>
    public int Points => BreakBonusPoints + BallCount;

    /// <summary>
    /// Why this entry cannot be recorded, or <c>null</c> when it can.
    /// </summary>
    public string? Problem
    {
        get
        {
            if (BallsPocketed.Any(b => b is < 1 or > 9))
                return "Ball numbers must be 1 through 9.";
            if (BallsPocketed.Distinct().Count() != BallsPocketed.Count)
                return "A ball can only be pocketed once.";
            if (BreakBonus && BreakScratch)
                return "A scratch on the break forfeits the break bonus.";
            if (BallsOnBreak is < 0 or > 9)
                return "Balls on the break must be 0 through 9.";
            if (!BreakScratch && BallsOnBreak is { } onBreak && onBreak > 0 != BreakBonus)
                return "The break bonus goes with a ball on the break.";
            if (!BreakScratch && BallsOnBreak > BallsPocketed.Count && BallsOnBreak > 1)
                return $"Tap the {BallsOnBreak} balls made on the break.";
            if (BreakBonus && BallsPocketed.Count == 0)
                return "The break bonus needs at least one ball pocketed.";
            return null;
        }
    }

    /// <summary>
    /// <see cref="Problem"/>, plus the rule that depends on the game: in an
    /// Efren game a scratch on the break ends the frame at 0/0/0, so an entry
    /// that is a break scratch cannot also carry points.
    /// </summary>
    public string? ProblemFor(bool isEfrenVariant)
    {
        if (Problem is { } problem) return problem;
        if (isEfrenVariant && BreakScratch && Points != 0)
            return "In an Efren game a scratch on the break scores nothing.";
        // Elsewhere the balls are kept, so they have to be among those tapped.
        if (!isEfrenVariant && BreakScratch && BallsOnBreak > BallsPocketed.Count)
            return BallsOnBreak == 1 ? "Tap the ball made on the break." : $"Tap the {BallsOnBreak} balls made on the break.";
        return null;
    }
}
