using NinetyNine.Model;

namespace NinetyNine.Services.Models;

/// <summary>How a break came out.</summary>
public enum BreakResult
{
    /// <summary>At least one ball, and no foul.</summary>
    Made,

    /// <summary>Nothing fell, and no foul.</summary>
    Dry,

    /// <summary>A scratch or another foul, or a break that did not do enough.</summary>
    Fouled,
}

/// <summary>One break by one player.</summary>
/// <param name="Balls">Balls that fell, or null when nobody said.</param>
/// <param name="After">
/// How it went from there, 0 to 1: whether the rack was won, or at 99 how many
/// of the balls left on the table were made. Null when it says nothing.
/// </param>
public sealed record BreakFact(
    GameDiscipline Game, TableSize Size, bool AgainstGhost, DateTime At,
    BreakResult Result, int? Balls, double? After);

/// <summary>A player's latest breaks at one game, on one size of table.</summary>
/// <param name="Breaks">How many breaks this covers: the latest, up to <see cref="Window"/>.</param>
/// <param name="BallsPerBreak">Average over the breaks without a foul whose balls were counted.</param>
/// <param name="MadeBefore">Share with a ball made over the <see cref="Window"/> breaks before these, once there are that many.</param>
/// <param name="AfterMade">How it went after making a ball.</param>
/// <param name="AfterOther">How it went after any other break.</param>
public sealed record BreakRecord(
    GameDiscipline Game, TableSize Size, bool AgainstGhost,
    int Breaks, int Made, int Dry, int Fouled,
    double? BallsPerBreak, double? MadeBefore, BreakOutcomeRate AfterMade, BreakOutcomeRate AfterOther)
{
    /// <summary>A hundred breaks put a 60% rate within about 5 points. One game of 99 would be 16 out.</summary>
    public const int Window = 100;

    /// <summary>Sums breaks up by game and table size, most breaks first.</summary>
    public static IReadOnlyList<BreakRecord> From(IEnumerable<BreakFact> facts) =>
        [.. facts
            .GroupBy(f => (f.Game, f.Size, f.AgainstGhost))
            .Select(g =>
            {
                var newest = g.OrderByDescending(f => f.At).ToList();
                var now = newest.Take(Window).ToList();
                var before = newest.Skip(Window).Take(Window).ToList();
                var counted = now.Where(f => f.Result != BreakResult.Fouled && f.Balls is not null).ToList();
                return new BreakRecord(
                    g.Key.Game, g.Key.Size, g.Key.AgainstGhost, now.Count,
                    now.Count(f => f.Result == BreakResult.Made),
                    now.Count(f => f.Result == BreakResult.Dry),
                    now.Count(f => f.Result == BreakResult.Fouled),
                    counted.Count == 0 ? null : counted.Average(f => f.Balls!.Value),
                    before.Count < Window ? null : before.Count(f => f.Result == BreakResult.Made) / (double)Window,
                    BreakOutcomeRate.Of(now.Where(f => f.Result == BreakResult.Made)),
                    BreakOutcomeRate.Of(now.Where(f => f.Result != BreakResult.Made)));
            })
            .OrderByDescending(r => r.Breaks).ThenBy(r => r.Game).ThenBy(r => r.Size)];
}

/// <param name="Count">Breaks it is worked out from.</param>
/// <param name="Rate">The average of <see cref="BreakFact.After"/>, or 0 when there are none.</param>
public sealed record BreakOutcomeRate(int Count, double Rate)
{
    public static BreakOutcomeRate Of(IEnumerable<BreakFact> facts)
    {
        var known = facts.Select(f => f.After).OfType<double>().ToList();
        return new(known.Count, known.Count == 0 ? 0 : known.Average());
    }
}
