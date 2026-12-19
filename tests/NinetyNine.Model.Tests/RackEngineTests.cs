using static NinetyNine.Model.TableEvent;

namespace NinetyNine.Model.Tests;

/// <summary>
/// Written-out racks for every supported game, scored by hand from the
/// published rules (docs/design/practice-games/04-game-rules-matrix.md). Each
/// test reads as a score sheet: if one looks wrong to a player, the engine is
/// wrong.
/// </summary>
public class RackEngineTests
{
    private static RackSetup Setup(GameDiscipline game, SessionOptions? options = null) =>
        new() { Discipline = game, Options = options ?? RuleSet.For(game).DefaultOptions };

    private static RackSetup Ghost(GameDiscipline game, SessionOptions? options = null) =>
        Setup(game, options) with { GhostSeat = 1 };

    private static RackState Play(RackSetup setup, params TableEvent[] events)
    {
        var replay = RackEngine.Replay(setup, events);
        replay.Problem.Should().BeNull($"event {replay.FailedAt} should be allowed");
        return replay.State;
    }

    private static void Refused(string code, RackSetup setup, params TableEvent[] events)
    {
        var replay = RackEngine.Replay(setup, events);
        replay.Problem?.Code.Should().Be(code);
        replay.FailedAt.Should().Be(events.Length - 1, "only the last event should be refused");
    }

    private static void Won(RackState state, int seat, RackEndReason reason)
    {
        state.IsOver.Should().BeTrue();
        state.WinningSeat.Should().Be(seat);
        state.EndReason.Should().Be(reason);
        state.Turns.Should().OnlyContain(t => t.IsComplete);
    }

    // ── 9-ball ───────────────────────────────────────────────────────────────

    [Fact]
    public void NineBall_PushOutHandedBack_ThenWonOnACombination()
    {
        var state = Play(Setup(GameDiscipline.NineBall),
            BreakShot(BreakOutcome.Legal, 4),   // seat 0 makes the 4 and keeps the table
            Pushed(),                           // and pushes out
            Chose(TableChoice.PassBack),        // seat 1 makes them shoot again
            Pocketed(1, 9));                    // 1, then the 9 off it

        Won(state, 0, RackEndReason.WinningBall);
        state.Turns.Select(t => t.Seat).Should().Equal(0, 0);
        state.Turns.Select(t => t.EndReason).Should().Equal(TurnEndReason.PushOut, TurnEndReason.RackCleared);
    }

    [Fact]
    public void NineBall_PushOut_IsOnlyForTheShotAfterALegalBreak()
    {
        var setup = Setup(GameDiscipline.NineBall);

        // A dry break: the incoming player may push instead.
        Play(setup, BreakShot(), Pushed()).SeatToAct.Should().Be(0);
        Refused("NoPushOut", setup, BreakShot(BreakOutcome.Legal, 4), Pocketed(1), Pushed());
        Refused("NoPushOut", setup, BreakShot(BreakOutcome.Scratch), Pushed());
    }

    [Fact]
    public void NineBall_NineOnTheBreak_WinsOrIsSpotted()
    {
        Won(Play(Setup(GameDiscipline.NineBall), BreakShot(BreakOutcome.Legal, 9)),
            0, RackEndReason.WinningBall);

        var spotted = Play(Setup(GameDiscipline.NineBall, new SessionOptions { NineOnBreakWins = false }),
            BreakShot(BreakOutcome.Legal, 9));
        spotted.IsOver.Should().BeFalse();
        spotted.SeatToAct.Should().Be(0);
        spotted.BallsOnTable.Should().Contain(9);
    }

    [Fact]
    public void NineBall_Foul_GivesBallInHandAnywhere_AndSpotsOnlyTheNine()
    {
        var state = Play(Setup(GameDiscipline.NineBall),
            BreakShot(),
            Fouled(FoulKind.Scratch, 1, 9));

        state.SeatToAct.Should().Be(0);
        state.BallInHand.Should().Be(BallInHand.Anywhere);
        state.BallsOnTable.Should().NotContain(1).And.Contain(9);
        state.Turns[1].BallsPocketed.Should().BeEmpty("balls on a foul are not credited");
    }

    [Fact]
    public void NineBall_ThirdFoulInARow_LosesTheRack()
    {
        var state = Play(Setup(GameDiscipline.NineBall),
            BreakShot(BreakOutcome.Scratch),    // seat 0: one
            Missed(),
            Fouled(),                           // two
            Safe(),
            Fouled());                          // three

        Won(state, 1, RackEndReason.ThreeFouls);
        state.Turns[^1].EndReason.Should().Be(TurnEndReason.LostRack);
    }

    [Fact]
    public void NineBall_ThirdFoul_DoesNotCountWithoutAWarning_OrAfterALegalShot()
    {
        var setup = Setup(GameDiscipline.NineBall);

        var unwarned = Play(setup,
            BreakShot(BreakOutcome.Scratch), Missed(), Fouled(), Missed(),
            Fouled() with { Unwarned = true });
        unwarned.IsOver.Should().BeFalse();
        unwarned.ConsecutiveFouls[0].Should().Be(2, "it counts as the second (WPA 3.13)");

        Play(setup, BreakShot(BreakOutcome.Scratch), Missed(), Fouled(), Missed(), Missed(), Missed(), Fouled())
            .ConsecutiveFouls[0].Should().Be(1, "the legal miss in between started the count again");
    }

    [Fact]
    public void NineBall_AnyBallMadeLegally_KeepsTheTurnGoing()
    {
        Refused("BallsCount", Setup(GameDiscipline.NineBall), BreakShot(), Missed(3));
        Refused("BallNotOnTable", Setup(GameDiscipline.NineBall), BreakShot(BreakOutcome.Legal, 3), Pocketed(3));
    }

    // ── 10-ball ──────────────────────────────────────────────────────────────

