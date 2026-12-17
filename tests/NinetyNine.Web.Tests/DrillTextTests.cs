using NinetyNine.Model;
using NinetyNine.Services;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

public class DrillTextTests
{
    private static DrillView View(string id, string shots, int? planned = null)
    {
        var drill = DrillCatalog.Find(id)!;
        var session = new DrillSession
        {
            DrillId = id,
            PlannedShots = planned ?? drill.Shots,
            Shots = [.. shots.Select(c => new DrillShot { Made = c == 'x', Miss = c == 'p' ? DrillMiss.Position : null })],
        };
        return new DrillView(session, drill, DrillScorer.Score(drill, session.PlannedShots, session.Shots));
    }

    [Theory]
    [InlineData("cut-ladder", "", "Position 4. Make it and go to 5, miss and go to 3.")]
    [InlineData("cut-ladder", "xxx", "Position 7. Make it for an extra point, miss and go to 6.")]
    [InlineData("cut-ladder", "...", "Position 1. Make it and go to 2, miss and stay here.")]
    [InlineData("wagon-wheel", "xx", "Ball 2")]
    [InlineData("own-shot", "x.", "1 made so far")]
    public void TheNextShot_IsExplained(string drill, string shots, string expected) =>
        DrillText.Next(View(drill, shots)).Should().Be(expected);

    [Theory]
    [InlineData("", 5, "Run two out of three to go up.")]
    [InlineData("x", 5, "Run this one and go up.")]
    [InlineData("x.", 5, "Run this one and go up.")]
    [InlineData("xx", 5, "Up to level 6.")]
    [InlineData("..", 5, "Miss this one and go down.")]
    [InlineData("...", 5, "Down to level 4.")]
    [InlineData("..", 1, "Run two out of three to go up.")]
    [InlineData("", 14, "This is the top level.")]
    public void TheNextRack_IsExplained(string racks, int level, string expected)
    {
        var drill = DrillCatalog.Find("runout-ladder")!;
        var session = new DrillSession
        {
            PlannedShots = drill.Shots,
            StartLevel = level,
            Shots = [.. racks.Select(c => new DrillShot { Made = c == 'x' })],
        };
        var view = new DrillView(session, drill, DrillScorer.Score(drill, drill.Shots, session.Shots, level));
        DrillText.Next(view).Should().Be(expected);
        view.IsPartial.Should().BeFalse();
    }

    [Fact]
    public void AGridCell_IsSaidInDiamonds()
    {
        DrillView Grid(string id, int cells)
        {
            var drill = DrillCatalog.Find(id)!;
            var session = new DrillSession { PlannedShots = drill.Shots, Shots = [.. Enumerable.Repeat(new DrillShot { Points = 2 }, cells)] };
            return new DrillView(session, drill, DrillScorer.Score(drill, drill.Shots, session.Shots));
        }

        DrillText.Next(Grid("draw-grid", 0)).Should().Be("1 diamond away. Draw back 1 diamond.");
        DrillText.Next(Grid("draw-grid", 6)).Should().Be("2 diamonds away. Draw back 3 diamonds.");
        DrillText.Next(Grid("follow-grid", 24)).Should().Be("5 diamonds away. Follow 5 diamonds.");
        DrillText.Score(Grid("draw-grid", 16)).Should().Be("67 out of 100, made 32 of 48");
    }

    [Fact]
    public void ALevel_IsSaidInOneLine()
    {
        var levels = DrillCatalog.Find("runout-ladder")!.Levels;
        DrillText.Level(levels[4]).Should().Be("1 to 6 in three rows. Lowest ball first.");
        DrillText.Level(levels[7]).Should().Be("A full 8-ball rack. Solids or stripes, then the 8, with a spare ball in hand.");
        DrillText.Misses(DrillCatalog.Find("runout-ladder")!, new DrillStep("Level 5", 5, 2, 3, 0, 5, 2))
            .Should().Be("2.5 left on average when you missed");
    }

    [Fact]
    public void Results_SayWhatTheyAre()
    {
        DrillText.Score(View("stop-ladder", "xxxxxxxxxx")).Should().Be("10 out of 10");
        DrillText.Score(View("stop-ladder", "xx")).Should().Be("Stopped after 2 of 10");
        DrillText.Score(View("own-shot", "xx.", 20)).Should().Be("2 of 3 made");
        DrillText.Result(DrillCatalog.Find("own-shot")!, 66.67).Should().Be("67%");
        DrillText.Result(DrillCatalog.Find("stop-ladder")!, 6.4).Should().Be("6.4");
    }

