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
}
