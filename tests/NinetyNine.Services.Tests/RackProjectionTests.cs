using NinetyNine.Model;
using NinetyNine.Services;

namespace NinetyNine.Services.Tests;

/// <summary>
/// Proves a NinetyNine <see cref="Game"/> can be read as <see cref="Rack"/>s
/// without losing anything.
///
/// <para>
/// This is the load-bearing property of the migration strategy. Live
/// NinetyNine data stays in Game + Frame; new disciplines write racks; and
/// anything that wants to treat both uniformly reads through
/// <see cref="RackProjection"/>. If the projection were lossy, statistics
/// computed over racks would silently disagree with statistics computed over
/// games, and there would be no safe way to build on the new aggregate.
/// </para>
///
/// <para>Pure — no Mongo container.</para>
/// </summary>
public class RackProjectionTests
{
    /// <summary>A game with <paramref name="frames"/> completed as (breakBonus, ballPoints) pairs.</summary>
    private static Game GameWith(params (int Break, int Balls)[] frames)
    {
        var game = new Game
        {
            PlayerId = Guid.NewGuid(),
            VenueId = Guid.NewGuid(),
            WhenPlayed = new DateTime(2026, 3, 1, 19, 0, 0, DateTimeKind.Utc),
        };
        game.InitializeFrames();

        foreach (var (brk, balls) in frames)
            game.CompleteCurrentFrame(brk, balls, notes: null);

        return game;
    }

    private static Game PerfectGame() =>
        GameWith(Enumerable.Repeat((1, 10), 9).ToArray());

    // ─── Fidelity ─────────────────────────────────────────────────────────────

    [Fact]
    public void Projection_PreservesTotalScore()
    {
        var game = GameWith((1, 4), (0, 7), (1, 10), (0, 0), (0, 3));

        var racks = RackProjection.FromGame(game);

        RackProjection.TotalForSeat(racks, 0).Should().Be(game.TotalScore,
            "a projection that changes the score cannot be built on");
    }

    [Fact]
    public void Projection_PreservesPerfectGameTotal()
    {
        var game = PerfectGame();

        var racks = RackProjection.FromGame(game);

        game.TotalScore.Should().Be(99);
        RackProjection.TotalForSeat(racks, 0).Should().Be(99);
    }

    [Fact]
    public void Projection_PreservesEachFrameScoreIndividually()
    {
        var frames = new[] { (1, 4), (0, 7), (1, 10), (0, 0), (0, 3), (1, 1), (0, 9), (0, 2), (1, 8) };
        var game = GameWith(frames);

        var racks = RackProjection.FromGame(game);

        for (int i = 0; i < frames.Length; i++)
        {
            var expected = frames[i].Item1 + frames[i].Item2;
            racks[i].ScoreForSeat(0).Should().Be(expected,
                $"frame {i + 1} must project to the same score it was recorded with");
        }
    }

    [Fact]
    public void Projection_ProducesOneRackPerFrame_InFrameOrder()
    {
        var game = PerfectGame();

        var racks = RackProjection.FromGame(game);

        racks.Should().HaveCount(9);
        racks.Select(r => r.RackNumber).Should().ContainInOrder(1, 2, 3, 4, 5, 6, 7, 8, 9);
    }

    // ─── The degenerate case ──────────────────────────────────────────────────

    [Fact]
    public void Projection_EveryRackHasExactlyOneTurn()
    {
        var game = PerfectGame();

        var racks = RackProjection.FromGame(game);

        racks.Should().OnlyContain(r => r.IsSingleTurnRack,
            "NinetyNine is the degenerate case: one player, one turn, no rack shared");
        racks.Should().OnlyContain(r => r.SeatsPlayed.Count == 1);
    }

    [Fact]
    public void Projection_EveryTurnIsABreak()
    {
        // Every NinetyNine frame starts with a break — unlike a rotation
        // discipline, where only the first turn of a rack does.
        var racks = RackProjection.FromGame(PerfectGame());

        racks.SelectMany(r => r.Turns).Should().OnlyContain(t => t.IsBreak);
    }

    [Fact]
    public void Projection_ProducesValidRacks()
    {
        var racks = RackProjection.FromGame(GameWith((1, 4), (0, 7), (1, 10)));

        racks.Should().OnlyContain(r => r.ValidateRack(),
            "a projection that emits invalid racks would poison anything reading them");
    }

    // ─── Semantics that are easy to get wrong ─────────────────────────────────

