using NinetyNine.Model;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

/// <summary>
/// The guides say in words what the engine does. These hold the two together:
/// each claim that rests on a default is played out, so changing the default
/// fails here until the guide is changed too.
/// </summary>
public class GameGuidesTests
{
    private static string TextOf(GameDiscipline game) =>
        string.Join("\n", GameGuides.Guides.Single(g => g.Games.Contains(game)).Sections.SelectMany(s => s.Points));

    private static RackState Play(GameDiscipline game, params TableEvent[] events)
    {
        var setup = new RackSetup { Discipline = game, Options = RuleSet.For(game).DefaultOptions, Seats = 2 };
        var replay = RackEngine.Replay(setup, events);
        replay.Succeeded.Should().BeTrue(replay.Problem?.Message);
        return replay.State;
    }

    private static TableEvent Break(BreakOutcome outcome, params int[] balls) =>
        new() { Kind = TableEventKind.Break, Break = outcome, Balls = [.. balls] };

    private static TableEvent Balls(params int[] balls) => new() { Kind = TableEventKind.Balls, Balls = [.. balls] };

    private static TableEvent Foul(FoulKind kind = FoulKind.Standard) => new() { Kind = TableEventKind.Foul, Foul = kind };

    private static readonly TableEvent Miss = new() { Kind = TableEventKind.Miss };

    [Fact]
    public void EveryGameTheAppScores_HasOneGuide()
    {
        foreach (var game in RaceText.Games.Concat(DisciplineRules.Playable).Distinct())
        {
            GameGuides.Guides.Count(g => g.Games.Contains(game)).Should().Be(1, $"{game} needs a guide");
            GameGuides.UrlFor(game).Should().StartWith("/how-to-play/");
        }
        GameGuides.Guides.Select(g => g.Slug).Should().OnlyHaveUniqueItems();
        GameGuides.Guides.Should().OnlyContain(g => g.Sections.Count > 0 && g.Sections.All(s => s.Points.Count > 0));
    }

    [Fact]
    public void AFrameOf99_IsWorthWhatTheGuideSays()
    {
        new Frame { BreakBonus = 1, BallCount = 10 }.IsValidScore.Should().BeTrue();
        new Frame { BreakBonus = 1, BallCount = 11 }.IsValidScore.Should().BeFalse();
        TextOf(GameDiscipline.Standard99).Should().Contain("11 at most").And.Contain("The 9 is worth 2");
    }

