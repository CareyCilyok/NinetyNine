namespace NinetyNine.Model.Tests;

/// <summary>Drill scores, worked out by hand from the rules in the practice-games notes.</summary>
public class DrillTests
{
    private static Drill Ladder => DrillCatalog.Find("cut-ladder")!;

    /// <summary>"x" is a make, "." a missed pot and "p" a missed position.</summary>
    private static DrillState Score(Drill drill, string shots, int? planned = null) =>
        DrillScorer.Score(drill, planned ?? drill.Shots, [.. shots.Select(c => new DrillShot
        {
            Made = c == 'x',
            Miss = c switch { '.' => DrillMiss.Pot, 'p' => DrillMiss.Position, _ => null },
        })]);

    [Theory]
    [InlineData("", 4)]             // the middle of seven
    [InlineData("x", 5)]
    [InlineData(".", 3)]
    [InlineData("....", 1)]         // never below one
    [InlineData("xxx", 7)]
    [InlineData("xxxx", 8)]         // a make at the top is worth one more
    [InlineData("xxxx.", 7)]        // back to six, with the one kept
    [InlineData("x.x.x.x.x.", 4)]
    [InlineData("..........", 1)]
    [InlineData("xxxxxxxxxx", 10)]
    public void ALadder_ScoresThePositionReached_PlusMakesFromTheTop(string shots, int score) =>
        Score(Ladder, shots).Score.Should().Be(score);

    [Fact]
    public void ALadder_IsCappedAtTen_ButKeepsTheOpenScore()
    {
        var perfect = Score(Ladder, "xxxxxxxxxx");
        perfect.OpenScore.Should().Be(14);
        perfect.IsOver.Should().BeTrue();
        Ladder.MaxScore.Should().Be(10);
    }

    [Fact]
    public void ALadder_IsSettled_OnlyWhenNoMissCanSpoilIt()
    {
        Score(Ladder, "xxxxxxx").IsSettled.Should().BeFalse("three misses would leave 8");
        Score(Ladder, "xxxxxxxx").IsSettled.Should().BeTrue("eight straight guarantees ten");
        Score(Ladder, "xxxxxxxxxx").IsSettled.Should().BeFalse("it is simply over");
        Score(DrillCatalog.Find("stun-ladder")!, "xxxxxxxx").IsSettled.Should().BeFalse("its rules say ten shots");
    }

    [Fact]
    public void ALadder_IsNeverSettledWrongly()
    {
        // Every way eight or nine shots can go: if it says settled, missing
        // everything from there must still score ten.
        for (var length = 7; length <= 9; length++)
            for (var bits = 0; bits < 1 << length; bits++)
            {
                var shots = new string([.. Enumerable.Range(0, length).Select(i => (bits >> i & 1) == 1 ? 'x' : '.')]);
                if (Score(Ladder, shots).IsSettled)
                    Score(Ladder, shots.PadRight(10, '.')).Score.Should().Be(10, shots);
            }
    }

    [Fact]
    public void ALadder_CountsTriesAtEachPosition()
    {
        var state = Score(DrillCatalog.Find("draw-ladder")!, "x.xp");    // 4, 5, 4, 5
        state.Steps[3].Should().Be(new DrillStep("Position 4", 2, 2, 0, 0));
        state.Steps[4].Should().Be(new DrillStep("Position 5", 2, 0, 1, 1));
        state.Steps[state.Step].Label.Should().Be("Position 4");
    }

    [Theory]
    [InlineData("wagon-wheel", 2, 10)]
    [InlineData("five-targets", 4, 5)]
    public void ACountDrill_TakesTheTargetsInTurn(string id, int each, int targets)
    {
        var drill = DrillCatalog.Find(id)!;
        Score(drill, "").Step.Should().Be(0);
        Score(drill, new string('x', each)).Step.Should().Be(1);

        var all = Score(drill, new string('x', drill.Shots));
        all.Score.Should().Be(20);
        all.Steps.Should().HaveCount(targets).And.OnlyContain(s => s.Tries == each);
        all.Step.Should().Be(targets - 1, "it stays on the last one shot");
        all.IsOver.Should().BeTrue();
    }

    [Fact]
    public void YourOwnShot_IsAsLongAsYouLike()
    {
        var own = DrillCatalog.Find(DrillCatalog.OwnShotId)!;
        Score(own, "x.x", planned: 25).ShotsLeft.Should().Be(22);
        Score(own, "x.x", planned: 3).Score.Should().Be(2);
    }

    [Fact]
    public void TheCatalog_HoldsTogether()
    {
        DrillCatalog.All.Select(d => d.Id).Should().OnlyHaveUniqueItems();
        foreach (var drill in DrillCatalog.All)
        {
            DrillCatalog.Find(drill.Id, drill.Version).Should().Be(drill);
            drill.Shots.Should().BePositive();
            (drill.Targets.Count == 0 || drill.Shots % drill.Targets.Count == 0).Should().BeTrue(drill.Id);
            Score(drill, new string('x', drill.Shots)).Score.Should().Be(drill.MaxScore, drill.Id);
            (drill.IsOwnShot || drill.LayoutUrl is not null).Should().BeTrue("the layout is linked, not copied");
            $"{drill.Name} {drill.Summary}".Should().NotContain("BU ");
        }
    }
}