    [Fact]
    public void Projection_MapsBallCountToPoints_NotToBallsPocketed()
    {
        // Frame.BallCount stores ball-derived POINTS (the 9 scores 2), and
        // which balls went down was never recorded. Inventing BallsPocketed
        // entries here would fabricate history.
        var game = GameWith((0, 10));

        var turn = RackProjection.FromGame(game)[0].Turns[0];

        turn.Points.Should().Be(10);
        turn.BallsPocketed.Should().BeEmpty(
            "a frame scored as a number never said which balls were pocketed");
    }

    [Fact]
    public void Projection_KeepsTheBalls_TheScratch_AndHowTheFrameEnded()
    {
        var game = GameWith();
        game.CompleteCurrentFrame(new FrameEntry(false, [1, 4], BreakScratch: true));
        game.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 3, 4, 5, 6, 7, 8, 9]));
        var efren = GameWith();
        efren.IsEfrenVariant = true;
        efren.CompleteCurrentFrame(new FrameEntry(false, [], BreakScratch: true));

        var turns = RackProjection.FromGame(game).Select(r => r.Turns[0]).ToList();
        turns[0].BallsPocketed.Should().Equal(1, 4);
        turns[0].Fouls.Should().Be(1);
        turns[0].EndReason.Should().Be(TurnEndReason.Miss, "in a standard game the inning went on");
        turns[1].EndReason.Should().Be(TurnEndReason.RackCleared);
        RackProjection.FromGame(efren)[0].Turns[0].EndReason.Should().Be(TurnEndReason.Scratch);
    }

    [Fact]
    public void Projection_KeepsBreakBonusSeparateFromPoints()
    {
        var game = GameWith((1, 10));

        var turn = RackProjection.FromGame(game)[0].Turns[0];

        turn.BreakBonus.Should().Be(1);
        turn.Points.Should().Be(10);
        turn.TotalScore.Should().Be(11, "11 is the maximum frame score");
    }

    [Fact]
    public void Projection_CarriesTheEfrenVariantAsItsOwnDiscipline()
    {
        var standard = GameWith((1, 4));
        var efren = GameWith((1, 4));
        efren.IsEfrenVariant = true;

        RackProjection.FromGame(standard).Should()
            .OnlyContain(r => r.Discipline == GameDiscipline.Standard99);
        RackProjection.FromGame(efren).Should()
            .OnlyContain(r => r.Discipline == GameDiscipline.Efren99);
    }

    [Fact]
    public void Projection_MarksIncompleteFrameAsInProgress()
    {
        var game = GameWith((1, 4), (0, 7));   // frames 3-9 never played

        var racks = RackProjection.FromGame(game);

        racks[0].Turns[0].EndReason.Should().Be(TurnEndReason.Miss, "five balls were left up");
        racks[0].WinningSeat.Should().BeNull("nobody wins a frame");
        racks[2].Turns[0].EndReason.Should().Be(TurnEndReason.InProgress,
            "an unplayed frame has not been cleared");
        racks[2].WinningSeat.Should().BeNull();
        racks[2].IsComplete.Should().BeFalse();
    }

    [Fact]
    public void Projection_AttributesTurnsToTheRequestedSeat()
    {
        // A caller projecting both sides of a head-to-head match needs the two
        // players' turns to land in a shared seat space.
        var game = GameWith((1, 4));

        var racks = RackProjection.FromGame(game, seat: 1);

        racks[0].Turns[0].Seat.Should().Be(1);
        racks[0].BreakingSeat.Should().Be(1);
        racks[0].ScoreForSeat(1).Should().Be(5);
        racks[0].ScoreForSeat(0).Should().Be(0);
    }

    [Fact]
    public void Projection_CarriesThePlayerId()
    {
        var game = GameWith((1, 4));

        RackProjection.FromGame(game)[0].Turns[0].PlayerId.Should().Be(game.PlayerId);
    }

    [Fact]
    public void Projection_OfAnEmptyGame_YieldsNineUnplayedRacks()
    {
        var game = GameWith();   // initialised, nothing recorded

        var racks = RackProjection.FromGame(game);

        racks.Should().HaveCount(9);
        racks.Should().OnlyContain(r => !r.IsComplete);
        RackProjection.TotalForSeat(racks, 0).Should().Be(0);
    }

    [Fact]
    public void Projection_RejectsNull()
    {
        var act = () => RackProjection.FromGame(null!);
        act.Should().Throw<ArgumentNullException>();
    }
}