    [Fact]
    public void TenBall_AnEarlyTen_IsSpotted_AndTheRunGoesOn()
    {
        var state = Play(Setup(GameDiscipline.TenBall),
            BreakShot(BreakOutcome.Legal, 2, 10),
            Pocketed(1, 10));                   // 1, then the 10 off the 3

        state.IsOver.Should().BeFalse();
        state.SeatToAct.Should().Be(0);
        state.BallsOnTable.Should().Equal(3, 4, 5, 6, 7, 8, 9, 10);

        Won(Play(Setup(GameDiscipline.TenBall),
                BreakShot(BreakOutcome.Legal, 2, 10), Pocketed(1, 10), Pocketed(3, 4, 5, 6, 7, 8, 9, 10)),
            0, RackEndReason.WinningBall);
    }

    /// <summary>CSI 4-1, 4-3.3 and 4-5.2: any called 10 after the break wins; on the break, or uncalled, it is spotted.</summary>
    [Fact]
    public void TenBall_WithEarlyTenWins_ACalledTenWinsAtAnyTime_ButNotOnTheBreak()
    {
        var csi = Setup(GameDiscipline.TenBall, new SessionOptions { EarlyTenWins = true });

        var broke = Play(csi, BreakShot(BreakOutcome.Legal, 2, 10));
        (broke.IsOver, broke.SeatToAct).Should().Be((false, 0));
        broke.BallsOnTable.Should().Contain(10);

        Won(Play(csi, BreakShot(BreakOutcome.Legal, 2), Pocketed(1, 10)), 0, RackEndReason.WinningBall);

        // Fell without the called shot, or on a foul or a push-out: spotted.
        foreach (var end in new[] { Missed(10), Fouled(FoulKind.Standard, 10), Pushed(10) })
        {
            var state = Play(csi, BreakShot(BreakOutcome.Legal, 2), end);
            state.IsOver.Should().BeFalse();
            state.BallsOnTable.Should().Contain(10);
        }

        RuleSet.For(GameDiscipline.TenBall).DefaultOptions.EarlyTenWins.Should().BeFalse("the WPA rule is the default");
    }

    [Fact]
    public void TenBall_WrongPocket_LetsTheOpponentChooseWhoShoots()
    {
        var setup = Setup(GameDiscipline.TenBall);
        TableEvent[] upTo = [BreakShot(), Missed(1)];

        var waiting = Play(setup, upTo);
        waiting.SeatToAct.Should().Be(0);
        waiting.Choices.Should().Equal(TableChoice.Play, TableChoice.PassBack);
        waiting.BallsOnTable.Should().NotContain(1, "it stays down");

        Play(setup, [.. upTo, Chose(TableChoice.Play)]).SeatToAct.Should().Be(0);
        Play(setup, [.. upTo, Chose(TableChoice.PassBack)]).SeatToAct.Should().Be(1);
        Refused("ChoiceNeeded", setup, [.. upTo, Missed()]);
    }

    // ── 8-ball ───────────────────────────────────────────────────────────────

    [Fact]
    public void EightBall_IllegalBreak_BrokenAgainByTheOtherPlayer_WhoRunsOut()
    {
        var state = Play(Setup(GameDiscipline.EightBall),
            BreakShot(BreakOutcome.Illegal),
            Chose(TableChoice.RebreakSelf),     // seat 1 racks and breaks
            BreakShot(BreakOutcome.Legal, 12),  // the table is still open
            Pocketed(3),                        // seat 1 takes solids
            RanOut());

        Won(state, 1, RackEndReason.WinningBall);
        state.BreakingSeat.Should().Be(1);
        state.Groups.Should().Equal(BallGroup.Stripes, BallGroup.Solids);
        state.Turns.Where(t => t.IsBreak).Should().HaveCount(2);
        state.Turns[^1].BallsPocketed.Should().BeEquivalentTo([12, 3, 1, 2, 4, 5, 6, 7, 8]);
        state.BallsOnTable.Should().Equal(9, 10, 11, 13, 14, 15);
    }

    [Fact]
    public void EightBall_AnEarlyEight_Loses()
    {
        var setup = Setup(GameDiscipline.EightBall);
        Won(Play(setup, BreakShot(BreakOutcome.Legal, 1), Pocketed(2, 8)), 1, RackEndReason.EightLost);

        // Groups cleared, but it dropped in the wrong pocket, or on a foul.
        TableEvent[] onTheEight = [BreakShot(BreakOutcome.Legal, 1), Pocketed(2, 3, 4, 5, 6, 7)];
        Won(Play(setup, [.. onTheEight, Missed(8)]), 1, RackEndReason.EightLost);
        Won(Play(setup, [.. onTheEight, Fouled(FoulKind.Scratch, 8)]), 1, RackEndReason.EightLost);
        Won(Play(setup, [.. onTheEight, Pocketed(8)]), 0, RackEndReason.WinningBall);
    }

    [Fact]
    public void EightBall_EightOnTheBreak_WinsByDefault_OrIsTheBreakersChoiceByTheWpa()
    {
        RuleSet.For(GameDiscipline.EightBall).DefaultOptions.EightOnBreak.Should().Be(EightOnBreak.Wins, "owner, 2026-12-18");
        Won(Play(Setup(GameDiscipline.EightBall), BreakShot(BreakOutcome.Legal, 8)), 0, RackEndReason.WinningBall);
        Won(Play(Setup(GameDiscipline.EightBall), BreakShot(BreakOutcome.Scratch, 8, 3)), 1, RackEndReason.EightLost);
        Won(Play(Ghost(GameDiscipline.EightBall), BreakShot(BreakOutcome.Scratch, 8)), 1, RackEndReason.EightLost);

        // WPA 4.7: the breaker spots it and plays on, or breaks again.
        var setup = Setup(GameDiscipline.EightBall,
            RuleSet.For(GameDiscipline.EightBall).DefaultOptions with { EightOnBreak = EightOnBreak.BreakerChooses });

        var spotted = Play(setup, BreakShot(BreakOutcome.Legal, 8, 5), Chose(TableChoice.SpotAndPlay));
        spotted.SeatToAct.Should().Be(0);
        spotted.BallsOnTable.Should().Contain(8).And.NotContain(5);
        spotted.Turns.Should().ContainSingle();

        var again = Play(setup, BreakShot(BreakOutcome.Legal, 8, 5), Chose(TableChoice.RebreakSelf));
        again.Phase.Should().Be(RackPhase.Break);
        again.SeatToAct.Should().Be(0);
        again.BallsOnTable.Should().HaveCount(15);
        again.Turns[0].BallsPocketed.Should().BeEmpty("that break no longer counts");
    }

