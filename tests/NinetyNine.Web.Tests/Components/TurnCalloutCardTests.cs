using Bunit;
using Microsoft.AspNetCore.Components;
using NinetyNine.Web.Components.Shared;

namespace NinetyNine.Web.Tests.Components;

/// <summary>
/// bUnit tests for the <see cref="TurnCalloutCard"/> Blazor component — the
/// gold-tinted "your turn" header that sits atop the v2 Play screen.
/// </summary>
public class TurnCalloutCardTests : TestContext
{
    // ─── Render shape ─────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_RendersEyebrow_HeadlineAndButton()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        cut.Find(".nn-turn-callout__eyebrow").Should().NotBeNull();
        cut.Find(".nn-turn-callout__headline").Should().NotBeNull();
        cut.Find(".nn-turn-callout__finish").Should().NotBeNull();
    }

    [Fact]
    public void TurnCallout_HeadlineReadsFrameNOf9()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 4));

        cut.Find(".nn-turn-callout__headline").TextContent.Trim()
            .Should().Be("Frame 4 of 9");
    }

    [Fact]
    public void TurnCallout_FinishButton_IncludesFrameNumber()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 7));

        cut.Find(".nn-turn-callout__finish").TextContent
            .Should().Contain("Finish frame 7");
    }

    [Fact]
    public void TurnCallout_FinishButton_HasAriaLabelWithFrameNumber()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 5));

        // The label now carries the consequence as well as the frame. A screen
        // reader user tabbing to this button hears what committing will score
        // before they commit it, which is the whole point of surfacing it.
        cut.Find(".nn-turn-callout__finish").GetAttribute("aria-label")
            .Should().Be("Finish frame 5, scoring no points");
    }

    [Fact]
    public void TurnCallout_DefaultEyebrowReadsYourTurn()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        cut.Find(".nn-turn-callout__eyebrow").TextContent.Trim()
            .Should().Be("Your turn");
    }

    [Fact]
    public void TurnCallout_EyebrowOverride_IsHonored()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.Eyebrow, "Carey's inning"));

        cut.Find(".nn-turn-callout__eyebrow").TextContent.Trim()
            .Should().Be("Carey's inning");
    }

    // ─── Ball pair ────────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_RendersBothInningBallAndNineBall_ForFrames1Through8()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 3));

        var balls = cut.Find(".nn-turn-callout__balls");
        balls.QuerySelectorAll("svg").Should().HaveCount(2,
            "frames 1-8 render the inning ball + the 9-ball");
    }

    [Fact]
    public void TurnCallout_OnFrame9_RendersOnlyOneBall()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 9));

        var balls = cut.Find(".nn-turn-callout__balls");
        balls.QuerySelectorAll("svg").Should().HaveCount(1,
            "frame 9 is itself the 9-ball — no duplicate");
    }

    // ─── Helper text ──────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_DefaultHelperText_ExplainsBreakAndBall()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        // Asserts the two concepts, not two literal control names. The copy
        // used to say "Tap Break… tap Ball", naming buttons that are
        // display:none in portrait — so it instructed phone users to use
        // controls that were not on their screen.
        var helper = cut.Find(".nn-turn-callout__helper").TextContent;
        helper.Should().Contain("balls");
        helper.Should().Contain("break");
    }

    [Fact]
    public void TurnCallout_HelperText_CanBeSuppressed()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.HelperText, (string?)null));

        cut.FindAll(".nn-turn-callout__helper").Should().BeEmpty(
            "null helper text suppresses the paragraph");
    }

    // ─── CanFinish gating ─────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_DefaultCanFinish_IsEnabled()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        cut.Find(".nn-turn-callout__finish").HasAttribute("disabled")
            .Should().BeFalse("default (null) CanFinish leaves the button enabled");
    }

    [Fact]
    public void TurnCallout_CanFinishFalse_DisablesButton()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.CanFinish, false));

        cut.Find(".nn-turn-callout__finish").HasAttribute("disabled")
            .Should().BeTrue();
    }

    [Fact]
    public void TurnCallout_CanFinishTrue_EnablesButton()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.CanFinish, true));

        cut.Find(".nn-turn-callout__finish").HasAttribute("disabled")
            .Should().BeFalse();
    }

    // ─── Event wiring ─────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_ClickingFinish_FiresOnFinishFrame()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.OnFinishFrame, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-turn-callout__finish").Click();

        fired.Should().BeTrue();
    }

    [Fact]
    public void TurnCallout_ClickingFinish_WhenDisabled_DoesNotFire()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.CanFinish, false)
            .Add(x => x.OnFinishFrame, EventCallback.Factory.Create(this, () => fired = true)));

        // Even if a stray click somehow lands on a disabled button, the handler
        // must reject it. (bUnit's Click() bypasses native disabled gating.)
        cut.Find(".nn-turn-callout__finish").Click();

        fired.Should().BeFalse(
            "disabled button must not propagate the finish event");
    }

    // ─── Accessibility ────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_HasRegionRole_AndAccessibleName()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 2));

        var section = cut.Find(".nn-turn-callout");
        section.GetAttribute("role").Should().Be("region");
        section.GetAttribute("aria-label").Should().Be("Frame 2 turn callout");
    }

    [Fact]
    public void TurnCallout_BallPair_IsAriaHidden()
    {
        // The headline + button already announce the frame; the ball pair is
        // decorative and must not double-announce to screen readers.
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        cut.Find(".nn-turn-callout__balls").GetAttribute("aria-hidden")
            .Should().Be("true");
    }

    // ─── Scratch-on-break shortcut (v0.4.0) ───────────────────────────────────

    [Fact]
    public void TurnCallout_RendersScratchButton()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1));

        cut.Find(".nn-turn-callout__scratch").Should().NotBeNull(
            "Scratch-on-break shortcut must render alongside the Finish button");
    }

    [Fact]
    public void TurnCallout_ScratchButton_AriaLabelIncludesFrameNumber()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 4));

        cut.Find(".nn-turn-callout__scratch").GetAttribute("aria-label")
            .Should().Contain("frame 4",
                "screen reader must hear which frame is being scratched");
    }

    [Fact]
    public void TurnCallout_ClickingScratch_FiresOnScratchOnBreak()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.OnScratchOnBreak, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-turn-callout__scratch").Click();

        fired.Should().BeTrue();
    }

    [Fact]
    public void TurnCallout_ClickingScratch_DoesNot_FireOnFinishFrame()
    {
        // The two are distinct events; the parent decides what to do with
        // each. Wiring them together would erase intent.
        bool finishFired = false;
        bool scratchFired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.OnFinishFrame, EventCallback.Factory.Create(this, () => finishFired = true))
            .Add(x => x.OnScratchOnBreak, EventCallback.Factory.Create(this, () => scratchFired = true)));

        cut.Find(".nn-turn-callout__scratch").Click();

        scratchFired.Should().BeTrue();
        finishFired.Should().BeFalse(
            "Scratch and Finish are separate events — the parent composes them");
    }

    [Fact]
    public void TurnCallout_ScratchButton_NotDisabledByCanFinishFalse()
    {
        // CanFinish gates the Finish button only. Scratch is always usable
        // because its purpose is "record an empty frame" — needing to gate
        // it would defeat the point.
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.CanFinish, false));

        cut.Find(".nn-turn-callout__scratch").HasAttribute("disabled")
            .Should().BeFalse();
    }

    // ─── Pending-points disclosure ────────────────────────────────────────────
    //
    // The Finish button used to commit whatever was in the buffer without ever
    // saying what that was, so a frame worth nothing landed silently. A zero
    // frame is legal in 99 (dry break, then a miss), so the fix is disclosure
    // rather than a disabled control.

    [Fact]
    public void TurnCallout_ZeroPendingPoints_FinishButtonSaysNoScore()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.PendingPoints, 0));

        cut.Find(".nn-turn-callout__finish").TextContent
            .Should().Contain("no score",
                "a frame that will score nothing has to say so before it commits");
    }

    [Fact]
    public void TurnCallout_NonZeroPendingPoints_FinishButtonShowsDelta()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.PendingPoints, 7));

        cut.Find(".nn-turn-callout__finish").TextContent
            .Should().Contain("+7");
    }

    [Fact]
    public void TurnCallout_PendingPoints_AreAnnouncedInAriaLabel()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 3)
            .Add(x => x.PendingPoints, 4));

        cut.Find(".nn-turn-callout__finish").GetAttribute("aria-label")
            .Should().Be("Finish frame 3, scoring 4 points");
    }

    // ─── Busy gating (double-tap protection) ──────────────────────────────────

    [Fact]
    public void TurnCallout_Busy_DisablesFinishAndScratch()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.Busy, true));

        cut.Find(".nn-turn-callout__finish").HasAttribute("disabled")
            .Should().BeTrue();
        cut.Find(".nn-turn-callout__scratch").HasAttribute("disabled")
            .Should().BeTrue("a second tap mid-commit would score the next frame");
    }

    [Fact]
    public void TurnCallout_Busy_SuppressesFinishEvent()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.Busy, true)
            .Add(x => x.OnFinishFrame, EventCallback.Factory.Create(this, () => fired = true)));

        // bUnit's Click() bypasses native disabled gating, so the handler itself
        // must reject the call — same contract as the CanFinish=false case.
        cut.Find(".nn-turn-callout__finish").Click();

        fired.Should().BeFalse();
    }

    [Fact]
    public void TurnCallout_Busy_SuppressesScratchEvent()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 1)
            .Add(x => x.Busy, true)
            .Add(x => x.OnScratchOnBreak, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-turn-callout__scratch").Click();

        fired.Should().BeFalse();
    }

    // ─── Undo ─────────────────────────────────────────────────────────────────

    [Fact]
    public void TurnCallout_CanUndoFalse_RendersNoUndoButton()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 3)
            .Add(x => x.CanUndo, false));

        cut.FindAll(".nn-turn-callout__scratch").Should().HaveCount(1,
            "with undo unavailable only the Scratch button uses this class");
    }

    [Fact]
    public void TurnCallout_CanUndoTrue_RendersUndoButtonForPreviousFrame()
    {
        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 3)
            .Add(x => x.CanUndo, true));

        var buttons = cut.FindAll(".nn-turn-callout__scratch");
        buttons.Should().HaveCount(2);
        buttons[0].TextContent.Should().Contain("Undo frame 2",
            "undo reopens the frame just committed, not the current one");
    }

    [Fact]
    public void TurnCallout_ClickingUndo_FiresOnUndo_AndNotFinish()
    {
        bool undoFired = false;
        bool finishFired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 4)
            .Add(x => x.CanUndo, true)
            .Add(x => x.OnUndo, EventCallback.Factory.Create(this, () => undoFired = true))
            .Add(x => x.OnFinishFrame, EventCallback.Factory.Create(this, () => finishFired = true)));

        cut.FindAll(".nn-turn-callout__scratch")[0].Click();

        undoFired.Should().BeTrue();
        finishFired.Should().BeFalse();
    }

    [Fact]
    public void TurnCallout_Undo_SuppressedWhenBusy()
    {
        bool fired = false;

        var cut = RenderComponent<TurnCalloutCard>(p => p
            .Add(x => x.FrameNumber, 4)
            .Add(x => x.CanUndo, true)
            .Add(x => x.Busy, true)
            .Add(x => x.OnUndo, EventCallback.Factory.Create(this, () => fired = true)));

        cut.FindAll(".nn-turn-callout__scratch")[0].Click();

        fired.Should().BeFalse();
    }
}
