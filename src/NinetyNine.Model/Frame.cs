namespace NinetyNine.Model;

/// <summary>
/// Represents a single frame (rack) within a NinetyNine game.
/// A game consists of exactly 9 frames. Maximum frame score is 11 points
/// (1 break bonus + 10 ball count).
/// </summary>
public class Frame
{
    public Guid FrameId { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }

    /// <summary>Frame number within the game, 1–9.</summary>
    public int FrameNumber { get; set; }

    /// <summary>
    /// Break bonus awarded when at least one ball is legally pocketed on the break.
    /// Value is 0 or 1. Not awarded on a scratch break even if balls are pocketed.
    /// </summary>
    public int BreakBonus { get; set; }

    /// <summary>
    /// Total object balls pocketed during and legally after the break.
    /// The 9-ball counts as 2 points; all other balls count as 1.
    /// Range: 0–10.
    /// </summary>
    public int BallCount { get; set; }

    /// <summary>Cumulative game score through and including this frame.</summary>
    public int RunningTotal { get; set; }

    public bool IsCompleted { get; set; }
    public bool IsActive { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Notes { get; set; }

    /// <summary>
    /// Ball numbers (1–9) pocketed in this frame, ascending. <c>null</c> on
    /// frames recorded before ball sets were stored, and on frames scored as a
    /// bare count: "not recorded", which is different from an empty list
    /// ("recorded, and nothing went in"). When present its points always equal
    /// <see cref="BallCount"/>.
    /// </summary>
    public List<int>? BallsPocketed { get; set; }

    /// <summary>
    /// The break was a scratch. Only meaningful on frames recorded with a ball
    /// set; legacy frames are <c>false</c>, which there means "not recorded".
    /// </summary>
    public bool BreakScratch { get; set; }

    /// <summary>
    /// How many balls went down on the break, whether or not they earned the
    /// bonus. The screen counts 1, 2 and "3 or more", which is stored as 3.
    /// <c>null</c> means "not recorded": every frame before 2026-12-17, and a
    /// scratch where nobody said.
    /// </summary>
    public int? BallsOnBreak { get; set; }

    // ── Computed properties (BsonIgnored in BSON class map) ──────────────────

    /// <summary>BreakBonus + BallCount. Maximum 11.</summary>
    public int FrameScore => BreakBonus + BallCount;

    /// <summary>True when FrameScore does not exceed 11.</summary>
    public bool IsValidScore => FrameScore <= 11;

    /// <summary>True when the player achieved the maximum score of 11 for this frame.</summary>
    public bool IsPerfectFrame => FrameScore == 11;

    // ── Behavior ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Validates all invariants for this frame.
    /// </summary>
    /// <returns><c>true</c> if all invariants hold; otherwise <c>false</c>.</returns>
    public bool ValidateFrame()
    {
        if (BreakBonus is not (0 or 1))
            return false;
        if (BallCount < 0 || BallCount > 10)
            return false;
        if (FrameScore > 11)
            return false;
        if (FrameNumber < 1 || FrameNumber > 9)
            return false;
        if (BallsPocketed is not null)
        {
            if (BallsPocketed.Any(b => b is < 1 or > 9)) return false;
            if (BallsPocketed.Distinct().Count() != BallsPocketed.Count) return false;
            if (FrameEntry.BallPoints(BallsPocketed) != BallCount) return false;
        }
        if (BreakScratch && BreakBonus != 0)
            return false;
        if (BallsOnBreak is { } onBreak)
        {
            if (onBreak is < 0 or > 9) return false;
            if (!BreakScratch && onBreak > 0 != (BreakBonus == 1)) return false;
            if (!BreakScratch && onBreak > BallsPocketed?.Count) return false;
        }
        return true;
    }

    /// <summary>
    /// Marks this frame as completed and calculates the running total.
    /// </summary>
    /// <param name="previousRunningTotal">The running total at the end of the preceding frame.</param>
    /// <exception cref="InvalidOperationException">Thrown when the frame contains invalid scores.</exception>
    public void CompleteFrame(int previousRunningTotal = 0)
    {
        if (!ValidateFrame())
            throw new InvalidOperationException(
                $"Frame {FrameNumber} has invalid scores: BreakBonus={BreakBonus}, BallCount={BallCount}.");

        RunningTotal = previousRunningTotal + FrameScore;
        IsCompleted = true;
        IsActive = false;
        CompletedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Resets this frame to its initial state, clearing all score data.
    /// </summary>
    public void ResetFrame()
    {
        BreakBonus = 0;
        BallCount = 0;
        RunningTotal = 0;
        IsCompleted = false;
        IsActive = false;
        CompletedAt = null;
        Notes = null;
        BallsPocketed = null;
        BreakScratch = false;
        BallsOnBreak = null;
    }
}