    [Fact]
    public void EightBall_HasNoThreeFoulRule_AndTheFoulPlacementIsAnOption()
    {
        TableEvent[] events =
            [BreakShot(BreakOutcome.Scratch), Missed(), Fouled(), Missed(), Fouled(), Missed(), Fouled()];

        var state = Play(Setup(GameDiscipline.EightBall), events);
        state.IsOver.Should().BeFalse();
        state.BallInHand.Should().Be(BallInHand.Anywhere);

        Play(Setup(GameDiscipline.EightBall,
                new SessionOptions { ThreeFouls = false, EightBallFoulsBehindHeadString = true }), events)
            .BallInHand.Should().Be(BallInHand.BehindHeadString);
    }

    [Fact]
    public void EightBall_PocketingTheOtherPlayersBall_IsNotAnotherShot()
    {
        var setup = Setup(GameDiscipline.EightBall);
        Refused("NotYourBall", setup, BreakShot(BreakOutcome.Legal, 1), Pocketed(2), Pocketed(9));

        var state = Play(setup, BreakShot(BreakOutcome.Legal, 1), Pocketed(2), Missed(9));
        state.SeatToAct.Should().Be(1);
        state.BallsOnTable.Should().NotContain(9);
    }

    // ── The ghost ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(GameDiscipline.EightBall)]
    [InlineData(GameDiscipline.NineBall)]
    [InlineData(GameDiscipline.TenBall)]
    public void Ghost_OneTapWinsOrLosesTheRack(GameDiscipline game)
    {
        var afterBreak = Play(Ghost(game), BreakShot());
        afterBreak.SeatToAct.Should().Be(0, "a dry break does not end the turn");
        afterBreak.BallInHand.Should().Be(BallInHand.Anywhere);

        Won(Play(Ghost(game), BreakShot(), RanOut()), 0, RackEndReason.WinningBall);
        Won(Play(Ghost(game), BreakShot(), Missed()), 1, RackEndReason.GhostWon);
        Won(Play(Ghost(game), BreakShot(), Fouled()), 1, RackEndReason.GhostWon);
        Play(Ghost(game), BreakShot(BreakOutcome.Scratch)).IsOver.Should().BeFalse();
        Refused("NoPushOut", Ghost(game), BreakShot(), Pushed());
    }

    [Fact]
    public void Ghost_HarderVersion_HasNoBallInHand_AndAScratchLoses()
    {
        var hard = new SessionOptions { NoBallInHandAfterBreak = true, GhostWinsOnBreakScratch = true };

        Play(Ghost(GameDiscipline.NineBall, hard), BreakShot()).BallInHand.Should().Be(BallInHand.None);
        Play(Ghost(GameDiscipline.NineBall, hard), BreakShot(BreakOutcome.Scratch)).WinningSeat.Should().Be(1);
    }

    // ── Spots at 9-ball and 10-ball ──────────────────────────────────────────

    private static RackSetup Spotted(GameDiscipline game, SpotBalls spot) => Setup(game) with { Spots = [null, spot] };

    [Fact]
    public void TheSixOut_WinsForThePlayerWhoHasIt_AndNotForTheOther()
    {
        var setup = Spotted(GameDiscipline.NineBall, new SpotBalls { Balls = [6, 7, 8] });

        Won(Play(setup, BreakShot(), Pocketed(1, 7)), 1, RackEndReason.SpotBall);
        Won(Play(setup, BreakShot(), Pocketed(9)), 1, RackEndReason.WinningBall);
        Refused("AfterTheWin", setup, BreakShot(), Pocketed(6, 7));

        var theirs = Play(setup, BreakShot(BreakOutcome.Legal, 1), Pocketed(2, 6, 7));
        theirs.IsOver.Should().BeFalse("seat 0 gave the spot and does not have it");
        Won(Play(setup, BreakShot(BreakOutcome.Legal, 1), Pocketed(6), Missed(), Pocketed(8)), 1, RackEndReason.SpotBall);
    }

    [Fact]
    public void AWildBall_OnTheBreak_DoesWhatTheNineWould()
    {
        var setup = Spotted(GameDiscipline.NineBall, new SpotBalls { Balls = [8] }) with { BreakingSeat = 1 };
        Won(Play(setup, BreakShot(BreakOutcome.Legal, 8)), 1, RackEndReason.SpotBall);
        Play(setup, BreakShot(BreakOutcome.Scratch, 8)).IsOver.Should().BeFalse();

        var spotted = setup with { Options = setup.Options with { NineOnBreakWins = false } };
        Play(spotted, BreakShot(BreakOutcome.Legal, 8)).IsOver.Should().BeFalse();
    }

