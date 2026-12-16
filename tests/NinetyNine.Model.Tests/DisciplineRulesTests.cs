using NinetyNine.Model;

namespace NinetyNine.Model.Tests;

/// <summary>
/// Guards the discipline rules table — the single place that knows how each
/// discipline is scored, so the scoring UI can ask what to record instead of
/// growing a switch per discipline.
/// </summary>
public class DisciplineRulesTests
{
    [Fact]
    public void EveryDeclaredDiscipline_HasRules()
    {
        // A missing entry throws from DisciplineRules.For, which is now on the
        // profile render path — so a discipline added without rules would take
        // out the profile page rather than degrade.
        foreach (var d in Enum.GetValues<GameDiscipline>())
        {
            var act = () => DisciplineRules.For(d);
            act.Should().NotThrow($"{d} must have an entry in the rules table");
        }
    }

    [Fact]
    public void NoDisplayName_LeaksPascalCase()
    {
        // Some names legitimately match their enum member — "Snooker" and
        // "Rotation" are what players call them. What must never appear is a
        // PascalCase compound: "OnePocket", "StraightPool", "EightBall".
        // Detected as an uppercase letter immediately following a lowercase one.
        foreach (var rules in DisciplineRules.AllRules)
        {
            rules.DisplayName.Should().NotBeNullOrWhiteSpace();

            var compound = rules.DisplayName
                .Zip(rules.DisplayName.Skip(1))
                .Any(pair => char.IsLower(pair.First) && char.IsUpper(pair.Second));

            compound.Should().BeFalse(
                $"'{rules.DisplayName}' for {rules.Discipline} reads as an enum name, not a discipline");
        }
    }

    [Fact]
    public void OnlyTheTwoNinetyNineVariants_ArePlayableToday()
    {
        // The rest are declared so the aggregate can be validated against real
        // disciplines. Offering them would be lying about what ships.
        DisciplineRules.Playable.Should().BeEquivalentTo(
            [GameDiscipline.Standard99, GameDiscipline.Efren99]);
    }

    [Fact]
    public void EnumBackingValues_AreStable()
    {
        // Stored by name, so a rename is what breaks data. The numbers stay
        // put as well.
        ((int)GameDiscipline.Standard99).Should().Be(0);
        ((int)GameDiscipline.Efren99).Should().Be(1);
        ((int)GameDiscipline.EightBall).Should().Be(2);
        ((int)GameDiscipline.NineBall).Should().Be(3);
        ((int)GameDiscipline.OnePocket).Should().Be(5);
        ((int)GameDiscipline.StraightPool).Should().Be(6);
        ((int)GameDiscipline.AmericanRotation).Should().Be(11);
        ((int)GameDiscipline.NineBallBanks).Should().Be(12);
    }

    // ─── Scoring shape ────────────────────────────────────────────────────────

    [Fact]
    public void NinetyNine_IsNineFramesDecidedOnScore()
    {
        var rules = DisciplineRules.For(GameDiscipline.Standard99);

        rules.ScoringUnit.Should().Be(ScoringUnit.Frame);
        rules.RackResolution.Should().Be(RackResolution.HighestScore);
        rules.RacksPerGame.Should().Be(9);
        rules.DefaultPointTarget.Should().BeNull("99 is the most a game can score, not a target to reach");
        rules.IsSingleTurnPerRack.Should().BeTrue();
    }

    [Fact]
    public void RotationGames_AreDecidedByPocketingTheWinningBall()
    {
        foreach (var d in new[] { GameDiscipline.EightBall, GameDiscipline.NineBall, GameDiscipline.TenBall })
        {
            var rules = DisciplineRules.For(d);
            rules.ScoringUnit.Should().Be(ScoringUnit.Rack, $"{d} is scored by racks won");
            rules.RackResolution.Should().Be(RackResolution.WinningBall);
            rules.RacksPerGame.Should().BeNull($"{d} races to a target, it has no fixed rack count");
        }
    }

    [Fact]
    public void OnePocket_IsDecidedByABallTargetWithinTheRack()
    {
        var rules = DisciplineRules.For(GameDiscipline.OnePocket);

        rules.RackResolution.Should().Be(RackResolution.TargetWithinRack);
        rules.DefaultPointTarget.Should().Be(8, "eight balls takes a one-pocket rack");
        rules.Tracks(TurnRecording.Safeties).Should().BeTrue(
            "safety play is the substance of one-pocket, not a footnote");
    }

