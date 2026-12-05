namespace NinetyNine.Model;

/// <summary>
/// One shared unit of play — a rack, a frame, or a straight-pool inning
/// group — holding the ordered <see cref="Turn"/>s played into it.
///
/// <para>
/// <b>A Rack is ownerless on purpose.</b> It has no <c>PlayerId</c>. That is
/// the single structural difference from <see cref="Game"/>, and it is what
/// makes every discipline besides NinetyNine expressible. In 8-ball or
/// one-pocket there is one rack on the table and both players shoot into it,
/// alternating control; asking "whose rack is this?" has no answer. The
/// existing model can only say <see cref="Game.PlayerId"/>, so it can only
/// represent games where each player has their own separate table state —
/// which is true of NinetyNine and nothing else.
/// </para>
///
/// <para>
/// <b>NinetyNine is the degenerate case, not a special case.</b> A NinetyNine
/// game is nine racks, each holding exactly one turn, all turns belonging to
/// the same seat. Nothing here is bent to make that fit: a rack with one turn
/// is just a rack nobody had to share.
/// </para>
///
/// <para>
/// <b>Not yet persisted.</b> Nothing reads or writes this type yet — there is
/// no repository, no BSON class map, and no collection. It exists so the
/// shape can be proven against real disciplines before any migration is
/// designed. <see cref="Game"/> and <see cref="Frame"/> remain the storage of
/// record for NinetyNine, and there is live data in them.
/// </para>
/// </summary>
public sealed class Rack
{
    public Guid RackId { get; set; } = Guid.NewGuid();

    /// <summary>The match this rack belongs to.</summary>
    public Guid MatchId { get; set; }

    /// <summary>1-based order within the match.</summary>
    public int RackNumber { get; set; }

    /// <summary>
    /// The discipline being played. Held here rather than only on the match
    /// so a session that changes games partway — common in a practice
    /// session or a bar — stays representable.
    /// </summary>
    public GameDiscipline Discipline { get; set; } = GameDiscipline.Standard99;

    /// <summary>Turns in the order they were played.</summary>
    public List<Turn> Turns { get; set; } = [];

    /// <summary>
    /// Seat that broke this rack. Distinct from whoever wins it — conflating
    /// the two is exactly the bug that made Sequential matches resolve by
    /// break order rather than by score.
    ///
    /// <para>
    /// <b>Null when the rack was not broken at all</b>, which is not an edge
    /// case: three-cushion and snooker have no break, and in straight pool
    /// only the opening rack is broken — racks 2..N are re-racked mid-run with
    /// whoever was shooting simply continuing. A non-nullable field defaulting
    /// to seat 0 would silently record that seat 0 broke every one of them.
    /// </para>
    /// </summary>
    public int? BreakingSeat { get; set; }

    /// <summary>
    /// Seat that won the rack, once decided. Null while the rack is live, and
    /// null forever for disciplines whose racks have no winner of their own
    /// (<see cref="RackResolution.NoRackWinner"/> — straight pool, three-cushion),
    /// where the rack only feeds a running match total.
    /// </summary>
    public int? WinningSeat { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public bool IsComplete => CompletedAt is not null;

    /// <summary>Points scored by one seat across this rack.</summary>
    public int ScoreForSeat(int seat) =>
        Turns.Where(t => t.Seat == seat).Sum(t => t.TotalScore);

    /// <summary>Every seat that took a turn in this rack, in first-appearance order.</summary>
    public IReadOnlyList<int> SeatsPlayed =>
        Turns.Select(t => t.Seat).Distinct().ToList();

    /// <summary>
    /// True when this rack has the NinetyNine shape: a single turn by a
    /// single seat. Useful for asserting the degenerate case holds rather
    /// than assuming it.
    /// </summary>
    public bool IsSingleTurnRack => Turns.Count == 1;

    /// <summary>
    /// Validates the invariants shared by every discipline. Per-discipline
    /// rules — how many balls exist, what the target is, whether the rack
    /// needed a winner — belong with that discipline's scorer.
    /// </summary>
    public bool ValidateRack()
    {
        if (RackNumber < 1) return false;
        if (BreakingSeat is < 0) return false;
        if (WinningSeat is < 0) return false;

        // Turn numbers must be 1..N with no gaps or repeats: the order is
        // load-bearing for every run-length and inning statistic.
        var numbers = Turns.Select(t => t.TurnNumber).ToList();
        if (numbers.Count != numbers.Distinct().Count()) return false;
        if (numbers.Count > 0 &&
            (numbers.Min() != 1 || numbers.Max() != numbers.Count))
        {
            return false;
        }

        if (Turns.Any(t => !t.ValidateTurn())) return false;
        if (Turns.Any(t => t.RackId != RackId && t.RackId != Guid.Empty)) return false;

        // At most one turn may still be open, and only the last one.
        var open = Turns.Where(t => !t.IsComplete).ToList();
        if (open.Count > 1) return false;
        if (open.Count == 1 && Turns.OrderBy(t => t.TurnNumber).Last().TurnId != open[0].TurnId)
            return false;

        // A completed rack cannot still hold an open turn.
        if (IsComplete && open.Count > 0) return false;

        // Only the breaking seat's first turn may be flagged as the break, and
        // a rack nobody broke cannot contain a break turn.
        var breakTurns = Turns.Where(t => t.IsBreak).ToList();
        if (breakTurns.Count > 1) return false;
        if (breakTurns.Count == 1 && breakTurns[0].Seat != BreakingSeat) return false;

        return true;
    }
}