    [Theory]
    [InlineData(GameDiscipline.NineBall)]
    [InlineData(GameDiscipline.TenBall)]
    public void TheLastThree_WinsOnAnyBall_OnceThreeAreLeft(GameDiscipline game)
    {
        var setup = Spotted(game, new SpotBalls { Last = 3 });
        var fourLeft = Enumerable.Range(1, RuleSet.For(game).BallsRacked - 4).ToArray();
        var next = fourLeft.Length + 1;

        Play(setup, BreakShot(), Pocketed(fourLeft), Pocketed(next)).IsOver.Should().BeFalse("four were left");
        Won(Play(setup, BreakShot(), Pocketed(fourLeft), Pocketed(next, next + 1)), 1, RackEndReason.SpotBall);

        // Seat 0 gets there first but has no spot.
        Play(setup, BreakShot(BreakOutcome.Legal, 1), Pocketed([.. fourLeft.Skip(1), next, next + 1]))
            .IsOver.Should().BeFalse();
    }

    [Fact]
    public void TheLastThree_AtTenBall_CountsAnEarlyTen()
    {
        var setup = Spotted(GameDiscipline.TenBall, new SpotBalls { Last = 3 });
        Won(Play(setup, BreakShot(), Pocketed(1, 2, 3, 4, 5, 6, 7), Pocketed(10)), 1, RackEndReason.SpotBall);
    }

    [Fact]
    public void RunningOut_IsStillARunOut_WithASpot() =>
        Won(Play(Spotted(GameDiscipline.NineBall, new SpotBalls { Balls = [8] }), BreakShot(), RanOut()),
            1, RackEndReason.WinningBall);

    // ── One Pocket ───────────────────────────────────────────────────────────

    [Fact]
    public void OnePocket_AtTenSeven_TheFirstBallIsSpotted_SoTheRackAlwaysHasAWinner()
    {
        var setup = Setup(GameDiscipline.OnePocket) with { RackTargets = [10, 7] };

        var one = Play(setup, BreakCount(1));
        one.Scores[0].Should().Be(1);
        one.CountOnTable.Should().Be(15, "the first ball counts and is spotted");
        Play(setup, BreakCount(2)).CountOnTable.Should().Be(14);
        Play(setup, BreakCount(1), Fouled()).CountOnTable.Should().Be(15, "there was no ball of theirs to spot");
        Play(setup, BreakCount(2), Fouled()).CountOnTable.Should().Be(15);

        // Nine and six is every ball but one, and that one wins for either.
        TableEvent[] close = [BreakCount(9), Missed(), PocketedCount(6), Missed()];
        Play(setup, close).CountOnTable.Should().Be(1);
        Won(Play(setup, [.. close, PocketedCount(1)]), 0, RackEndReason.TargetReached);
        Won(Play(setup, [.. close, Missed(), PocketedCount(1)]), 1, RackEndReason.TargetReached);
    }

    [Fact]
    public void OnePocket_AtNineSeven_ADebtIsRepaidFirst_AndABallInTheWrongPocketWinsItForTheOpponent()
    {
        var setup = Setup(GameDiscipline.OnePocket) with { RackTargets = [9, 7] };

        TableEvent[] events =
        [
            BreakCount(0),
            Safe(),
            Fouled(FoulKind.Scratch),           // seat 0 has nothing to give back
        ];
        var owing = Play(setup, events);
        owing.Scores.Should().Equal(-1, 0);
        owing.BallInHand.Should().Be(BallInHand.BehindHeadString);
        owing.CountOnTable.Should().Be(15);

        events = [.. events, PocketedCount(6), Missed(), PocketedCount(1), Missed()];
        var repaid = Play(setup, events);
        repaid.Scores.Should().Equal(0, 6);
        repaid.CountOnTable.Should().Be(9, "the ball that paid the debt went back on the table");

        events = [.. events, Safe(), MissedCount(opponent: 1)];
        var state = Play(setup, events);
        Won(state, 1, RackEndReason.TargetReached);
        state.Scores.Should().Equal(0, 7);
        state.Turns[^1].Seat.Should().Be(0, "seat 1 won without shooting");
        state.Turns[^1].EndReason.Should().Be(TurnEndReason.LostRack);
    }

    [Fact]
    public void OnePocket_BothWinningBallsOnOneStroke_GoesToTheShooter()
    {
        var setup = Setup(GameDiscipline.OnePocket) with { RackTargets = [2, 2] };
        Won(Play(setup, BreakCount(1, opponent: 1), PocketedCount(1, opponent: 1)),
            0, RackEndReason.TargetReached);
    }

    [Fact]
    public void OnePocket_FoulWithABallInTheOpponentsPocket_CountsForThem_UnlessItWasAScratch()
    {
        var setup = Setup(GameDiscipline.OnePocket);
        Play(setup, BreakCount(1), Fouled() with { OpponentCount = 1 }).Scores.Should().Equal(0, 1);
        Play(setup, BreakCount(1), Fouled(FoulKind.Scratch) with { OpponentCount = 1 })
            .Scores.Should().Equal(0, 0);
    }

    // ── Owed balls: the three ways to play them, and the two together ─────────

    private static readonly GameDiscipline[] OwingGames =
        [GameDiscipline.OnePocket, GameDiscipline.NineBallBanks, GameDiscipline.BankPool];

    public static TheoryData<GameDiscipline> GamesWithOwedBalls => [.. OwingGames];

    private static RackSetup Owing(GameDiscipline game, bool cancel, int? limit) =>
        Setup(game, new SessionOptions { OwedBallsCancel = cancel, OwedBallsLose = limit, ThreeFouls = false });

    /// <summary>Seat 0 scratches on the break, then both sides foul in turn.</summary>
    private static TableEvent[] FoulsInTurn(int more) =>
        [BreakCount(0, BreakOutcome.Scratch), .. Enumerable.Repeat(Fouled(), more)];

    /// <summary>Seat 0 fouls every time; seat 1 plays safe.</summary>
    private static TableEvent[] SeatZeroFouls(int times) =>
        [BreakCount(0, BreakOutcome.Scratch), .. Enumerable.Range(1, times - 1).SelectMany(_ => new[] { Safe(), Fouled() })];

