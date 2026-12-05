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
        Guid matchId,
        int number,
        GameDiscipline discipline = GameDiscipline.NineBall,
        bool complete = false)
    {
        var rack = new Rack
        {
            MatchId = matchId,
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
    public async Task GetByMatch_ReturnsRacksInRackNumberOrder()
    {
        var repo = CreateRepo();
        var matchId = Guid.NewGuid();

        // Insert out of order — ordering must come from the query, not luck.
        await repo.CreateAsync(RackFor(matchId, 3, complete: true));
        await repo.CreateAsync(RackFor(matchId, 1, complete: true));
        await repo.CreateAsync(RackFor(matchId, 2, complete: true));

        var racks = await repo.GetByMatchAsync(matchId);

        racks.Select(r => r.RackNumber).Should().ContainInOrder(1, 2, 3);
    }

    [Fact]
    public async Task GetByMatch_IsScopedToThatMatch()
    {
        var repo = CreateRepo();
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();

        await repo.CreateAsync(RackFor(mine, 1, complete: true));
        await repo.CreateAsync(RackFor(theirs, 1, complete: true));
        await repo.CreateAsync(RackFor(theirs, 2, complete: true));

        (await repo.GetByMatchAsync(mine)).Should().ContainSingle();
        (await repo.GetByMatchAsync(theirs)).Should().HaveCount(2);
    }

    [Fact]
    public async Task GetActiveForMatch_ReturnsOnlyTheOpenRack()
    {
        var repo = CreateRepo();
        var matchId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(matchId, 1, complete: true));
        await repo.CreateAsync(RackFor(matchId, 2, complete: true));
        var live = RackFor(matchId, 3);
        await repo.CreateAsync(live);

        var active = await repo.GetActiveForMatchAsync(matchId);

        active.Should().NotBeNull();
        active!.RackId.Should().Be(live.RackId);
        active.RackNumber.Should().Be(3);
        active.IsComplete.Should().BeFalse();
    }

    [Fact]
    public async Task GetActiveForMatch_ReturnsNull_WhenEveryRackIsComplete()
    {
        var repo = CreateRepo();
        var matchId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(matchId, 1, complete: true));
        await repo.CreateAsync(RackFor(matchId, 2, complete: true));

        (await repo.GetActiveForMatchAsync(matchId)).Should().BeNull(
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
        var matchId = Guid.NewGuid();

        await repo.CreateAsync(RackFor(matchId, 1, complete: true));
        await repo.CreateAsync(RackFor(matchId, 2, complete: true));
        await repo.CreateAsync(RackFor(matchId, 7, complete: true));

        (await repo.GetHighestRackNumberAsync(matchId)).Should().Be(7);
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

        await repo.UpdateAsync(rack);
        var back = await repo.GetByIdAsync(rack.RackId);

        back!.Turns.Should().HaveCount(2);
        back.Turns[0].EndReason.Should().Be(TurnEndReason.Safety);
        back.Turns[1].BallsPocketed.Should().BeEquivalentTo([9]);
        back.WinningSeat.Should().Be(1);
        back.IsComplete.Should().BeTrue();
        back.ValidateRack().Should().BeTrue();
    }

    [Fact]
    public async Task Update_UnknownRack_Throws()
    {
        var repo = CreateRepo();
        var orphan = RackFor(Guid.NewGuid(), 1);

        var act = async () => await repo.UpdateAsync(orphan);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task DeleteByMatch_RemovesOnlyThatMatchesRacks()
    {
        var repo = CreateRepo();
        var doomed = Guid.NewGuid();
        var kept = Guid.NewGuid();

        await repo.CreateAsync(RackFor(doomed, 1, complete: true));
        await repo.CreateAsync(RackFor(doomed, 2, complete: true));
        await repo.CreateAsync(RackFor(kept, 1, complete: true));

        await repo.DeleteByMatchAsync(doomed);

        (await repo.GetByMatchAsync(doomed)).Should().BeEmpty();
        (await repo.GetByMatchAsync(kept)).Should().ContainSingle();
    }

    [Fact]
    public async Task Create_RejectsNull()
    {
        var repo = CreateRepo();

        var act = async () => await repo.CreateAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }
}
