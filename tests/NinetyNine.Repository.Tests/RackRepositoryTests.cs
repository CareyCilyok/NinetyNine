using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Repository.Tests;

/// <summary>
/// Integration tests for <see cref="RackRepository"/> — the write path for
/// disciplines other than NinetyNine.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class RackRepositoryTests(MongoFixture fixture)
{
    private RackRepository CreateRepo()
    {
        var ctx = fixture.CreateDbContext();
        return new RackRepository(ctx, NullLogger<RackRepository>.Instance);
    }

    private static Rack RackFor(
        Guid sessionId,
        int number,
        GameDiscipline discipline = GameDiscipline.NineBall,
        bool complete = false)
    {
        var rack = new Rack
        {
            SessionId = sessionId,
            RackNumber = number,
            Discipline = discipline,
            BreakingSeat = 0,
            CompletedAt = complete ? DateTime.UtcNow : null,
            WinningSeat = complete ? 0 : null,
        };
        rack.Turns.Add(new Turn
        {
            RackId = rack.RackId,
            TurnNumber = 1,
            Seat = 0,
            IsBreak = true,
            EndReason = complete ? TurnEndReason.RackCleared : TurnEndReason.InProgress,
            EndedAt = complete ? DateTime.UtcNow : null,
        });
        return rack;
    }

    [Fact]
    public async Task Create_ThenGetById_RoundTrips()
    {
        var repo = CreateRepo();
        var rack = RackFor(Guid.NewGuid(), 1);

        await repo.CreateAsync(rack);
        var back = await repo.GetByIdAsync(rack.RackId);

        back.Should().NotBeNull();
        back!.RackNumber.Should().Be(1);
        back.Discipline.Should().Be(GameDiscipline.NineBall);
        back.Turns.Should().ContainSingle();
    }

    [Fact]
    public async Task GetBySession_ReturnsRacksInRackNumberOrder()
    {
        var repo = CreateRepo();
        var sessionId = Guid.NewGuid();

        // Insert out of order — ordering must come from the query, not luck.
        await repo.CreateAsync(RackFor(sessionId, 3, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 1, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 2, complete: true));

        var racks = await repo.GetBySessionAsync(sessionId);

        racks.Select(r => r.RackNumber).Should().ContainInOrder(1, 2, 3);
    }

    [Fact]
    public async Task GetBySession_IsScopedToThatSession()
    {
        var repo = CreateRepo();
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();

        await repo.CreateAsync(RackFor(mine, 1, complete: true));
        await repo.CreateAsync(RackFor(theirs, 1, complete: true));
        await repo.CreateAsync(RackFor(theirs, 2, complete: true));

        (await repo.GetBySessionAsync(mine)).Should().ContainSingle();
        (await repo.GetBySessionAsync(theirs)).Should().HaveCount(2);
    }

    [Fact]
    public async Task GetActiveForSession_ReturnsOnlyTheOpenRack()
    {
        var repo = CreateRepo();
        var sessionId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(sessionId, 1, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 2, complete: true));
        var live = RackFor(sessionId, 3);
        await repo.CreateAsync(live);

        var active = await repo.GetActiveForSessionAsync(sessionId);

        active.Should().NotBeNull();
        active!.RackId.Should().Be(live.RackId);
        active.RackNumber.Should().Be(3);
        active.IsComplete.Should().BeFalse();
    }

    [Fact]
    public async Task GetActiveForSession_ReturnsNull_WhenEveryRackIsComplete()
    {
        var repo = CreateRepo();
        var sessionId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(sessionId, 1, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 2, complete: true));

        (await repo.GetActiveForSessionAsync(sessionId)).Should().BeNull(
            "a match between racks has no live rack");
    }

    [Fact]
    public async Task GetHighestRackNumber_ReturnsZeroForAMatchWithNoRacks()
    {
        var repo = CreateRepo();

        (await repo.GetHighestRackNumberAsync(Guid.NewGuid())).Should().Be(0,
            "the first rack of a match is number 1, so an empty match is 0");
    }

    [Fact]
    public async Task GetHighestRackNumber_ReturnsTheMaximum()
    {
        var repo = CreateRepo();
        var sessionId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(sessionId, 1, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 2, complete: true));
        await repo.CreateAsync(RackFor(sessionId, 7, complete: true));

        (await repo.GetHighestRackNumberAsync(sessionId)).Should().Be(7);
    }

    [Fact]
    public async Task Update_PersistsAnAddedTurn()
    {
        var repo = CreateRepo();
        var rack = RackFor(Guid.NewGuid(), 1);
        await repo.CreateAsync(rack);

        rack.Turns[0].EndReason = TurnEndReason.Safety;
        rack.Turns[0].EndedAt = DateTime.UtcNow;
        rack.Turns.Add(new Turn
        {
            RackId = rack.RackId,
            TurnNumber = 2,
            Seat = 1,
            Points = 1,
            BallsPocketed = [9],
            EndReason = TurnEndReason.RackCleared,
            EndedAt = DateTime.UtcNow,
        });
        rack.WinningSeat = 1;
        rack.CompletedAt = DateTime.UtcNow;

        (await repo.TryUpdateAsync(rack)).Should().BeTrue();
        var back = await repo.GetByIdAsync(rack.RackId);

        back!.Turns.Should().HaveCount(2);
        back.Turns[0].EndReason.Should().Be(TurnEndReason.Safety);
        back.Turns[1].BallsPocketed.Should().BeEquivalentTo([9]);
        back.WinningSeat.Should().Be(1);
        back.IsComplete.Should().BeTrue();
        back.ValidateRack().Should().BeTrue();
    }

    [Fact]
    public async Task Update_UnknownRack_SavesNothing()
    {
        var repo = CreateRepo();
        var orphan = RackFor(Guid.NewGuid(), 1);

        (await repo.TryUpdateAsync(orphan)).Should().BeFalse();
        (await repo.GetByIdAsync(orphan.RackId)).Should().BeNull();
    }

    [Fact]
    public async Task Update_FromAStaleCopy_IsRefused()
    {
        var repo = CreateRepo();
        var rack = RackFor(Guid.NewGuid(), 1);
        await repo.CreateAsync(rack);

        var phone = (await repo.GetByIdAsync(rack.RackId))!;
        var laptop = (await repo.GetByIdAsync(rack.RackId))!;

        phone.BreakingSeat = 1;
        (await repo.TryUpdateAsync(phone)).Should().BeTrue();
        laptop.BreakingSeat = 0;
        (await repo.TryUpdateAsync(laptop)).Should().BeFalse();
        laptop.Version.Should().Be(0, "a refused copy keeps the version it was read at");

        (await repo.GetByIdAsync(rack.RackId))!.BreakingSeat.Should().Be(1);
        (await repo.TryUpdateAsync(phone)).Should().BeTrue("the copy that was saved can be saved again");
    }

    [Fact]
    public async Task DeleteBySession_RemovesOnlyThatSessionsRacks()
    {
        var repo = CreateRepo();
        var doomed = Guid.NewGuid();
        var kept = Guid.NewGuid();

        await repo.CreateAsync(RackFor(doomed, 1, complete: true));
        await repo.CreateAsync(RackFor(doomed, 2, complete: true));
        await repo.CreateAsync(RackFor(kept, 1, complete: true));

        await repo.DeleteBySessionAsync(doomed);

        (await repo.GetBySessionAsync(doomed)).Should().BeEmpty();
        (await repo.GetBySessionAsync(kept)).Should().ContainSingle();
    }

    [Fact]
    public async Task Create_RejectsNull()
    {
        var repo = CreateRepo();

        var act = async () => await repo.CreateAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
