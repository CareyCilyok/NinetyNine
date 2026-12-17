using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>
/// Reads a NinetyNine <see cref="Game"/> as <see cref="Rack"/>s.
///
/// <para>
/// <b>The migration strategy, in one type.</b> NinetyNine's live data is in
/// <see cref="Game"/> + <see cref="Frame"/> and stays there: there are real
/// games in production and a rewrite buys nothing. New disciplines write the
/// <c>racks</c> collection directly. This projection is the bridge — anything
/// that wants to treat both uniformly (statistics, a spectator view, a match
/// timeline) reads racks, and gets them whether the underlying storage is a
/// nine-frame Game or a genuine rack.
/// </para>
///
/// <para>
/// It is deliberately one-way. Projecting <c>Game → Rack</c> is total and
/// lossless; the reverse is not, because a Rack can hold facts a Frame has
/// nowhere to put — several turns, alternating seats, an end reason per turn.
/// That asymmetry is the whole reason the aggregate exists, so there is no
/// <c>ToGame</c> here and there should not be one.
/// </para>
/// </summary>
public static class RackProjection
{
    /// <summary>
    /// Projects a NinetyNine game into one rack per frame.
    ///
    /// <para>
    /// Each frame becomes a rack holding exactly one turn — the degenerate
    /// case. Every frame in NinetyNine is broken and shot by the same single
    /// player, so <see cref="Rack.BreakingSeat"/> is always seat 0 and there
    /// is never a second seat to hand the table to. Nobody wins a frame, so
    /// <see cref="Rack.WinningSeat"/> stays null.
    /// </para>
    /// </summary>
    /// <param name="game">The game to read. Frames are taken in frame order.</param>
    /// <param name="seat">
    /// Seat index to attribute the turns to. Defaults to 0, which is correct
    /// for a solo game; a caller projecting a match can pass the player's seat
    /// so turns from both players' games share a seat space.
    /// </param>
    public static IReadOnlyList<Rack> FromGame(Game game, int seat = 0)
    {
        ArgumentNullException.ThrowIfNull(game);

        var discipline = game.IsEfrenVariant
            ? GameDiscipline.Efren99
            : GameDiscipline.Standard99;

        var racks = new List<Rack>(game.Frames.Count);

        foreach (var frame in game.Frames.OrderBy(f => f.FrameNumber))
        {
            var rack = new Rack
            {
                SessionId = Guid.Empty,         // a NinetyNine Game is not a session
                RackNumber = frame.FrameNumber,
                Discipline = discipline,
                BreakingSeat = seat,
                StartedAt = game.WhenPlayed,
                CompletedAt = frame.IsCompleted ? game.CompletedAt ?? game.WhenPlayed : null,
            };

            var turn = new Turn
            {
                RackId = rack.RackId,
                TurnNumber = 1,
                Seat = seat,
                PlayerId = game.PlayerId,
                IsBreak = true,                 // every NinetyNine frame starts with a break
                BreakBonus = frame.BreakBonus,

                // BallCount is ball-derived POINTS, not a ball count — the
                // 9-ball scores 2. Which balls went down is known only for
                // frames recorded ball by ball; for the others the list stays
                // empty rather than being invented.
                Points = frame.BallCount,
                BallsPocketed = [.. frame.BallsPocketed ?? []],
                Fouls = frame.BreakScratch ? 1 : 0,

                EndReason = EndOf(frame, game.IsEfrenVariant),
                StartedAt = game.WhenPlayed,
                EndedAt = frame.IsCompleted ? game.CompletedAt ?? game.WhenPlayed : null,
            };

            rack.Turns.Add(turn);

            racks.Add(rack);
        }

        return racks;
    }

    /// <summary>
    /// How a frame ended. A miss and a foul are not told apart when a frame is
    /// scored, so an inning that left balls up is a miss.
    /// </summary>
    private static TurnEndReason EndOf(Frame frame, bool isEfren) =>
        !frame.IsCompleted ? TurnEndReason.InProgress
        : isEfren && frame.BreakScratch ? TurnEndReason.Scratch
        : frame.BallCount == 10 ? TurnEndReason.RackCleared
        : TurnEndReason.Miss;

    /// <summary>
    /// Total across projected racks for one seat. Equals
    /// <see cref="Game.TotalScore"/> for a completed NinetyNine game — the
    /// property that makes the projection trustworthy.
    /// </summary>
    public static int TotalForSeat(IReadOnlyList<Rack> racks, int seat) =>
        racks.Sum(r => r.ScoreForSeat(seat));
}