    [Theory, MemberData(nameof(GamesWithOwedBalls))]
    public void OwedBalls_ByDefault_HaveNoLimit_AndNothingCancels(GameDiscipline game)
    {
        var defaults = RuleSet.For(game).DefaultOptions;
        defaults.OwedBallsLose.Should().BeNull();
        defaults.OwedBallsCancel.Should().BeFalse();

        var setup = Owing(game, cancel: false, limit: null);
        Play(setup, FoulsInTurn(5)).Scores.Should().Equal(-3, -3);

        var deep = Play(setup, SeatZeroFouls(12));
        deep.Scores[0].Should().Be(-12);
        deep.IsOver.Should().BeFalse();
    }

    [Theory, MemberData(nameof(GamesWithOwedBalls))]
    public void OwedBalls_Cancelling_TakesOneFromEachSide_AndThereIsNoLimit(GameDiscipline game)
    {
        var setup = Owing(game, cancel: true, limit: null);

        var even = Play(setup, FoulsInTurn(1));
        even.Scores.Should().Equal(0, 0);
        even.JustCancelled.Should().Be(1);
        even.CountOnTable.Should().Be(RuleSet.For(game).BallsRacked, "a cancelled ball is never spotted");

        // Seat 0 owes three, then seat 1 fouls: three against one leaves two.
        var partly = Play(setup, [.. SeatZeroFouls(3), Fouled()]);
        partly.Scores.Should().Equal(-2, 0);
        Play(setup, [.. SeatZeroFouls(3), Fouled(), Safe()]).JustCancelled.Should().Be(0, "only the foul cancelled anything");

        Play(setup, SeatZeroFouls(12)).IsOver.Should().BeFalse();
    }

    [Theory, MemberData(nameof(GamesWithOwedBalls))]
    public void OwedBalls_FiveLoses_ButBothSidesCanOwe(GameDiscipline game)
    {
        var setup = Owing(game, cancel: false, limit: 5);

        var both = Play(setup, FoulsInTurn(7));
        both.Scores.Should().Equal([-4, -4], "nothing cancels under this rule");
        both.IsOver.Should().BeFalse();

        var lost = Play(setup, FoulsInTurn(8));
        Won(lost, 1, RackEndReason.OwedTooMany);
        lost.Scores.Should().Equal(-5, -4);
    }

    [Theory, MemberData(nameof(GamesWithOwedBalls))]
    public void OwedBalls_DerbyCity_PlaysBothRulesTogether(GameDiscipline game)
    {
        var setup = Owing(game, cancel: true, limit: 5);
        Play(setup, FoulsInTurn(9)).Scores.Should().Equal(0, 0);
        Play(setup, SeatZeroFouls(4)).IsOver.Should().BeFalse();
        Won(Play(setup, SeatZeroFouls(5)), 1, RackEndReason.OwedTooMany);
    }

    [Fact]
    public void Banks_CanBeRunOut()
    {
        var state = Play(Setup(GameDiscipline.NineBallBanks), BreakCount(1), RanOut());
        Won(state, 0, RackEndReason.TargetReached);
        state.Scores.Should().Equal(5, 0);
    }

    [Fact]
    public void OnePocket_Stalemate_RacksAgainAndKeepsScoresAndDebts()
    {
        var state = Play(Setup(GameDiscipline.OnePocket),
            BreakCount(3), Missed(), Fouled(), Rerack(breaker: 1));

        state.Scores.Should().Equal(3, -1);
        state.CountOnTable.Should().Be(15);
        state.Phase.Should().Be(RackPhase.Break);
        state.SeatToAct.Should().Be(1);
    }

    [Fact]
    public void OnePocket_BallInOwnPocketOnTheBreak_CanMeanBreakAgain()
    {
        var setup = Setup(GameDiscipline.OnePocket, new SessionOptions { RebreakOnOwnPocketBreak = true });
        var state = Play(setup, BreakCount(1));
        state.Phase.Should().Be(RackPhase.Break);
        state.SeatToAct.Should().Be(0);
        state.Scores.Should().Equal(0, 0);
    }

    // ── Banks ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(GameDiscipline.NineBallBanks, 5)]
    [InlineData(GameDiscipline.BankPool, 8)]
    public void Banks_FirstToTheTarget_BreakBallsDoNotScore(GameDiscipline game, int target)
    {
        var setup = Setup(game);
        var afterBreak = Play(setup, BreakCount(2));
        afterBreak.SeatToAct.Should().Be(0);
        afterBreak.Scores.Should().Equal(0, 0);
        afterBreak.CountOnTable.Should().Be(RuleSet.For(game).BallsRacked, "they are spotted");

        Won(Play(setup, BreakCount(2), PocketedCount(target)), 0, RackEndReason.TargetReached);
        Play(setup, BreakCount(2), PocketedCount(target - 1)).IsOver.Should().BeFalse();
    }

    [Fact]
    public void Banks_ABallThatWasNotBanked_DoesNotCount()
    {
        var setup = Setup(GameDiscipline.NineBallBanks);
        Refused("NotABank", setup, BreakCount(0), Missed() with { Count = 1 });

        var state = Play(setup, BreakCount(0), PocketedCount(1), Missed());
        state.Scores.Should().Equal(0, 1);
        state.CountOnTable.Should().Be(8);
    }

    [Fact]
    public void Banks_AFoul_SpotsABall_OrLeavesOneOwed()
    {
        var setup = Setup(GameDiscipline.NineBallBanks);
        var paid = Play(setup, BreakCount(0), PocketedCount(2), Fouled());
        paid.Scores.Should().Equal(0, 1);
        paid.CountOnTable.Should().Be(8);

        Play(setup, BreakCount(0), Fouled()).Scores.Should().Equal(0, -1);
    }

    // ── Straight pool ────────────────────────────────────────────────────────

