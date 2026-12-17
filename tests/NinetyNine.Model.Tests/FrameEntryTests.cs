using NinetyNine.Model;

namespace NinetyNine.Model.Tests;

public class FrameEntryTests
{
    private static Game NewGame()
    {
        var g = new Game();
        g.InitializeFrames();
        return g;
    }

    [Fact]
    public void BallPoints_NineCountsDouble()
    {
        FrameEntry.BallPoints([1, 2, 3]).Should().Be(3);
        FrameEntry.BallPoints([9]).Should().Be(2);
        FrameEntry.BallPoints([1, 2, 3, 4, 5, 6, 7, 8, 9]).Should().Be(10);
        FrameEntry.BallPoints(null).Should().Be(0);
    }

    [Fact]
    public void Points_PerfectFrameIsEleven() =>
        new FrameEntry(true, [1, 2, 3, 4, 5, 6, 7, 8, 9]).Points.Should().Be(11);

    [Theory]
    [InlineData(true, new int[0], false)]        // bonus with nothing pocketed
    [InlineData(true, new[] { 1 }, true)]        // bonus on a scratch break
    [InlineData(false, new[] { 0 }, false)]      // ball out of range
    [InlineData(false, new[] { 10 }, false)]
    [InlineData(false, new[] { 3, 3 }, false)]   // same ball twice
    public void Problem_RejectsImpossibleEntries(bool bonus, int[] balls, bool scratch) =>
        new FrameEntry(bonus, balls, scratch).Problem.Should().NotBeNull();

    [Fact]
    public void Problem_AllowsScratchBreakThatKeepsItsBalls() =>
        new FrameEntry(false, [2, 5], BreakScratch: true).Problem.Should().BeNull();

    [Fact]
    public void Frame_Defaults_BallSetNotRecorded()
    {
        var f = new Frame();
        f.BallsPocketed.Should().BeNull("null means 'not recorded', not 'nothing pocketed'");
        f.BreakScratch.Should().BeFalse();
    }

    [Fact]
    public void CompleteCurrentFrame_Entry_StoresBallSetSortedAndPoints()
    {
        var g = NewGame();

        g.CompleteCurrentFrame(new FrameEntry(true, [9, 1, 4]));

        var f = g.Frames[0];
        f.BallsPocketed.Should().Equal(1, 4, 9);
        f.BreakBonus.Should().Be(1);
        f.BallCount.Should().Be(4);
        f.RunningTotal.Should().Be(5);
        g.CurrentFrameNumber.Should().Be(2);
        g.ValidateGame().Should().BeTrue();
    }

    [Fact]
    public void CompleteCurrentFrame_InvalidEntry_ThrowsAndRecordsNothing()
    {
        var g = NewGame();

        var act = () => g.CompleteCurrentFrame(new FrameEntry(true, []));

        act.Should().Throw<ArgumentException>();
        g.Frames[0].IsCompleted.Should().BeFalse();
        g.Frames[0].BallsPocketed.Should().BeNull();
    }

    [Fact]
    public void ValidateFrame_BallSetMustMatchBallCount()
    {
        var f = new Frame { FrameNumber = 1, BallCount = 5, BallsPocketed = [1, 2] };
        f.ValidateFrame().Should().BeFalse();
    }

    [Fact]
    public void ValidateFrame_ScratchBreakCannotCarryBonus()
    {
        var f = new Frame { FrameNumber = 1, BreakBonus = 1, BallCount = 1, BallsPocketed = [1], BreakScratch = true };
        f.ValidateFrame().Should().BeFalse();
    }

    [Fact]
    public void EditCompletedFrame_RecomputesEveryLaterRunningTotal()
    {
        var g = NewGame();
        g.CompleteCurrentFrame(new FrameEntry(true, [1, 2]));    // 3  -> 3
        g.CompleteCurrentFrame(new FrameEntry(false, [1]));      // 1  -> 4
        g.CompleteCurrentFrame(new FrameEntry(false, [1, 2, 3])); // 3 -> 7

        g.EditCompletedFrame(1, new FrameEntry(true, [1, 2, 3, 4, 5, 6, 7, 8, 9])); // 11

        g.Frames.Take(3).Select(f => f.RunningTotal).Should().Equal(11, 12, 15);
        g.TotalScore.Should().Be(15);
        g.CurrentFrameNumber.Should().Be(4, "editing an earlier frame does not move the game");
        g.ValidateGame().Should().BeTrue();
    }

    [Fact]
    public void EditCompletedFrame_WorksOnACompletedGame_AndKeepsItCompleted()
    {
        var g = NewGame();
        for (int i = 0; i < 9; i++) g.CompleteCurrentFrame(new FrameEntry(false, [1]));
        g.IsCompleted.Should().BeTrue();
        var completedAt = g.CompletedAt;

        g.EditCompletedFrame(9, new FrameEntry(true, [1, 9]));

        g.IsCompleted.Should().BeTrue();
        g.CompletedAt.Should().Be(completedAt);
        g.TotalScore.Should().Be(8 + 4);
        g.Frames[8].RunningTotal.Should().Be(12);
    }