    [Fact]
    public void StraightPool_ScoresByInning_AndItsRacksHaveNoWinner()
    {
        var rules = DisciplineRules.For(GameDiscipline.StraightPool);

        rules.ScoringUnit.Should().Be(ScoringUnit.Inning,
            "runs span racks, so the rack boundary is bookkeeping");
        rules.RackResolution.Should().Be(RackResolution.NoRackWinner);
        rules.DefaultPointTarget.Should().Be(100);
    }

    [Fact]
    public void ThreeCushion_ScoresPointsAndRecordsNoBalls()
    {
        var rules = DisciplineRules.For(GameDiscipline.ThreeCushion);

        rules.Tracks(TurnRecording.Points).Should().BeTrue();
        rules.Tracks(TurnRecording.BallsPocketed).Should().BeFalse(
            "there are no pockets on a carom table");
    }

    // ─── Recording flags ──────────────────────────────────────────────────────

    [Fact]
    public void OnlyNinetyNine_AwardsABreakBonus()
    {
        var withBreakBonus = DisciplineRules.AllRules
            .Where(r => r.Tracks(TurnRecording.BreakBonus))
            .Select(r => r.Discipline);

        withBreakBonus.Should().BeEquivalentTo(
            [GameDiscipline.Standard99, GameDiscipline.Efren99],
            "the break bonus is a NinetyNine rule, not a pool-wide one");
    }

    [Fact]
    public void EveryDiscipline_RecordsSomething()
    {
        DisciplineRules.AllRules.Should().OnlyContain(
            r => r.Records != TurnRecording.None,
            "a discipline that records nothing cannot be scored");
    }

    // ─── Corrections from domain review ───────────────────────────────────────

    [Fact]
    public void NinetyNine_TracksPoints_BecauseTheNineScoresTwo()
    {
        // The table originally omitted Points for NinetyNine while
        // RackProjection maps Frame.BallCount straight onto Turn.Points.
        // BallCount is ball-derived POINTS, not a ball count.
        foreach (var d in new[] { GameDiscipline.Standard99, GameDiscipline.Efren99 })
        {
            DisciplineRules.For(d).Tracks(TurnRecording.Points).Should().BeTrue(
                $"{d} scores the 9-ball as 2, so balls do not map 1:1 to points");
        }
    }

    [Fact]
    public void Snooker_TracksBallsPocketed()
    {
        // Without it there is no break reconstruction, no reds-remaining and
        // no way to validate a visit.
        DisciplineRules.For(GameDiscipline.Snooker)
            .Tracks(TurnRecording.BallsPocketed).Should().BeTrue();
    }

    [Fact]
    public void DisciplinesThatSpotBallsOnAFoul_TrackPoints()
    {
        // One-pocket and bank pool return a ball to the table on a foul, so a
        // turn's net score is not the count of BallsPocketed.
        foreach (var d in new[] { GameDiscipline.OnePocket, GameDiscipline.BankPool })
        {
            DisciplineRules.For(d).Tracks(TurnRecording.Points).Should().BeTrue(
                $"{d} spots a ball back on a foul, so net score != balls pocketed");
        }
    }

    [Fact]
    public void OnePocket_TracksBreakAndRun_ForEightAndOut()
    {
        DisciplineRules.For(GameDiscipline.OnePocket)
            .Tracks(TurnRecording.BreakAndRun).Should().BeTrue(
                "'eight-and-out' is one-pocket's break-and-run");
    }

    [Fact]
    public void DisciplinesWithInningStats_TrackInnings()
    {
        // Every discipline whose headline stats are per-inning must say so,
        // or the UI has no way to know to count them.
        foreach (var d in new[]
                 {
                     GameDiscipline.EightBall, GameDiscipline.NineBall,
                     GameDiscipline.OnePocket, GameDiscipline.StraightPool,
                     GameDiscipline.ThreeCushion,
                 })
        {
            DisciplineRules.For(d).Tracks(TurnRecording.Innings)
                .Should().BeTrue($"{d} reports per-inning statistics");
        }
    }
}