    [Fact]
    public void StraightPool_ARunAcrossTwoRacks_IsOneTurn()
    {
        var setup = Setup(GameDiscipline.StraightPool) with { PointTargets = [100, 75] };

        var state = Play(setup,
            BreakCount(0),
            PocketedCount(14), PocketedCount(14), PocketedCount(12),
            Missed());

        state.Scores.Should().Equal(0, 40);
        state.Turns.Should().HaveCount(2);
        state.Turns[1].Points.Should().Be(40);
        state.CountOnTable.Should().Be(3, "fifteen, less twelve from the third rack");
    }

    [Fact]
    public void StraightPool_TargetsAreBySeat_AndCarriedPointsCount()
    {
        var setup = Setup(GameDiscipline.StraightPool) with { PointTargets = [100, 75], CarriedPoints = [0, 10] };
        Play(setup, BreakCount(0), PocketedCount(64)).IsOver.Should().BeFalse();
        Won(Play(setup, BreakCount(0), PocketedCount(65)), 1, RackEndReason.TargetReached);
    }

    [Fact]
    public void StraightPool_AThirdFoulCostsSixteen_AndTheOffenderBreaksAgain()
    {
        var setup = Setup(GameDiscipline.StraightPool);
        TableEvent[] two = [BreakCount(0), Fouled(), Safe(), Fouled(), Safe()];
        Play(setup, two).Scores.Should().Equal(0, -2);

        var state = Play(setup, [.. two, Fouled()]);
        state.Scores.Should().Equal(0, -18);
        state.Turns[^1].Points.Should().Be(-16);
        state.ConsecutiveFouls[1].Should().Be(0);
        state.Phase.Should().Be(RackPhase.Break);
        state.SeatToAct.Should().Be(1);
        state.CountOnTable.Should().Be(15);
    }

    [Fact]
    public void StraightPool_ABreakingFoul_CostsTwo_AndCanBeInsistedOn()
    {
        var setup = Setup(GameDiscipline.StraightPool);
        var state = Play(setup,
            BreakCount(0, BreakOutcome.Foul), Chose(TableChoice.RebreakOther),
            BreakCount(0, BreakOutcome.Foul), Chose(TableChoice.Play));

        state.Scores.Should().Equal(-4, 0);
        state.ConsecutiveFouls[0].Should().Be(0, "a breaking foul is not one of the three");
        state.SeatToAct.Should().Be(1);
    }

    [Fact]
    public void StraightPool_ARunIsBallsInARow_AndAFoulTakesNothingOffIt()
    {
        var setup = Setup(GameDiscipline.StraightPool);
        var state = Play(setup, BreakCount(0), PocketedCount(14), PocketedCount(3), Fouled(), Missed(), PocketedCount(2));

        state.Scores.Should().Equal(0, 18);
        state.Turns.Where(t => t.Seat == 1).Select(t => t.Run).Should().Equal(17, 2);
        state.Turns.Where(t => t.Seat == 1).Select(t => t.Points).Should().Equal(16, 2);
    }

    [Theory]
    [InlineData(14, 15)]    // fourteen around the last ball
    [InlineData(15, 15)]    // the last two fell together, so all fifteen
    [InlineData(13, 2)]
    public void StraightPool_RacksAgain_WhenOneBallOrNoneIsLeft(int made, int up) =>
        Play(Setup(GameDiscipline.StraightPool), BreakCount(0), PocketedCount(made)).CountOnTable.Should().Be(up);

    [Fact]
    public void StraightPool_Alone_AMissStartsTheNextInning()
    {
        var setup = Setup(GameDiscipline.StraightPool) with { Seats = 1 };
        var state = Play(setup, BreakCount(5), Missed(), PocketedCount(8), Missed(), Rerack(), BreakCount(1));

        state.SeatToAct.Should().Be(0);
        state.Turns.Select(t => t.Run).Should().Equal(5, 8, 1);
        state.CountOnTable.Should().Be(14);
    }

    [Fact]
    public void Stopping_KeepsAStraightPoolScore_WithNoWinner_AndIsRefusedElsewhere()
    {
        var setup = Setup(GameDiscipline.StraightPool);
        var rack = new Rack { RackNumber = 1 };
        foreach (var e in new[] { BreakCount(0), PocketedCount(9), Stopped() })
            RackEngine.Record(rack, setup, e).Problem.Should().BeNull();

        rack.IsComplete.Should().BeTrue();
        rack.ValidateRack().Should().BeTrue();
        rack.WinningSeat.Should().BeNull();
        rack.EndReason.Should().Be(RackEndReason.Stopped);
        rack.SeatScores.Should().Equal(0, 9);

        RackEngine.Undo(rack, setup).State.SeatToAct.Should().Be(1);
        rack.IsComplete.Should().BeFalse();
        Refused("NotSupported", Setup(GameDiscipline.NineBall), BreakShot(), Stopped());
    }

    // ── Rotation (61) ────────────────────────────────────────────────────────

    [Fact]
    public void Rotation_BallsScoreTheirNumber_AndSixtyOneWins()
    {
        Won(Play(Setup(GameDiscipline.Rotation),
                BreakShot(), Pocketed(15, 14, 13, 12), Pocketed(7)),
            1, RackEndReason.TargetReached);
    }

    [Fact]
    public void Rotation_SixtyEach_GoesToWhoeverMadeTheLastBall()
    {
        var state = Play(Setup(GameDiscipline.Rotation),
            BreakShot(BreakOutcome.Legal, 15),
            Pocketed(14, 13, 12, 6),            // 60
            Missed(),
            RanOut());                          // the other 60

        Won(state, 1, RackEndReason.TargetReached);
        state.Scores.Should().Equal(60, 60);
    }

    [Fact]
    public void Rotation_AFoul_CostsNoPoints_AndTheOpponentMayPassItBack()
    {
        var setup = Setup(GameDiscipline.Rotation);
        TableEvent[] events = [BreakShot(BreakOutcome.Legal, 3), Fouled(FoulKind.Scratch, 10)];

        var state = Play(setup, events);
        state.Scores.Should().Equal(3, 0);
        state.BallsOnTable.Should().Contain(10, "a ball made on a foul is spotted");

        var passed = Play(setup, [.. events, Chose(TableChoice.PassBack)]);
        passed.SeatToAct.Should().Be(0);
        passed.BallInHand.Should().Be(BallInHand.BehindHeadString);
    }

