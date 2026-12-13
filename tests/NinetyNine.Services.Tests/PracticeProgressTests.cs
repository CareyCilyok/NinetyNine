using NinetyNine.Model;
using NinetyNine.Services.Models;

namespace NinetyNine.Services.Tests;

public class PracticeProgressTests
{
    private static Game Completed(DateTime when, params FrameEntry[] nine)
    {
        var g = new Game { WhenPlayed = when };
        g.InitializeFrames();
        foreach (var e in nine) g.CompleteCurrentFrame(e);
        g.CompletedAt = when;
        return g;
    }

    private static Game Flat(DateTime when, FrameEntry each) =>
        Completed(when, Enumerable.Repeat(each, 9).ToArray());

    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NoGames_IsEmptyNotAnError()
    {
        var p = PracticeProgress.From([]);

        p.RecentTotals.Should().BeEmpty();
        p.RecentAverage.Should().BeNull();
        p.Trend.Should().BeNull();
        p.NineBallRate.Should().BeNull();
        p.MostOftenStoppedOn.Should().BeNull();
    }

    [Fact]
    public void UnfinishedGames_AreIgnored()
    {
        var open = new Game();
        open.InitializeFrames();
        open.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 3]));

        PracticeProgress.From([open]).RecentTotals.Should().BeEmpty();
    }

    [Fact]
    public void Trend_ComparesLastFiveWithTheFiveBefore()
    {
        // Five games of 9 (one ball a frame), then five of 18 (two balls a frame).
        var games = Enumerable.Range(0, 5).Select(i => Flat(Day.AddDays(i), new FrameEntry(false, [1])))
            .Concat(Enumerable.Range(5, 5).Select(i => Flat(Day.AddDays(i), new FrameEntry(false, [1, 2]))))
            .Reverse(); // order in must not matter

        var p = PracticeProgress.From(games);

        p.RecentAverage.Should().Be(18);
        p.PreviousAverage.Should().Be(9);
        p.Trend.Should().Be(9);
        p.RecentTotals.Should().Equal(9, 9, 9, 9, 9, 18, 18, 18, 18, 18);
    }

    [Fact]
    public void Trend_UnknownUntilThereAreTwoFullWindows()
    {
        var games = Enumerable.Range(0, 7).Select(i => Flat(Day.AddDays(i), new FrameEntry(false, [1])));
        PracticeProgress.From(games).Trend.Should().BeNull();
    }

    [Fact]
    public void Rates_ComeFromFrames()
    {
        var g = Completed(Day,
            new FrameEntry(true, [1, 2, 3, 4, 5, 6, 7, 8, 9]),   // break ball, 9 made, ran out
            new FrameEntry(true, [1, 2]),                        // stopped on the 3
            new FrameEntry(false, [1, 2], BreakScratch: true),   // stopped on the 3, scratch
            new FrameEntry(false, []),                           // stopped on the 1
            new FrameEntry(false, [1]),
            new FrameEntry(false, [1]),
            new FrameEntry(false, [1]),
            new FrameEntry(false, [1]),
            new FrameEntry(false, [1, 9]));                      // 9 made early, stopped on the 2

        var p = PracticeProgress.From([g]);

        p.BreakBallRate.Should().BeApproximately(2 / 9.0, 1e-9);
        p.FramesWithBallSet.Should().Be(9);
        p.NineBallRate.Should().BeApproximately(2 / 9.0, 1e-9);
        p.ScratchBreakRate.Should().BeApproximately(1 / 9.0, 1e-9);
        p.StoppedOn[2].Should().Be(5);
        p.StoppedOn[3].Should().Be(2);
        p.StoppedOn[1].Should().Be(1);
        p.StoppedOn.Values.Sum().Should().Be(8, "the run-out frame stopped on nothing");
        p.MostOftenStoppedOn.Should().Be(2);
    }

    [Fact]
    public void LegacyFramesWithoutBallSets_CountForTotalsButNotBallFigures()
    {
        var g = new Game { WhenPlayed = Day };
        g.InitializeFrames();
        for (int i = 0; i < 9; i++) g.CompleteCurrentFrame(1, 4); // count-only frames
        g.CompletedAt = Day;

        var p = PracticeProgress.From([g]);

        p.RecentTotals.Should().Equal(45);
        p.BreakBallRate.Should().Be(1);
        p.AveragePerFrame.Should().Be(5);
        p.FramesWithBallSet.Should().Be(0);
        p.NineBallRate.Should().BeNull();
        p.MostOftenStoppedOn.Should().BeNull();
    }
}
