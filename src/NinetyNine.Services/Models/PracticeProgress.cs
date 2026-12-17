using NinetyNine.Model;

namespace NinetyNine.Services.Models;

/// <summary>
/// What a practising player wants back from their completed games: is the
/// total moving, how often the break produces a ball, and where runs stop.
/// Pure computation over games already loaded, so it is cheap to test.
/// </summary>
/// <param name="RecentTotals">Totals of the most recent completed games, oldest first (at most <see cref="TrendLength"/>).</param>
/// <param name="RecentAverage">Average total of the last <see cref="WindowSize"/> games, or null with no games.</param>
/// <param name="PreviousAverage">Average total of the <see cref="WindowSize"/> games before those, or null when there are not enough.</param>
/// <param name="AveragePerFrame">Mean frame score across every completed frame.</param>
/// <param name="BreakBallRate">Share of frames with a ball on the break (break bonus earned), 0–1.</param>
/// <param name="FramesWithBallSet">Frames that recorded which balls went in. The three figures below are computed over these only.</param>
/// <param name="NineBallRate">Share of those frames in which the 9 was pocketed, or null with none recorded.</param>
/// <param name="ScratchBreakRate">Share of those frames with a scratch on the break, or null with none recorded.</param>
/// <param name="StoppedOn">
/// For each ball 1–9, how many recorded frames ended with that ball as the
/// lowest one left on the table — the ball the run stopped on. Frames where
/// all nine went in are not counted.
/// </param>
/// <param name="AllNineRate">Share of frames in which all nine balls went in, 0–1.</param>
public sealed record PracticeProgress(
    IReadOnlyList<int> RecentTotals,
    double? RecentAverage,
    double? PreviousAverage,
    double AveragePerFrame,
    double BreakBallRate,
    int FramesWithBallSet,
    double? NineBallRate,
    double? ScratchBreakRate,
    IReadOnlyDictionary<int, int> StoppedOn,
    double AllNineRate)
{
    public const int TrendLength = 12;
    public const int WindowSize = 5;

    /// <summary>Change in average total, last window against the one before; null when unknown.</summary>
    public double? Trend => RecentAverage is { } r && PreviousAverage is { } p ? r - p : null;

    /// <summary>The ball runs most often stop on, or null when no ball sets are recorded.</summary>
    public int? MostOftenStoppedOn =>
        StoppedOn.Count == 0 || StoppedOn.Values.Max() == 0
            ? null
            : StoppedOn.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;

    public static PracticeProgress From(IEnumerable<Game> games)
    {
        var completed = games
            .Where(g => g.IsCompleted)
            .OrderBy(g => g.CompletedAt ?? g.WhenPlayed)
            .ToList();

        var totals = completed.Select(g => g.TotalScore).ToList();
        var recent = totals.TakeLast(WindowSize).ToList();
        var previous = totals.SkipLast(WindowSize).TakeLast(WindowSize).ToList();

        var frames = completed.SelectMany(g => g.Frames).Where(f => f.IsCompleted).ToList();
        var recorded = frames.Where(f => f.BallsPocketed is not null).ToList();

        var stoppedOn = Enumerable.Range(1, 9).ToDictionary(b => b, _ => 0);
        foreach (var f in recorded)
        {
            var lowestLeft = Enumerable.Range(1, 9).FirstOrDefault(b => !f.BallsPocketed!.Contains(b));
            if (lowestLeft != 0) stoppedOn[lowestLeft]++;
        }

        return new PracticeProgress(
            RecentTotals: totals.TakeLast(TrendLength).ToList(),
            RecentAverage: recent.Count > 0 ? recent.Average() : null,
            PreviousAverage: previous.Count == WindowSize ? previous.Average() : null,
            AveragePerFrame: frames.Count > 0 ? frames.Average(f => (double)f.FrameScore) : 0,
            BreakBallRate: frames.Count > 0 ? frames.Count(f => f.BreakBonus == 1) / (double)frames.Count : 0,
            FramesWithBallSet: recorded.Count,
            NineBallRate: recorded.Count > 0 ? recorded.Count(f => f.BallsPocketed!.Contains(9)) / (double)recorded.Count : null,
            ScratchBreakRate: recorded.Count > 0 ? recorded.Count(f => f.BreakScratch) / (double)recorded.Count : null,
            StoppedOn: stoppedOn,
            AllNineRate: frames.Count > 0 ? frames.Count(f => f.BallCount == 10) / (double)frames.Count : 0);
    }
}
