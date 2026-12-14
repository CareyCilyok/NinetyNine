namespace NinetyNine.Model.Tests;

public class FeedbackTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    private static FeedbackItem Item(FeedbackStatus status, bool quarantined = false, DateTime? resolvedAt = null) => new()
    {
        Number = 1,
        Status = status,
        Quarantined = quarantined,
        Resolution = status == FeedbackStatus.Resolved ? FeedbackResolution.Answered : null,
        ResolvedAt = resolvedAt,
    };

    private static bool Allowed(FeedbackItem item, FeedbackActorKind actor, FeedbackStatus to, FeedbackResolution? resolution = null) =>
        FeedbackTransitions.Problem(item, actor, to, resolution, Now) is null;

    // ── The triager's table ──────────────────────────────────────────────────

    [Theory]
    [InlineData(FeedbackStatus.New, FeedbackStatus.NeedsInfo, true)]
    [InlineData(FeedbackStatus.New, FeedbackStatus.Accepted, true)]
    [InlineData(FeedbackStatus.New, FeedbackStatus.Held, true)]
    [InlineData(FeedbackStatus.New, FeedbackStatus.Closed, false)]
    [InlineData(FeedbackStatus.NeedsInfo, FeedbackStatus.New, true)]
    [InlineData(FeedbackStatus.NeedsInfo, FeedbackStatus.Accepted, true)]
    [InlineData(FeedbackStatus.Accepted, FeedbackStatus.NeedsInfo, true)]
    [InlineData(FeedbackStatus.Accepted, FeedbackStatus.Held, true)]
    [InlineData(FeedbackStatus.Accepted, FeedbackStatus.New, false)]
    [InlineData(FeedbackStatus.Held, FeedbackStatus.New, true)]
    [InlineData(FeedbackStatus.Held, FeedbackStatus.Accepted, false)]
    [InlineData(FeedbackStatus.Resolved, FeedbackStatus.New, true)]
    [InlineData(FeedbackStatus.Resolved, FeedbackStatus.Closed, true)]
    [InlineData(FeedbackStatus.Resolved, FeedbackStatus.Accepted, false)]
    [InlineData(FeedbackStatus.Resolved, FeedbackStatus.Held, false)]
    public void Triager_MovesWithoutAResolution(FeedbackStatus from, FeedbackStatus to, bool allowed)
    {
        Allowed(Item(from), FeedbackActorKind.Triager, to).Should().Be(allowed);
    }

    [Theory]
    [InlineData(FeedbackStatus.New)]
    [InlineData(FeedbackStatus.NeedsInfo)]
    [InlineData(FeedbackStatus.Accepted)]
    [InlineData(FeedbackStatus.Held)]
    public void Triager_CanResolveAnyOpenItem_ButOnlyWithAResolution(FeedbackStatus from)
    {
        Allowed(Item(from), FeedbackActorKind.Triager, FeedbackStatus.Resolved, FeedbackResolution.Answered).Should().BeTrue();
        Allowed(Item(from), FeedbackActorKind.Triager, FeedbackStatus.Resolved).Should().BeFalse();
    }

    [Fact]
    public void NothingLeavesClosed()
    {
        var closed = Item(FeedbackStatus.Closed);
        foreach (var actor in Enum.GetValues<FeedbackActorKind>())
            foreach (var to in Enum.GetValues<FeedbackStatus>())
            {
                Allowed(closed, actor, to, FeedbackResolution.Answered).Should().BeFalse($"{actor} -> {to}");
                Allowed(closed, actor, to).Should().BeFalse($"{actor} -> {to}");
            }
    }

    // ── The two rules the security argument rests on ─────────────────────────

    [Fact]
    public void OnlyATriagerCanAccept()
    {
        foreach (var from in Enum.GetValues<FeedbackStatus>())
        {
            Allowed(Item(from), FeedbackActorKind.Submitter, FeedbackStatus.Accepted).Should().BeFalse($"submitter from {from}");
            Allowed(Item(from), FeedbackActorKind.System, FeedbackStatus.Accepted).Should().BeFalse($"system from {from}");
        }
    }

    [Fact]
    public void AQuarantinedItemCannotBeAccepted()
    {
        Allowed(Item(FeedbackStatus.New, quarantined: true), FeedbackActorKind.Triager, FeedbackStatus.Accepted).Should().BeFalse();
        Allowed(Item(FeedbackStatus.New, quarantined: true), FeedbackActorKind.Triager, FeedbackStatus.Held).Should().BeTrue();
    }

    // ── The submitter ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(FeedbackStatus.New, true)]
    [InlineData(FeedbackStatus.NeedsInfo, true)]
    [InlineData(FeedbackStatus.Accepted, false)]
    [InlineData(FeedbackStatus.Held, false)]
    public void Submitter_CanWithdrawOnlyBeforeAcceptance(FeedbackStatus from, bool allowed)
    {
        Allowed(Item(from), FeedbackActorKind.Submitter, FeedbackStatus.Closed, FeedbackResolution.Withdrawn).Should().Be(allowed);
    }

    [Fact]
    public void ATriagerCannotWithdrawForThePlayer()
    {
        Allowed(Item(FeedbackStatus.Held), FeedbackActorKind.Triager, FeedbackStatus.Closed, FeedbackResolution.Withdrawn).Should().BeFalse();
    }

    [Fact]
    public void Submitter_CanReopenAResolvedItem_WithinTheWindowOnly()
    {
        var recent = Item(FeedbackStatus.Resolved, resolvedAt: Now.AddDays(-FeedbackTransitions.ReopenWindowDays + 1));
        var old = Item(FeedbackStatus.Resolved, resolvedAt: Now.AddDays(-FeedbackTransitions.ReopenWindowDays - 1));

        Allowed(recent, FeedbackActorKind.Submitter, FeedbackStatus.New).Should().BeTrue();
        Allowed(old, FeedbackActorKind.Submitter, FeedbackStatus.New).Should().BeFalse();
    }

    [Theory]
    [InlineData(FeedbackStatus.Held)]
    [InlineData(FeedbackStatus.NeedsInfo)]
    [InlineData(FeedbackStatus.Resolved)]
    public void Submitter_CannotMakeTriageDecisions(FeedbackStatus to)
    {
        Allowed(Item(FeedbackStatus.New), FeedbackActorKind.Submitter, to, to == FeedbackStatus.Resolved ? FeedbackResolution.Fixed : null)
            .Should().BeFalse();
    }

    // ── The system ───────────────────────────────────────────────────────────

    [Fact]
    public void System_MayOnlyMarkAcceptedWorkFixed_CloseResolved_OrRequeueAnAnswer()
    {
        Allowed(Item(FeedbackStatus.Accepted), FeedbackActorKind.System, FeedbackStatus.Resolved, FeedbackResolution.Fixed).Should().BeTrue();
        Allowed(Item(FeedbackStatus.Accepted), FeedbackActorKind.System, FeedbackStatus.Resolved, FeedbackResolution.WontDo).Should().BeFalse();
        Allowed(Item(FeedbackStatus.New), FeedbackActorKind.System, FeedbackStatus.Resolved, FeedbackResolution.Fixed).Should().BeFalse();
        Allowed(Item(FeedbackStatus.Resolved), FeedbackActorKind.System, FeedbackStatus.Closed).Should().BeTrue();
        Allowed(Item(FeedbackStatus.NeedsInfo), FeedbackActorKind.System, FeedbackStatus.New).Should().BeTrue();
        Allowed(Item(FeedbackStatus.NeedsInfo), FeedbackActorKind.System, FeedbackStatus.Closed, FeedbackResolution.NoReply).Should().BeTrue();
        Allowed(Item(FeedbackStatus.NeedsInfo), FeedbackActorKind.Triager, FeedbackStatus.Closed, FeedbackResolution.NoReply).Should().BeFalse();
    }

    // ── Item invariants ──────────────────────────────────────────────────────

    [Fact]
    public void ANewItem_IsConsistent_AndNeedsWordsUntilItHasSome()
    {
        var item = new FeedbackItem { Number = 7 };

        item.Problem().Should().BeNull();
        item.Status.Should().Be(FeedbackStatus.New);
        item.NeedsWords.Should().BeTrue();
        item.IsOpen.Should().BeTrue();

        item.Body = "the 9 counted once";
        item.NeedsWords.Should().BeFalse();
    }

    [Fact]
    public void Problem_CatchesInconsistentItems()
    {
        new FeedbackItem { Number = 0 }.Problem().Should().NotBeNull();
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Resolved }.Problem().Should().Contain("resolution");
        new FeedbackItem { Number = 1, Resolution = FeedbackResolution.Fixed }.Problem().Should().NotBeNull();
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Resolved, Resolution = FeedbackResolution.Duplicate }
            .Problem().Should().Contain("DuplicateOfNumber");
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Resolved, Resolution = FeedbackResolution.Duplicate, DuplicateOfNumber = 1 }
            .Problem().Should().Contain("itself");
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Accepted, Quarantined = true, WorkOrder = "x" }.Problem().Should().BeNull(
            "an accepted item can be taken back off the board when its unknown sender adds to it");
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Accepted }.Problem().Should().Contain("task");
        new FeedbackItem { Number = 1, Status = FeedbackStatus.Accepted, WorkOrder = "Fix the total" }.Problem().Should().BeNull();
        new FeedbackItem { Number = 1, Change = new FeedbackChange { FixedInVersion = "1.0.0" } }.Problem().Should().Contain("fixed");
        new FeedbackItem { Number = 1, Body = new string('x', FeedbackItem.MaxBodyLength + 1) }.Problem().Should().NotBeNull();
    }
}
