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

    // ── Runout ladder ────────────────────────────────────────────────────────

    private static Drill Runouts => DrillCatalog.Find("runout-ladder")!;

    private static DrillState Racks(string racks, int from = 5) => DrillScorer.Score(
        Runouts, Runouts.Shots, [.. racks.Select(c => new DrillShot { Made = c == 'x' })], from);

    [Theory]
    [InlineData("", 5)]
    [InlineData("x", 5)]
    [InlineData("xx", 6)]           // two in a row
    [InlineData("x.x", 6)]          // two of three
    [InlineData(".x.x", 6)]         // the three slide along
    [InlineData("x..x", 5)]         // two of four is not enough
    [InlineData("x..xx", 6)]
    [InlineData("...", 4)]
    [InlineData("..x..", 5)]        // the run broke the streak
    [InlineData("x...", 4)]
    [InlineData("xx..", 6)]         // the count starts again at the new level
    [InlineData("xx...", 5)]
    [InlineData("xxxx", 7)]
    public void ARunoutLadder_MovesOnTwoOfThree_AndThreeMisses(string racks, int level) =>
        Racks(racks).Score.Should().Be(level);

    [Fact]
    public void ARunoutLadder_StopsAtEachEnd()
    {
        Racks("......", from: 1).Score.Should().Be(1);
        Racks("...", from: 1).Moved.Should().Be(0);
        Racks("xxxx", from: 14).Score.Should().Be(14);
        Racks("xx", from: 5).Moved.Should().Be(1);
        Racks("xx.", from: 5).Moved.Should().Be(0, "only the last rack can have moved it");
        Racks("xx.", from: 5).AtThisLevel.Should().Equal(false);
    }

    [Fact]
    public void ARunoutLadder_CountsByLevel_AndAveragesWhatWasLeft()
    {
        var state = DrillScorer.Score(Runouts, 100,
        [
            new DrillShot { BallsLeft = 4 }, new DrillShot { Made = true }, new DrillShot { BallsLeft = 1 },
            new DrillShot(), new DrillShot { Made = true },
        ], startLevel: 3);
        state.Steps[2].Should().Be(new DrillStep("Level 3", 5, 2, 3, 0, LeftTotal: 5, LeftCount: 2));
    }

    [Fact]
    public void EveryLevel_IsHarderInOneWay_OrIsANewRack()
    {
        Runouts.Levels.Should().HaveCount(14).And.OnlyHaveUniqueItems();
        foreach (var (before, after) in Runouts.Levels.Zip(Runouts.Levels.Skip(1)))
        {
            if (before.Rack != after.Rack) continue;
            var fewerSpares = after.ExtraBallInHand < before.ExtraBallInHand && after.Order == before.Order;
            var stricter = after.Order == "Lowest ball first" && before.Order != after.Order
                && after.ExtraBallInHand <= before.ExtraBallInHand;
            (fewerSpares || stricter).Should().BeTrue($"{before} then {after}");
        }
    }

    // ── Grids and exams ──────────────────────────────────────────────────────

    [Fact]
    public void AGrid_GoesAlongEachRow_AndScoresTheShareMade()
    {
        var draw = DrillCatalog.Find("draw-grid")!;
        DrillState Cells(params int[] made) =>
            DrillScorer.Score(draw, draw.Shots, [.. made.Select(n => new DrillShot { Points = n })]);

        Cells().Step.Should().Be(0);
        Cells(3, 2, 1, 0, 3).Step.Should().Be(5);
        var part = Cells(3, 2, 1, 0, 3);
        part.Steps[1].Should().Be(new DrillStep("1 away, draw back 2", 3, 2, 0, 0));
        part.Steps[4].Label.Should().Be("2 away, draw back 1");
        part.Steps[5].Tries.Should().Be(0);
        part.Made.Should().Be(9);
        part.ShotsLeft.Should().Be(11);

        // 24 of 48, and 23 of 48, which is 47.9.
        Cells([.. Enumerable.Repeat(2, 8), .. Enumerable.Repeat(1, 8)]).Score.Should().Be(50);
        Cells([.. Enumerable.Repeat(2, 7), .. Enumerable.Repeat(1, 9)]).Score.Should().Be(48);
        DrillCatalog.Find("follow-grid")!.Grid.Should().Be(new DrillGrid(5, 5, 3, "follow"));
    }

    [Fact]
    public void TheFundamentalsExam_IsEightDrills_AndAHundredPoints()
    {
        var exam = ExamCatalog.Find("fundamentals")!;
        exam.Parts.Should().HaveCount(8).And.OnlyHaveUniqueItems();
        exam.MaxScore.Should().Be(100);
        exam.Parts.Sum(p => p.Shots).Should().Be(100);
        exam.Name.Should().NotContain("BU ");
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
            DrillScorer.Score(drill, drill.Shots, [.. Enumerable.Repeat(
                    new DrillShot { Made = true, Points = drill.Grid?.ShotsEach ?? drill.PaperMax + drill.BallsEach,
                    InOrder = drill.Kind == DrillKind.Switch ? DrillScorer.SwitchBalls : null }, drill.Shots)])
                .Score.Should().Be(drill.MaxScore, drill.Id);
            (drill.IsOwnShot || drill.LayoutUrl is not null || drill.IdeaUrl is not null).Should().BeTrue("the source is linked, not copied");
            $"{drill.Name} {drill.Summary}".Should().NotContain("BU ");
        }
    }

    // ── Random to rotation ───────────────────────────────────────────────────

    private static DrillShot Rack(int any, int ordered) =>
        new() { Points = any, InOrder = ordered, Made = any + ordered == DrillScorer.SwitchBalls };

    [Fact]
    public void RandomToRotation_PaysDouble_OnceYouSwitch()
    {
        var drill = DrillCatalog.Find("random-rotation")!;
        drill.MaxScore.Should().Be(300);

        var state = DrillScorer.Score(drill, 10, [Rack(5, 10), Rack(3, 4), Rack(7, 0), Rack(0, 15), Rack(0, 0)]);
        state.Score.Should().Be(25 + 11 + 7 + 30);
        state.Made.Should().Be(2, "two racks were cleared");
        state.ShotsLeft.Should().Be(5);
        state.IsOver.Should().BeFalse();

        state.Steps[0].Should().Be(new DrillStep("Racks cleared", 5, 2, 3, 0));
        (state.Steps[1].Tries, state.Steps[1].Made).Should().Be((10 + 12 + 15, 10 + 4 + 15),
            "a rack that never got to the switch says nothing about running in order");
        (state.Steps[1].LeftTotal, state.Steps[1].LeftCount).Should().Be((8, 3));

        DrillScorer.Score(drill, 10, [.. Enumerable.Repeat(Rack(0, 15), 10)])
            .Should().Match<DrillState>(s => s.Score == 300 && s.IsOver);
    }

    [Fact]
    public void TenBallByBalls_IsAPointABall()
    {
        var drill = DrillCatalog.Find("ten-ball-balls")!;
        drill.MaxScore.Should().Be(100);
        var state = DrillScorer.Score(drill, 10, [.. new[] { 10, 4, 0 }.Select(n => new DrillShot { Points = n, Made = n == 10 })]);
        (state.Score, state.Made, state.ShotsLeft).Should().Be((14, 1, 7));
        state.Steps[0].Should().Be(new DrillStep("Racks run out", 3, 1, 2, 0));
        state.Steps[1].Should().Be(new DrillStep("Balls made", 30, 14, 16, 0, 14, 3));
    }

    [Fact]
    public void EqualOffense_IsTenInningsOfTwenty()
    {
        var drill = DrillCatalog.Find("equal-offense")!;
        drill.MaxScore.Should().Be(200);
        var state = DrillScorer.Score(drill, 10, [new DrillShot { Points = 20, Made = true }, new DrillShot { Points = 3 }]);
        state.Score.Should().Be(23);
        state.Steps[0].Should().Be(new DrillStep("Innings of 20", 2, 1, 1, 0));
    }

    // ── Run drills ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("3", 3.0)]
    [InlineData("7 1 3", 3.0)]
    [InlineData("0 2 9 3", 2.5)]
    public void TheMiddleRun_IsNotPulledByOneLongOne(string runs, double middle) =>
        DrillScorer.MiddleRun(runs.Split(' ').Select(n => new DrillShot { Points = int.Parse(n) })).Should().Be(middle);

    [Fact]
    public void RunDrills_ComeInLengths_WithASheetForEach()
    {
        DrillScorer.MiddleRun([]).Should().BeNull();
        DrillCatalog.All.Where(d => d.IsRuns).Select(d => d.Id).Should().Equal("line-of-balls", "rail-cuts");
        foreach (var drill in DrillCatalog.All.Where(d => d.Lengths.Count > 0))
        {
            drill.Lengths.Select(l => l.Balls).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
            drill.Lengths[^1].Balls.Should().Be(drill.BallsEach, "left unsaid, it is the longest");
        }
        (DrillCatalog.Find("line-of-balls")! with { BallsEach = 4 }).MaxScore.Should().Be(40);
    }
}