    [Fact]
    public void Misses_AreOnlySplit_WhereTheCueBallHasATarget()
    {
        var step = new DrillStep("Position 4", 6, 1, 3, 2);
        DrillText.Misses(DrillCatalog.Find("stop-ladder")!, step).Should().Be("3 missed, 2 out of position");
        DrillText.Misses(DrillCatalog.Find("cut-ladder")!, step).Should().BeNull();
    }

    [Fact]
    public void RandomToRotation_IsSaidInRacks()
    {
        DrillView Racks(params (int Any, int Ordered)[] racks)
        {
            var drill = DrillCatalog.Find("random-rotation")!;
            var session = new DrillSession
            {
                PlannedShots = drill.Shots,
                Shots = [.. racks.Select(r => new DrillShot { Points = r.Any, InOrder = r.Ordered, Made = r.Any + r.Ordered == 15 })],
            };
            return new DrillView(session, drill, DrillScorer.Score(drill, drill.Shots, session.Shots));
        }

        var view = Racks((5, 10), (3, 4));
        DrillText.Next(view).Should().Be("36 so far");
        DrillText.Progress(view).Should().Be("2 of 10 racks");
        DrillText.Score(view).Should().Be("Stopped after 2 of 10 racks, with 36");
        DrillText.Misses(view.Drill, view.State.Steps[1]).Should().Be("switched after 4 balls on average");
        DrillText.Misses(view.Drill, view.State.Steps[0]).Should().BeNull();
        DrillText.Score(Racks([.. Enumerable.Repeat((0, 15), 10)])).Should().Be("300 out of 300");

        DrillText.WaitingCost(view.Session.Shots).Should().Be(
            "On the rack you cleared, switching straight away would have been worth 5 more.");
        DrillText.WaitingCost(Racks((5, 10), (2, 13)).Session.Shots).Should().StartWith("On the 2 racks").And.EndWith("7 more.");
        DrillText.WaitingCost(Racks((9, 0), (0, 15)).Session.Shots).Should().BeNull("only a cleared rack shows what waiting cost");
    }

    [Fact]
    public void TenBallByBalls_IsSaidInRacks()
    {
        var drill = DrillCatalog.Find("ten-ball-balls")!;
        var session = new DrillSession { PlannedShots = 10, Shots = [new DrillShot { Points = 7 }, new DrillShot { Points = 4 }] };
        var view = new DrillView(session, drill, DrillScorer.Score(drill, 10, session.Shots));
        DrillText.Next(view).Should().Be("11 so far");
        DrillText.Score(view).Should().Be("Stopped after 2 of 10 racks, with 11");
        DrillText.Misses(drill, view.State.Steps[1]).Should().Be("5.5 a rack on average");
        DrillText.Misses(drill, view.State.Steps[0]).Should().BeNull();
    }

    [Fact]
    public void EqualOffense_IsSaidInInnings()
    {
        var drill = DrillCatalog.Find("equal-offense")!;
        var session = new DrillSession { PlannedShots = 10, Shots = [new DrillShot { Points = 20 }, new DrillShot { Points = 5 }] };
        var view = new DrillView(session, drill, DrillScorer.Score(drill, 10, session.Shots));
        DrillText.Progress(view).Should().Be("2 of 10 innings");
        DrillText.Score(view).Should().Be("Stopped after 2 of 10 innings, with 25");
        DrillText.Misses(drill, view.State.Steps[1]).Should().Be("12.5 an inning on average");
        DrillText.Units(DrillCatalog.Find("cut-ladder")!).Should().Be("shots");
    }

    [Fact]
    public void RunDrills_AreSaidAsAnAverageRun()
    {
        DrillView Runs(params int[] runs)
        {
            var drill = DrillCatalog.Find("rail-cuts")! with { BallsEach = 7 };
            var session = new DrillSession { PlannedShots = 5, Balls = 7, Shots = [.. runs.Select(n => new DrillShot { Points = n })] };
            return new DrillView(session, drill, DrillScorer.Score(drill, 5, session.Shots));
        }

        DrillText.Name(Runs().Drill, null).Should().Be("Rail cuts, 7");
        DrillText.Next(Runs()).Should().Be("First run");
        DrillText.Next(Runs(3, 4)).Should().Be("3.5 a run so far");
        DrillText.Progress(Runs(3, 4)).Should().Be("2 of 5 runs");
        DrillText.Score(Runs(3, 4)).Should().Be("Stopped after 2 of 5 runs, with 7");
        DrillText.Score(Runs(3, 4, 0, 7, 2)).Should().Be("3.2 a run, best 7");
        Runs(3, 4, 0, 7, 2).State.Steps[0].Should().Be(new DrillStep("Runs of 7", 5, 0, 5, 0));
    }
}