    [Fact]
    public void EightBall_AsWritten()
    {
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Legal, 8)).WinningSeat.Should().Be(0, "the 8 on a legal break wins");
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Scratch, 8)).WinningSeat.Should().Be(1, "the 8 with a scratch loses");
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Legal, 1)).Groups.Should().OnlyContain(g => g == null);
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Illegal)).Choices.Should().HaveCount(3);
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Scratch)).BallInHand.Should().Be(BallInHand.BehindHeadString);
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Legal), Foul()).BallInHand.Should().Be(BallInHand.Anywhere);
        Play(GameDiscipline.EightBall, Break(BreakOutcome.Legal, 1), Balls(2), Balls(8)).WinningSeat.Should().Be(1);
        RuleSet.For(GameDiscipline.EightBall).DefaultOptions.ThreeFouls.Should().BeFalse();
    }

    [Theory, InlineData(GameDiscipline.NineBall, 9, true), InlineData(GameDiscipline.TenBall, 10, false)]
    public void NineAndTenBall_DifferAsWritten(GameDiscipline game, int money, bool early)
    {
        Play(game, Break(BreakOutcome.Legal, money)).IsOver.Should().Be(early);
        Play(game, Break(BreakOutcome.Legal, 1), Balls(money)).IsOver.Should().Be(early);
        Play(game, Break(BreakOutcome.Legal, 1)).PushOutAvailable.Should().BeTrue();
        Play(game, Break(BreakOutcome.Legal, 1), Foul()).BallInHand.Should().Be(BallInHand.Anywhere);

        // Seat 0 fouls three times running; seat 1 misses in between.
        Play(game, Break(BreakOutcome.Legal, 1), Foul(), Miss, Foul(), Miss, Foul()).WinningSeat.Should().Be(1);
    }

    [Theory]
    [InlineData(GameDiscipline.OnePocket, 8)]
    [InlineData(GameDiscipline.NineBallBanks, 5)]
    [InlineData(GameDiscipline.BankPool, 8)]
    public void OwedBalls_AsWritten(GameDiscipline game, int target)
    {
        RuleSet.For(game).DefaultRackTarget.Should().Be(target);
        TextOf(game).Should().Contain($"{target} ");
        var owing = Play(game, Break(BreakOutcome.Legal), Foul(FoulKind.Scratch));
        owing.Scores[1].Should().Be(-1);
        owing.BallInHand.Should().Be(BallInHand.BehindHeadString);
        Play(game, Break(BreakOutcome.Legal), Foul()).BallInHand.Should().Be(BallInHand.None);

        var options = RuleSet.For(game).DefaultOptions;
        (options.OwedBallsLose, options.OwedBallsCancel, options.RebreakOnOwnPocketBreak).Should().Be((null, false, false));
    }

    [Fact]
    public void StraightPool_AsWritten()
    {
        Play(GameDiscipline.StraightPool, Break(BreakOutcome.Illegal)).Scores[0].Should().Be(-2);
        var state = Play(GameDiscipline.StraightPool,
            Break(BreakOutcome.Legal), Miss, Foul(), Miss, Foul(), Miss, Foul());
        state.Scores[0].Should().Be(-3 - 15);
        (state.Phase, state.SeatToAct).Should().Be((RackPhase.Break, 0));
    }

    [Fact]
    public void BothRotations_AsWritten()
    {
        var rotation = Play(GameDiscipline.Rotation, Break(BreakOutcome.Legal, 15), Foul());
        rotation.Scores.Should().Equal(15, 0);
        rotation.Choices.Should().BeEquivalentTo([TableChoice.Play, TableChoice.PassBack]);
        TextOf(GameDiscipline.Rotation).Should().Contain("61 points");

        var american = Play(GameDiscipline.AmericanRotation, Break(BreakOutcome.Legal));
        (american.SeatToAct, american.BallInHand).Should().Be((0, BallInHand.Anywhere), "the breaker keeps the table after a dry break");
        Play(GameDiscipline.AmericanRotation, Break(BreakOutcome.Legal), Foul() with { Balls = [15] }).Scores.Should().Equal(0, 2);
        Play(GameDiscipline.AmericanRotation, Break(BreakOutcome.Legal), Miss with { Balls = [15] }).PointsWaiting.Should().Be(2);
        TextOf(GameDiscipline.AmericanRotation).Should().Contain("A rack holds 20");
    }

    [Fact]
    public void ASpotBall_AsWritten()
    {
        RackState With(params TableEvent[] events)
        {
            var setup = new RackSetup
            {
                Discipline = GameDiscipline.NineBall,
                Seats = 2,
                Spots = [new SpotBalls { Balls = [8] }, null],
            };
            return RackEngine.Replay(setup, events).State;
        }

        With(Break(BreakOutcome.Legal, 1), Balls(8)).WinningSeat.Should().Be(0);
        With(Break(BreakOutcome.Legal), Balls(8)).IsOver.Should().BeFalse("the other player made it");
        var fouled = With(Break(BreakOutcome.Legal, 1), Foul() with { Balls = [8] });
        (fouled.IsOver, fouled.BallsOnTable.Contains(8)).Should().Be((false, false));
    }

    [Fact]
    public void ThreeFoulsAtAmericanRotation_CostNothingExtra() =>
        Play(GameDiscipline.AmericanRotation, Break(BreakOutcome.Legal), Foul(), Miss, Foul(), Miss, Foul())
            .Should().Match<RackState>(s => !s.IsOver && s.Scores.All(x => x == 0));

    /// <summary>The owner asked for two at most, and none for 99 until its rules are settled.</summary>
    [Fact]
    public void EveryGameBut99_LinksToItsPublishedRules()
    {
        var credited = Credits.Groups.SelectMany(g => g.Credits).Select(c => c.Url).ToHashSet();
        foreach (var guide in GameGuides.Guides.Where(g => g.Games.Count > 0))
        {
            if (guide.Slug == "99")
            {
                guide.OfficialRules.Should().BeEmpty();
                continue;
            }
            guide.OfficialRules.Should().HaveCountGreaterThan(0).And.HaveCountLessThan(3);
            foreach (var rules in guide.OfficialRules)
            {
                rules.Url.Should().StartWith("https://");
                credited.Should().Contain(rules.Url, "a source in use is credited");
            }
        }
    }
}
