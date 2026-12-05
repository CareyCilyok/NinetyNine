using Bunit;
using Microsoft.AspNetCore.Components;
using NinetyNine.Web.Components.Shared;

namespace NinetyNine.Web.Tests.Components;

/// <summary>
/// bUnit tests for <see cref="FrameRack"/> — the portrait scoring surface.
///
/// <para>
/// This component exists because below 768px the app could not score a game
/// at all: <c>.sc-grid</c>, the sole host of the Break toggle and Ball button,
/// is <c>display:none</c> there and the mobile branch was read-only. These
/// tests pin the two properties that make the rack usable at a pool table —
/// every ball is always present in a fixed position, and every control is
/// reachable and correctly labelled.
/// </para>
/// </summary>
public class FrameRackTests : TestContext
{
    // ─── Fixed rack ───────────────────────────────────────────────────────────

    [Fact]
    public void Rack_RendersAllNineBalls()
    {
        var cut = RenderComponent<FrameRack>();

        cut.FindAll(".nn-rack__ball").Should().HaveCount(9,
            "every ball must be present every frame — the rack never changes shape");
    }

    [Fact]
    public void Rack_BallsAppearInAscendingOrder()
    {
        // Position is the whole point: ball 1 top-left, ball 9 bottom-right,
        // every frame. The desktop grid walks the active cell across nine
        // columns, so no control is ever twice in the same place and muscle
        // memory is impossible. Order here is load-bearing, not cosmetic.
        var cut = RenderComponent<FrameRack>();

        var labels = cut.FindAll(".nn-rack__ball")
            .Select(b => b.GetAttribute("aria-label") ?? "")
            .ToList();

        for (int n = 1; n <= 9; n++)
        {
            labels[n - 1].Should().StartWith($"Ball {n},",
                $"ball {n} must occupy rack position {n}");
        }
    }

    [Fact]
    public void Rack_NineBall_IsMarkedAsWorthTwo()
    {
        // The 9 scoring 2 is the app's most-missed rule and is surfaced
        // nowhere else in the scoring UI.
        var cut = RenderComponent<FrameRack>();

        cut.FindAll(".nn-rack__worth").Should().HaveCount(1,
            "only the 9-ball carries a points multiplier");

        var nine = cut.FindAll(".nn-rack__ball")[8];
        nine.GetAttribute("aria-label").Should().Contain("worth 2 points");
    }

    [Fact]
    public void Rack_NonNineBalls_AnnounceOnePoint()
    {
        var cut = RenderComponent<FrameRack>();

        var three = cut.FindAll(".nn-rack__ball")[2];
        three.GetAttribute("aria-label").Should().Contain("worth 1 point");
    }

    // ─── Selection state ──────────────────────────────────────────────────────