    [Fact]
    public void EditCompletedFrame_UnfinishedFrame_Throws()
    {
        var g = NewGame();
        var act = () => g.EditCompletedFrame(1, FrameEntry.Empty);
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Efren_ScratchBreakWithPoints_IsRejected()
    {
        var scratchWithBalls = new FrameEntry(false, [2, 5], BreakScratch: true);

        scratchWithBalls.ProblemFor(isEfrenVariant: false).Should().BeNull("a standard scratch keeps its balls");
        scratchWithBalls.ProblemFor(isEfrenVariant: true).Should().NotBeNull("an Efren scratch is 0/0/0");
        new FrameEntry(false, [], BreakScratch: true).ProblemFor(isEfrenVariant: true).Should().BeNull();
    }

    [Fact]
    public void Efren_Game_RefusesToRecordOrEditAScratchWithPoints()
    {
        var g = new Game { IsEfrenVariant = true };
        g.InitializeFrames();
        var bad = new FrameEntry(false, [1, 2], BreakScratch: true);

        var record = () => g.CompleteCurrentFrame(bad);
        record.Should().Throw<ArgumentException>();
        g.Frames[0].IsCompleted.Should().BeFalse();

        g.CompleteCurrentFrame(new FrameEntry(false, [], BreakScratch: true));
        var edit = () => g.EditCompletedFrame(1, bad);
        edit.Should().Throw<ArgumentException>();
        g.Frames[0].FrameScore.Should().Be(0);
    }

    [Fact]
    public void ReopenLastCompletedFrame_GivesBackTheEntry_AndRewindsTheGame()
    {
        var g = NewGame();
        g.CompleteCurrentFrame(new FrameEntry(false, [1]));
        g.CompleteCurrentFrame(new FrameEntry(true, [2, 1], BreakScratch: false));

        var entry = g.ReopenLastCompletedFrame();

        entry!.BallsPocketed.Should().Equal(1, 2);
        entry.BreakBonus.Should().BeTrue();
        g.CurrentFrameNumber.Should().Be(2);
        g.Frames[1].IsActive.Should().BeTrue();
        g.Frames[1].IsCompleted.Should().BeFalse();
        g.Frames.Count(f => f.IsActive).Should().Be(1);
        g.TotalScore.Should().Be(1);
        g.ValidateGame().Should().BeTrue();
    }

    [Fact]
    public void ReopenLastCompletedFrame_OnACompletedGame_MakesItInProgressAgain()
    {
        var g = NewGame();
        for (int i = 0; i < 9; i++) g.CompleteCurrentFrame(new FrameEntry(false, [1]));

        g.ReopenLastCompletedFrame();

        g.IsInProgress.Should().BeTrue();
        g.CompletedAt.Should().BeNull();
        g.CurrentFrameNumber.Should().Be(9);
        g.ValidateGame().Should().BeTrue();
    }

    [Fact]
    public void ReopenLastCompletedFrame_NothingCompleted_Throws()
    {
        var act = () => NewGame().ReopenLastCompletedFrame();
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ResetFrame_ClearsBallSetAndScratch()
    {
        var f = new Frame { FrameNumber = 1, BallCount = 1, BallsPocketed = [1], BreakScratch = true };
        f.ResetFrame();
        f.BallsPocketed.Should().BeNull();
        f.BreakScratch.Should().BeFalse();
    }

    // ── Balls on the break ───────────────────────────────────────────────────

    [Theory]
    [InlineData(true, 2, false, 2, true)]
    [InlineData(true, 3, false, 2, false)]   // three fell, two are tapped
    [InlineData(true, 0, false, 2, false)]   // a bonus for nothing
    [InlineData(false, 1, false, 2, false)]  // a ball and no bonus
    [InlineData(false, 2, true, 2, true)]    // a scratch forfeits the bonus and keeps the balls
    [InlineData(false, 3, true, 2, false)]
    [InlineData(true, null, false, 2, true)] // nobody said
    public void BallsOnBreak_HasToAgreeWithTheRest(bool bonus, int? onBreak, bool scratch, int tapped, bool ok)
    {
        var entry = new FrameEntry(bonus, Enumerable.Range(1, tapped).ToArray(), scratch, onBreak);
        (entry.ProblemFor(isEfrenVariant: false) is null).Should().Be(ok);
    }

    [Fact]
    public void BallsOnBreak_IsKept_Edited_AndHandedBack_AndNeverScores()
    {
        var game = new Game();
        game.InitializeFrames();
        game.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 3], BallsOnBreak: 2));
        game.Frames[0].BallsOnBreak.Should().Be(2);
        game.Frames[0].FrameScore.Should().Be(4, "the bonus is 1 however many fell");

        game.EditCompletedFrame(1, new FrameEntry(true, [1, 2, 3], BallsOnBreak: 3));
        game.Frames[0].BallsOnBreak.Should().Be(3);
        game.Frames[0].ValidateFrame().Should().BeTrue();

        game.ReopenLastCompletedFrame()!.BallsOnBreak.Should().Be(3);
        game.Frames[0].BallsOnBreak.Should().BeNull("the frame is empty again");
    }
}
