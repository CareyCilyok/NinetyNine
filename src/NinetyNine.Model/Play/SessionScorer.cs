namespace NinetyNine.Model;

/// <summary>Where one part of a session stands.</summary>
/// <param name="Scores">Racks won or points, by seat, including any starting score.</param>
/// <param name="WinningSeat">The seat that reached its target, if one has.</param>
/// <param name="NextRackNumber">The number the next rack would have.</param>
/// <param name="NextBreakingSeat">The seat that would break it.</param>
public sealed record SessionScore(
    IReadOnlyList<int> Scores, int? WinningSeat, int NextRackNumber, int NextBreakingSeat);

/// <summary>Adds racks up into a session score and sets up the next rack.</summary>
public static class SessionScorer
{
    /// <summary>The score after the finished racks of one part.</summary>
    public static SessionScore Score(PlaySession session, SessionPart part, IEnumerable<Rack> racks)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(racks);

        var rules = RuleSet.For(part.Discipline);
        var finished = racks
            .Where(r => r.PartKey == part.Key && r.IsComplete)
            .OrderBy(r => r.RackNumber)
            .ToList();

        var scores = session.Seats.Select(s => s.StartingScore).ToArray();
        int? winner = null;
        foreach (var rack in finished)
        {
            if (rules.Scoring == SessionScoring.RacksWon)
            {
                if (rack.WinningSeat is { } seat) scores[seat]++;
            }
            else
            {
                for (var seat = 0; seat < scores.Length; seat++) scores[seat] += rack.ScoreForSeat(seat);
            }

            // The first side to get there wins, even if a later correction
            // puts both over their targets.
            winner ??= WinnerOf(session, rules, scores, rack);
        }

        var last = finished.LastOrDefault();
        var number = (last?.RackNumber ?? 0) + 1;
        return new SessionScore(scores, winner, number, NextBreaker(session, part, last, number));
    }

    /// <summary>What the engine needs for a rack, given the racks before it.</summary>
    public static RackSetup SetupFor(
        PlaySession session, SessionPart part, int rackNumber, IEnumerable<Rack> racks)
    {
        ArgumentNullException.ThrowIfNull(racks);
        var before = Score(session, part, racks.Where(r => r.RackNumber < rackNumber));
        var carries = RuleSet.For(part.Discipline).Scoring == SessionScoring.Points;

        return new RackSetup
        {
            Discipline = part.Discipline,
            Options = session.Options,
            Seats = session.Seats.Count,
            GhostSeat = session.GhostSeat,
            BreakingSeat = before.NextBreakingSeat,
            Spots = [.. session.Seats.Select(s => s.Spot)],
            RackTargets = [.. session.Seats.Select(s => s.RackTarget)],
            CarriedPoints = carries ? before.Scores : [],
            PointTargets = carries ? [.. session.Seats.Select(s => s.Target)] : [],
        };
    }

    private static int? WinnerOf(PlaySession session, RuleSet rules, int[] scores, Rack rack)
    {
        // In a points game conceding gives up the game, whatever the score.
        if (rules.Scoring == SessionScoring.Points && rack.EndReason == RackEndReason.Conceded)
            return rack.WinningSeat;

        // Two sides can only pass their targets in the same rack in a points
        // game, and the engine has already said who got there first.
        if (rack.WinningSeat is { } first && session.HasWon(first, scores)) return first;
        for (var seat = 0; seat < scores.Length; seat++)
            if (session.HasWon(seat, scores))
                return seat;
        return null;
    }

    private static int NextBreaker(PlaySession session, SessionPart part, Rack? last, int rackNumber)
    {
        if (session.GhostSeat is not null || session.Seats.Count == 1) return part.FirstBreakingSeat;
        if (session.Seats.FindIndex(s => s.HasTheBreaks) is >= 0 and var given) return given;
        if (session.Options.WinnerBreaks && last?.WinningSeat is { } winner) return winner;
        if (session.Options.WinnerBreaks && last is null) return part.FirstBreakingSeat;

        // Alternate by rack number, not by who broke last: a re-break inside a
        // rack does not change whose turn it is to open the next one.
        return (part.FirstBreakingSeat + rackNumber - 1) % session.Seats.Count;
    }
}