    [Fact]
    public void Rotation_OnePointShortEach_GoesToTheLastBall_WithAHandicapToo()
    {
        // 72 plays 50. Seat 0 makes 71, then seat 1 clears the other 49.
        var state = Play(Setup(GameDiscipline.Rotation) with { RackTargets = [72, 50] },
            BreakShot(BreakOutcome.Legal, 15), Pocketed(14, 13, 12, 11, 6), Missed(), RanOut());

        state.Scores.Should().Equal(71, 49);
        Won(state, 1, RackEndReason.TargetReached);
    }

    [Fact]
    public void Rotation_AnIllegalBreak_IsAFoul_WithBallInHandBehindTheLineOrANewBreak()
    {
        var setup = Setup(GameDiscipline.Rotation);
        var state = Play(setup, BreakShot(BreakOutcome.Illegal));
        state.SeatToAct.Should().Be(1);
        state.BallInHand.Should().Be(BallInHand.BehindHeadString);
        state.ConsecutiveFouls.Should().Equal(1, 0);
        state.Choices.Should().Equal(TableChoice.Play, TableChoice.RebreakSelf, TableChoice.RebreakOther);

        Play(setup, BreakShot(BreakOutcome.Illegal), Chose(TableChoice.RebreakSelf)).BreakingSeat.Should().Be(1);
        Play(setup, BreakShot(BreakOutcome.Illegal), Chose(TableChoice.RebreakOther)).BreakingSeat.Should().Be(0);
    }

    [Fact]
    public void Rotation_ThreeFoulsInARow_LoseTheRack() =>
        Won(Play(Setup(GameDiscipline.Rotation),
                BreakShot(), Missed(), Fouled(), Chose(TableChoice.Play), Missed(),
                Fouled(), Chose(TableChoice.Play), Missed(), Fouled()),
            1, RackEndReason.ThreeFouls);

    // ── American Rotation ────────────────────────────────────────────────────

    [Fact]
    public void AmericanRotation_BallsOnAMissedCall_GoToWhoeverShootsNext()
    {
        var setup = Setup(GameDiscipline.AmericanRotation);
        TableEvent[] events =
        [
            BreakShot(BreakOutcome.Legal, 11),  // 2 points, and ball in hand
            Missed(1, 12),                      // called something else: 3 points waiting
        ];

        Play(setup, events).Scores.Should().Equal([2, 0], "nobody owns them until the choice is made");
        Play(setup, events).PointsWaiting.Should().Be(3);
        Play(setup, [.. events, Chose(TableChoice.Play)]).PointsWaiting.Should().Be(0);
        Play(setup, [.. events, Chose(TableChoice.Play)]).Scores.Should().Equal(2, 3);
        Play(setup, [.. events, Chose(TableChoice.PassBack)]).Scores.Should().Equal(5, 0);
    }

    [Fact]
    public void AmericanRotation_BallsOnAFoul_GoToTheOpponent()
    {
        var setup = Setup(GameDiscipline.AmericanRotation);

        var state = Play(setup, BreakShot(), Fouled(FoulKind.Scratch, 15));
        state.Scores.Should().Equal(0, 2);
        state.SeatToAct.Should().Be(1);
        state.BallInHand.Should().Be(BallInHand.Anywhere);

        Play(setup, BreakShot(BreakOutcome.Scratch, 1, 2)).Scores.Should().Equal(0, 2);
    }

    [Fact]
    public void AmericanRotation_ARackIsWorthTwenty_AndHasNoWinner()
    {
        var state = Play(Setup(GameDiscipline.AmericanRotation),
            BreakShot(), Pocketed(1, 2, 3), Missed(), RanOut());

        state.IsOver.Should().BeTrue();
        state.WinningSeat.Should().BeNull();
        state.EndReason.Should().Be(RackEndReason.Cleared);
        state.Scores.Should().Equal(3, 17);
    }

    [Fact]
    public void AmericanRotation_CarriedPoints_CanEndTheGameMidRack()
    {
        var setup = Setup(GameDiscipline.AmericanRotation) with
        {
            CarriedPoints = [48, 40],
            PointTargets = [50, 50],
        };

        Won(Play(setup, BreakShot(), Pocketed(1, 2)), 0, RackEndReason.TargetReached);

        // The opponent can also be handed the winning ball.
        var gift = setup with { CarriedPoints = [40, 49] };
        Won(Play(gift, BreakShot(), Fouled(FoulKind.Standard, 1)), 1, RackEndReason.TargetReached);
    }

    // ── Rules that hold for every game ───────────────────────────────────────

    /// <summary>A long legal rack of each game, ending in a finished rack.</summary>
    public static TheoryData<GameDiscipline> EveryGame => [.. RuleSet.Supported.Select(r => r.Discipline)];

