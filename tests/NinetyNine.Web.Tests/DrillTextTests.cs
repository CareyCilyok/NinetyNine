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
}
