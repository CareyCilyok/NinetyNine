using NinetyNine.Model;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

/// <summary>Balls on the break, as the break bar counts them.</summary>
public class FrameEntryBufferTests
{
    private static FrameEntryBuffer Tapped(int breaks, params int[] balls)
    {
        var buffer = new FrameEntryBuffer();
        for (var i = 0; i < breaks; i++) buffer.ToggleBreak(isEfren: false);
        foreach (var ball in balls) buffer.ToggleBall(ball, isEfren: false);
        return buffer;
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 1, true)]
    [InlineData(2, 2, true)]
    [InlineData(3, 3, true)]
    [InlineData(4, 0, false)]
    public void TheBar_CountsUp_ThenGoesBackToNone(int taps, int onBreak, bool bonus)
    {
        var buffer = Tapped(taps);
        buffer.BallsOnBreak.Should().Be(onBreak);
        buffer.BreakBonus.Should().Be(bonus, "the bonus is 1 however many fell");
    }

    [Fact]
    public void AScratch_KeepsTheCount_AndTakingItBackRestoresTheBonus()
    {
        var buffer = Tapped(2, 1, 2);
        buffer.ToggleScratch(isEfren: false);
        buffer.Entry.Should().BeEquivalentTo(new FrameEntry(false, [1, 2], true, 2));

        buffer.ToggleScratch(isEfren: false);
        buffer.Entry.Should().BeEquivalentTo(new FrameEntry(true, [1, 2], false, 2));
    }

    [Fact]
    public void AScratchNobodyCounted_IsNotCalledDry()
    {
        var buffer = Tapped(0);
        buffer.ToggleScratch(isEfren: false);
        buffer.BallsOnBreak.Should().BeNull();
    }

    [Fact]
    public void AnEfrenScratch_KeepsTheCount_AndScoresNothing()
    {
        var buffer = Tapped(1, 4);
        buffer.ToggleScratch(isEfren: true).Should().BeTrue();
        buffer.Entry.Points.Should().Be(0);
        buffer.BallsOnBreak.Should().Be(1);
        buffer.Entry.ProblemFor(isEfrenVariant: true).Should().BeNull();
    }

    [Fact]
    public void ASavedEntry_ComesBackAsItWas_AndOldOnesStillLoad()
    {
        FrameEntryBuffer.TryParse(Tapped(2, 1, 9).Serialize(), out var entry).Should().BeTrue();
        entry.Should().BeEquivalentTo(new FrameEntry(true, [1, 9], false, 2));

        FrameEntryBuffer.TryParse("1|0|1,4", out entry).Should().BeTrue("a phone may hold one from before the count");
        entry.Should().BeEquivalentTo(new FrameEntry(true, [1, 4], false, null));
        FrameEntryBuffer.TryParse("1|0|1,4|x", out _).Should().BeFalse();
    }

    [Fact]
    public void EditingAFrame_KeepsWhatWasRecorded()
    {
        var frame = new Frame { FrameNumber = 1, BreakBonus = 1, BallCount = 2, BallsPocketed = [1, 2], BallsOnBreak = 2 };
        var buffer = new FrameEntryBuffer();
        buffer.ApplyFrame(frame);
        buffer.Entry.BallsOnBreak.Should().Be(2);

        frame.BallsOnBreak = null;
        buffer.ApplyFrame(frame);
        buffer.Entry.BallsOnBreak.Should().BeNull("nobody knows how many it was");
    }

    // ── The break as a step of its own (feedback 003) ────────────────────────

    private static FrameEntryBuffer BeforeBreak(params int[] balls)
    {
        var buffer = new FrameEntryBuffer();
        foreach (var ball in balls) buffer.ToggleBall(ball, isEfren: false);
        return buffer;
    }

    [Theory]
    [InlineData(new int[0], 0, false, "dry")]
    [InlineData(new[] { 3 }, 1, true, "1 down · +1")]
    [InlineData(new[] { 3, 5 }, 2, true, "2 down · +1")]
    [InlineData(new[] { 1, 2, 3, 4, 5 }, 5, true, "5 down · +1")]
    public void TheBallsTappedBeforeTheBreak_AreTheBallsMadeOnIt(int[] balls, int onBreak, bool bonus, string says)
    {
        var buffer = BeforeBreak(balls);
        buffer.BreakDone.Should().BeFalse();
        buffer.BreakText(isEfren: false).Should().Be(says);

        buffer.TakeBreak(isEfren: false).Should().BeFalse("only an Efren scratch ends the frame");

        buffer.BreakDone.Should().BeTrue();
        buffer.Entry.Should().BeEquivalentTo(new FrameEntry(bonus, balls, false, onBreak),
            "the balls stay tapped, because they score, and the count is exact");
        buffer.Entry.Problem.Should().BeNull();
    }

    [Fact]
    public void ACalledScratch_ForfeitsTheBonus_AndKeepsTheBalls()
    {
        var buffer = BeforeBreak(2, 6);
        buffer.CallScratch();
        buffer.ScratchCalled.Should().BeTrue();
        buffer.Entry.BreakScratch.Should().BeFalse("nothing is recorded until the break is taken");
        buffer.BreakText(isEfren: false).Should().Be("2 down, scratch · no bonus");

        buffer.TakeBreak(isEfren: false).Should().BeFalse();

        buffer.Entry.Should().BeEquivalentTo(new FrameEntry(false, [2, 6], true, 2));
        buffer.Entry.ProblemFor(isEfrenVariant: false).Should().BeNull();
    }

    [Fact]
    public void AnEfrenScratch_EndsTheFrameAtZero()
    {
        var buffer = BeforeBreak(4);
        buffer.CallScratch();
        buffer.BreakText(isEfren: true).Should().Be("frame over · 0");

        buffer.TakeBreak(isEfren: true).Should().BeTrue("the caller commits the frame at once");

        buffer.Entry.Points.Should().Be(0);
        buffer.Entry.ProblemFor(isEfrenVariant: true).Should().BeNull();
    }

    [Fact]
    public void ClearGoesBackToBeforeTheBreak()
    {
        var buffer = BeforeBreak(1);
        buffer.CallScratch();
        buffer.TakeBreak(isEfren: false);
        buffer.Clear();

        (buffer.BreakDone, buffer.ScratchCalled, buffer.Balls.Count).Should().Be((false, false, 0));
    }

    [Fact]
    public void ASavedFrame_ComesBackBeforeOrAfterItsBreak_AsItWas()
    {
        var before = BeforeBreak(3);
        before.CallScratch();
        var fresh = new FrameEntryBuffer();
        fresh.Restore(before.Serialize(), onlyIfStarted: true).Should().BeTrue();
        (fresh.BreakDone, fresh.ScratchCalled, fresh.Balls).Should().BeEquivalentTo((false, true, new[] { 3 }));
        fresh.Entry.BreakScratch.Should().BeFalse();

        var dry = new FrameEntryBuffer();
        dry.TakeBreak(isEfren: false);
        var back = new FrameEntryBuffer();
        back.Restore(dry.Serialize(), onlyIfStarted: true).Should().BeTrue("a dry break is something said");
        (back.BreakDone, back.BallsOnBreak).Should().Be((true, 0));

        new FrameEntryBuffer().Restore(new FrameEntryBuffer().Serialize(), onlyIfStarted: true)
            .Should().BeFalse("a frame with nothing in it is left alone");
        new FrameEntryBuffer().Restore("0|0||", onlyIfStarted: true)
            .Should().BeFalse("an empty one saved before the break step is left alone too");

        var old = new FrameEntryBuffer();
        old.Restore("1|0|4,9|1", onlyIfStarted: true).Should().BeTrue();
        old.BreakDone.Should().BeTrue("an entry saved before the break step had its break already");
    }
}