    private static (RackSetup Setup, TableEvent[] Events) FullRack(GameDiscipline game) => game switch
    {
        GameDiscipline.EightBall => (Setup(game),
            [BreakShot(BreakOutcome.Illegal), Chose(TableChoice.RebreakOther), BreakShot(BreakOutcome.Legal, 1),
             Pocketed(9, 10), Missed(2), Pocketed(3), Fouled(), RanOut()]),
        GameDiscipline.NineBall => (Setup(game),
            [BreakShot(), Pushed(), Chose(TableChoice.Play), Pocketed(1, 2), Safe(), Fouled(), RanOut()]),
        GameDiscipline.TenBall => (Setup(game),
            [BreakShot(BreakOutcome.Legal, 10), Pocketed(1), Missed(2), Chose(TableChoice.PassBack), RanOut()]),
        GameDiscipline.OnePocket => (Setup(game),
            [BreakCount(0), Fouled(), PocketedCount(3, opponent: 1), Safe(), PocketedCount(2), Missed(),
             Rerack(1), BreakCount(0), RanOut()]),
        GameDiscipline.NineBallBanks or GameDiscipline.BankPool => (Setup(game),
            [BreakCount(0, BreakOutcome.Illegal), Chose(TableChoice.Play), PocketedCount(2), Fouled(),
             PocketedCount(4), PocketedCount(game == GameDiscipline.NineBallBanks ? 1 : 4)]),
        GameDiscipline.StraightPool => (Setup(game) with { PointTargets = [30, 30] },
            [BreakCount(0, BreakOutcome.Foul), Chose(TableChoice.Play), PocketedCount(20), Safe(), Fouled(),
             PocketedCount(10)]),
        GameDiscipline.Rotation => (Setup(game),
            [BreakShot(BreakOutcome.Legal, 2), Missed(), Fouled(FoulKind.Scratch, 5), Chose(TableChoice.Play),
             Pocketed(1, 3, 4), RanOut()]),
        GameDiscipline.AmericanRotation => (Setup(game),
            [BreakShot(BreakOutcome.Legal, 4), Safe(1), Chose(TableChoice.PassBack), Pocketed(2), Fouled(FoulKind.Standard, 3),
             RanOut()]),
        _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Write out a rack for this game."),
    };

    [Theory, MemberData(nameof(EveryGame))]
    public void EveryGame_FinishesARack_AndTheRackIsValid(GameDiscipline game)
    {
        var (setup, events) = FullRack(game);

        var rack = new Rack { RackNumber = 1 };
        foreach (var e in events) RackEngine.Record(rack, setup, e).Problem.Should().BeNull();

        rack.IsComplete.Should().BeTrue();
        rack.ValidateRack().Should().BeTrue();
        rack.Events.Should().HaveCount(events.Length);
        Refused("RackOver", setup, [.. events, Missed()]);
    }

    [Theory, MemberData(nameof(EveryGame))]
    public void EveryGame_UndoneToNothingAndReplayed_GivesTheSameRack(GameDiscipline game)
    {
        var (setup, events) = FullRack(game);

        var rack = new Rack { RackNumber = 1 };
        var snapshots = new List<string>();
        foreach (var e in events)
        {
            snapshots.Add(Describe(rack));
            RackEngine.Record(rack, setup, e);
        }

        var finished = Describe(rack);
        for (var i = events.Length - 1; i >= 0; i--)
        {
            RackEngine.Undo(rack, setup).Succeeded.Should().BeTrue();
            if (i > 0) Describe(rack).Should().Be(snapshots[i], $"undoing event {i} should restore the rack before it");
        }

        rack.Events.Should().BeEmpty();
        rack.Turns.Should().BeEmpty();
        foreach (var e in events) RackEngine.Record(rack, setup, e);
        Describe(rack).Should().Be(finished);
    }

    private static string Describe(Rack rack) => string.Join('|',
        string.Join(',', rack.SeatScores), rack.WinningSeat, rack.EndReason, rack.IsComplete,
        string.Join(';', rack.Turns.Select(t =>
            $"{t.Seat}:{t.Points}:{t.Fouls}:{t.EndReason}:{string.Join(',', t.BallsPocketed)}")));

    [Fact]
    public void ARefusedEvent_LeavesTheRackAlone()
    {
        var setup = Setup(GameDiscipline.NineBall);
        var rack = new Rack { RackNumber = 1 };
        RackEngine.Record(rack, setup, BreakShot(BreakOutcome.Legal, 4));
        var before = Describe(rack);

        // The 9 wins, so the 1 after it makes no sense.
        var replay = RackEngine.Record(rack, setup, Pocketed(9, 1));

        replay.Problem!.Code.Should().Be("AfterTheWin");
        replay.State.IsOver.Should().BeFalse("the state returned is the one before the refused event");
        replay.State.BallsOnTable.Should().Contain(9);
        rack.Events.Should().ContainSingle();
        Describe(rack).Should().Be(before);
    }

    [Fact]
    public void ACorrection_IsRefused_WhenALaterEventNoLongerFits()
    {
        var setup = Setup(GameDiscipline.NineBall);
        var rack = new Rack { RackNumber = 1 };
        TableEvent[] events = [BreakShot(BreakOutcome.Legal, 4), Pocketed(1), Missed(), Pocketed(2)];
        foreach (var e in events) RackEngine.Record(rack, setup, e);

        // The 2 cannot have fallen on the break if it was made later.
        var refused = RackEngine.Replace(rack, setup, 0, BreakShot(BreakOutcome.Legal, 2));
        refused.FailedAt.Should().Be(3);
        refused.Problem!.Code.Should().Be("BallNotOnTable");
        rack.Events[0].Balls.Should().Equal(4);

        RackEngine.Replace(rack, setup, 0, BreakShot(BreakOutcome.Legal, 5)).Succeeded.Should().BeTrue();
        rack.Turns[0].BallsPocketed.Should().Equal(5, 1);
    }

    [Fact]
    public void Conceding_GivesTheRackToTheOtherSide_WhoeverIsShooting()
    {
        var setup = Setup(GameDiscipline.NineBall);
        Won(Play(setup, BreakShot(), Conceded(0)), 1, RackEndReason.Conceded);
        Won(Play(setup, BreakShot(BreakOutcome.Legal, 1), Conceded(0)), 1, RackEndReason.Conceded);
    }

    [Fact]
    public void TheRulesTable_AndTheEngine_AgreeOnRackTargets()
    {
        foreach (var rules in RuleSet.Supported.Where(r => r.DefaultRackTarget is not null))
            DisciplineRules.For(rules.Discipline).DefaultPointTarget.Should().Be(rules.DefaultRackTarget);
    }
}