    [Fact]
    public void Rack_SelectedBalls_HaveAriaPressedTrue()
    {
        var selected = new HashSet<int> { 2, 5, 9 };

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BallsPocketed, selected));

        var balls = cut.FindAll(".nn-rack__ball");

        balls[1].GetAttribute("aria-pressed").Should().Be("true");
        balls[4].GetAttribute("aria-pressed").Should().Be("true");
        balls[8].GetAttribute("aria-pressed").Should().Be("true");

        balls[0].GetAttribute("aria-pressed").Should().Be("false");
        balls[7].GetAttribute("aria-pressed").Should().Be("false");
    }

    [Fact]
    public void Rack_SelectedBalls_AnnouncePocketedState()
    {
        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BallsPocketed, new HashSet<int> { 4 }));

        var balls = cut.FindAll(".nn-rack__ball");
        balls[3].GetAttribute("aria-label").Should().EndWith("pocketed");
        balls[2].GetAttribute("aria-label").Should().EndWith("not pocketed");
    }

    [Fact]
    public void Rack_NullSelection_TreatedAsEmpty()
    {
        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BallsPocketed, (IReadOnlySet<int>?)null));

        cut.FindAll(".nn-rack__ball")
            .Should().OnlyContain(b => b.GetAttribute("aria-pressed") == "false");
    }

    // ─── Break bar ────────────────────────────────────────────────────────────

    [Fact]
    public void Rack_BreakBar_ReflectsBonusState()
    {
        var off = RenderComponent<FrameRack>(p => p.Add(x => x.BreakBonus, false));
        off.Find(".nn-rack__break").GetAttribute("aria-pressed").Should().Be("false");

        var on = RenderComponent<FrameRack>(p => p.Add(x => x.BreakBonus, true));
        on.Find(".nn-rack__break").GetAttribute("aria-pressed").Should().Be("true");
        on.Find(".nn-rack__break").ClassList.Should().Contain("nn-rack__break--on");
    }

    [Fact]
    public void Rack_ClickingBreakBar_FiresOnBreakToggle()
    {
        bool fired = false;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.OnBreakToggle, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-rack__break").Click();

        fired.Should().BeTrue();
    }

    // ─── Event wiring ─────────────────────────────────────────────────────────

    [Fact]
    public void Rack_ClickingBall_FiresOnBallToggle_WithThatNumber()
    {
        int? received = null;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.OnBallToggle, EventCallback.Factory.Create<int>(this, n => received = n)));

        cut.FindAll(".nn-rack__ball")[6].Click();   // seventh cell => ball 7

        received.Should().Be(7,
            "the rack position and the ball number must not drift apart");
    }

    [Fact]
    public void Rack_ClickingClear_FiresOnBallsClear()
    {
        bool fired = false;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BallsPocketed, new HashSet<int> { 1 })
            .Add(x => x.OnBallsClear, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-rack__action").Click();

        fired.Should().BeTrue();
    }

    [Fact]
    public void Rack_ClickingBreakAndRun_FiresOnBreakAndRun()
    {
        bool fired = false;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.OnBreakAndRun, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-rack__action--run").Click();

        fired.Should().BeTrue();
    }

    // ─── Clear gating ─────────────────────────────────────────────────────────

    [Fact]
    public void Rack_Clear_IsDisabled_WhenNothingEntered()
    {
        var cut = RenderComponent<FrameRack>();

        cut.Find(".nn-rack__action").HasAttribute("disabled").Should().BeTrue(
            "there is nothing to clear on an untouched frame");
    }

    [Fact]
    public void Rack_Clear_IsEnabled_WhenOnlyBreakBonusSet()
    {
        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BreakBonus, true));

        cut.Find(".nn-rack__action").HasAttribute("disabled").Should().BeFalse(
            "a break bonus alone is still something to clear");
    }

    // ─── Busy gating (double-tap protection) ──────────────────────────────────

    [Fact]
    public void Rack_Disabled_DisablesEveryControl()
    {
        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.BallsPocketed, new HashSet<int> { 3 })
            .Add(x => x.Disabled, true));

        cut.Find(".nn-rack__break").HasAttribute("disabled").Should().BeTrue();
        cut.FindAll(".nn-rack__ball").Should()
            .OnlyContain(b => b.HasAttribute("disabled"));
        cut.FindAll(".nn-rack__action").Should()
            .OnlyContain(b => b.HasAttribute("disabled"));
    }

    [Fact]
    public void Rack_Disabled_SuppressesBallEvent()
    {
        int? received = null;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.Disabled, true)
            .Add(x => x.OnBallToggle, EventCallback.Factory.Create<int>(this, n => received = n)));

        // bUnit's Click() bypasses native disabled gating, so the handler has
        // to reject it too — otherwise a tap landing mid-commit scores against
        // the next frame.
        cut.FindAll(".nn-rack__ball")[0].Click();

        received.Should().BeNull();
    }

    [Fact]
    public void Rack_Disabled_SuppressesBreakEvent()
    {
        bool fired = false;

        var cut = RenderComponent<FrameRack>(p => p
            .Add(x => x.Disabled, true)
            .Add(x => x.OnBreakToggle, EventCallback.Factory.Create(this, () => fired = true)));

        cut.Find(".nn-rack__break").Click();

        fired.Should().BeFalse();
    }

    // ─── Accessibility ────────────────────────────────────────────────────────

    [Fact]
    public void Rack_HasGroupRole_AndAccessibleName()
    {
        var cut = RenderComponent<FrameRack>();

        var root = cut.Find(".nn-rack");
        root.GetAttribute("role").Should().Be("group");
        root.GetAttribute("aria-label").Should().Be("Score this frame");
    }

    [Fact]
    public void Rack_EveryControl_IsAButton()
    {
        // Nothing here may be a div with a click handler: this surface is used
        // one-handed at a table and must stay operable by keyboard and by
        // assistive tech without bespoke key handling.
        var cut = RenderComponent<FrameRack>();

        cut.FindAll(".nn-rack button").Should().HaveCount(
            1 + 9 + 2,
            "break bar, nine balls, Clear and Break & run");

        cut.FindAll(".nn-rack button").Should()
            .OnlyContain(b => b.GetAttribute("type") == "button",
                "an unspecified type submits the enclosing form");
    }
}
