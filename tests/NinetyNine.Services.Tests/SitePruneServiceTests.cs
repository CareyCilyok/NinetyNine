using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;
using NinetyNine.Services.Maintenance;
using NinetyNine.Services.SeedData;

namespace NinetyNine.Services.Tests;

/// <summary>
/// The one-time cleanup of a database seeded with the Development mock
/// dataset, run here against a real Development seed in an isolated database:
/// plan, apply, then start in Beta mode and confirm nothing comes back.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class SitePruneServiceTests(MongoFixture fixture)
{
    private sealed class NoAvatars : IAvatarStore
    {
        public Task<string> UploadAsync(Stream content, string contentType, string filename, CancellationToken ct = default)
            => throw new NotSupportedException();
        public Task<(Stream content, string contentType)?> DownloadAsync(string storageKey, CancellationToken ct = default)
            => Task.FromResult<(Stream content, string contentType)?>(null);
        public Task DeleteAsync(string storageKey, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static DataSeeder Seeder(INinetyNineDbContext ctx) => new(
        new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance),
        new VenueRepository(ctx, NullLogger<VenueRepository>.Instance),
        new GameRepository(ctx, NullLogger<GameRepository>.Instance),
        new FriendshipRepository(ctx, NullLogger<FriendshipRepository>.Instance),
        new FriendRequestRepository(ctx, NullLogger<FriendRequestRepository>.Instance),
        new CommunityRepository(ctx, NullLogger<CommunityRepository>.Instance),
        new CommunityMemberRepository(ctx, NullLogger<CommunityMemberRepository>.Instance),
        new CommunityInvitationRepository(ctx, NullLogger<CommunityInvitationRepository>.Instance),
        new CommunityJoinRequestRepository(ctx, NullLogger<CommunityJoinRequestRepository>.Instance),
        new OwnershipTransferRepository(ctx, NullLogger<OwnershipTransferRepository>.Instance),
        new MatchRepository(ctx, NullLogger<MatchRepository>.Instance),
        new FeedbackRepository(ctx, NullLogger<FeedbackRepository>.Instance),
        new FeedbackNoteRepository(ctx),
        new CommunityMessageRepository(ctx),
        new PlaySessionRepository(ctx, NullLogger<PlaySessionRepository>.Instance),
        new RackRepository(ctx, NullLogger<RackRepository>.Instance),
        NullLogger<DataSeeder>.Instance,
        new PasswordHasher<Player>());

    private static readonly PruneRequest TheRequest = new(
        RemoveMock: true,
        RemoveAccounts: ["carey", "carey_b", "Weatherby"],
        Successor: "Weatherby66",
        InheritFrom: "carey",
        ClearGamesOf: ["george", "kyle"],
        OwnVenues: ["Carey's Home Table"]);

    /// <summary>A Development seed plus the two self-registered accounts production has.</summary>
    private static async Task<INinetyNineDbContext> SeedLikeProduction(MongoFixture fixture)
    {
        var ctx = fixture.CreateDbContext();
        await Seeder(ctx).SeedAsync(SeedMode.Development);

        await ctx.Players.InsertManyAsync(
        [
            new Player { DisplayName = "Weatherby66", EmailAddress = "w66@example.test" },
            new Player { DisplayName = "Weatherby", EmailAddress = "w@example.test" },
        ]);

        // A stray unfinished game for a tester who stays.
        var kyle = await ctx.Players.Find(p => p.DisplayName == "kyle").FirstAsync();
        var stray = new Game { PlayerId = kyle.PlayerId, VenueId = Guid.NewGuid() };
        stray.InitializeFrames();
        await ctx.Games.InsertOneAsync(stray);
        return ctx;
    }

    private static async Task<long> Count<T>(IMongoCollection<T> c) =>
        await c.CountDocumentsAsync(FilterDefinition<T>.Empty);

    [Fact]
    public async Task Plan_ChangesNothing()
    {
        var ctx = await SeedLikeProduction(fixture);
        var before = (await Count(ctx.Players), await Count(ctx.Games), await Count(ctx.Matches),
                      await Count(ctx.Friendships), await Count(ctx.Communities), await Count(ctx.CommunityMembers));

        var plan = await new SitePruneService(ctx, new NoAvatars(), new GridFsFeedbackFileStore(ctx, NullLogger<GridFsFeedbackFileStore>.Instance)).PlanAsync(TheRequest);

        plan.IsValid.Should().BeTrue(string.Join(" ", plan.Problems));
        plan.PlayersToRemove.Should().HaveCount(DataSeeder.MockPlayerDisplayNames.Count + 3);
        plan.FeedbackToRemove.Should().Be(11, "the Development seed adds the mock feedback set");
        var after = (await Count(ctx.Players), await Count(ctx.Games), await Count(ctx.Matches),
                     await Count(ctx.Friendships), await Count(ctx.Communities), await Count(ctx.CommunityMembers));
        after.Should().Be(before, "a dry run only reads");
        SitePruneService.Render(plan, applied: false).Should().Contain("DRY RUN").And.Contain("Weatherby66");
    }

    [Fact]
    public async Task Apply_LeavesOnlyRealPeople_AndHandsCareysRoleToTheSuccessor()
    {
        var ctx = await SeedLikeProduction(fixture);
        var svc = new SitePruneService(ctx, new NoAvatars(), new GridFsFeedbackFileStore(ctx, NullLogger<GridFsFeedbackFileStore>.Instance));
        var carey = await ctx.Players.Find(p => p.DisplayName == "carey").FirstAsync();

        await svc.ApplyAsync(await svc.PlanAsync(TheRequest));

        var players = await ctx.Players.Find(FilterDefinition<Player>.Empty).ToListAsync();
        players.Select(p => p.DisplayName).Should().BeEquivalentTo(
            ["Weatherby66", "george", "tom", "jeri", "eli", "kyle"]);
        var w66 = players.Single(p => p.DisplayName == "Weatherby66");
        var keptIds = players.Select(p => p.PlayerId).ToHashSet();

        (await Count(ctx.Games)).Should().Be(0, "no real history existed, and george's and kyle's strays were cleared");
        (await Count(ctx.FeedbackItems)).Should().Be(0, "mock feedback goes with the mock roster");
        (await Count(ctx.FeedbackNotes)).Should().Be(0);
        (await Count(ctx.Matches)).Should().Be(0);
        (await Count(ctx.PlaySessions)).Should().Be(0, "every mock race has a mock player, also those with george or tom");
        (await Count(ctx.Racks)).Should().Be(0);

        // Communities: Global and Pocket Sports survive, owned by the successor.
        var communities = await ctx.Communities.Find(FilterDefinition<Community>.Empty).ToListAsync();
        communities.Select(c => c.Name).Should().BeEquivalentTo(["Global", "Pocket Sports"]);
        communities.Should().OnlyContain(c => c.OwnerPlayerId == w66.PlayerId);

        var members = await ctx.CommunityMembers.Find(FilterDefinition<CommunityMembership>.Empty).ToListAsync();
        members.Should().OnlyContain(m => keptIds.Contains(m.PlayerId), "no membership points at a removed player");
        members.Should().Contain(m => m.PlayerId == w66.PlayerId, "the successor takes carey's seat in Pocket Sports");
        members.Should().NotContain(m => m.PlayerId == carey.PlayerId);

        // Friendships: only between kept people, and the successor has carey's five.
        var friendships = await ctx.Friendships.Find(FilterDefinition<Friendship>.Empty).ToListAsync();
        friendships.Should().OnlyContain(f => keptIds.Contains(f.PlayerAId) && keptIds.Contains(f.PlayerBId));
        friendships.Count(f => f.PlayerAId == w66.PlayerId || f.PlayerBId == w66.PlayerId).Should().Be(5);
        friendships.Select(f => f.PlayerIdsKey).Should().OnlyHaveUniqueItems();

        // Venues: all kept; the home table belongs to the successor.
        var venues = await ctx.Venues.Find(FilterDefinition<Venue>.Empty).ToListAsync();
        venues.Should().HaveCount(DataSeeder.SeededVenueNames.Count);
        venues.Single(v => v.Name == "Carey's Home Table").CreatedByPlayerId.Should().Be(w66.PlayerId);
    }

    [Fact]
    public async Task AfterThePrune_BetaSeed_BringsNothingBack()
    {
        var ctx = await SeedLikeProduction(fixture);
        var svc = new SitePruneService(ctx, new NoAvatars(), new GridFsFeedbackFileStore(ctx, NullLogger<GridFsFeedbackFileStore>.Instance));
        await svc.ApplyAsync(await svc.PlanAsync(TheRequest));

        // A deploy: the site starts in Beta mode. Twice, to prove it is stable.
        await Seeder(ctx).SeedAsync(SeedMode.Beta);
        await Seeder(ctx).SeedAsync(SeedMode.Beta);

        var names = (await ctx.Players.Find(FilterDefinition<Player>.Empty).ToListAsync())
            .Select(p => p.DisplayName).ToList();
        names.Should().BeEquivalentTo(["Weatherby66", "george", "tom", "jeri", "eli", "kyle"]);
        names.Should().NotContain(n => SiteMaintenanceService.Classify(n) == AccountKind.Mock);
        (await Count(ctx.Games)).Should().Be(0);
        (await Count(ctx.Matches)).Should().Be(0);
        (await Count(ctx.PlaySessions)).Should().Be(0);
        (await Count(ctx.CommunityMessages)).Should().Be(0);
        (await Count(ctx.Communities)).Should().Be(2);
    }

    [Fact]
    public async Task DevelopmentSeed_AddsTheMockRacesOnce_AndPutsBackAMissingOne()
    {
        var ctx = fixture.CreateDbContext();
        await Seeder(ctx).SeedAsync(SeedMode.Development);
        (await Count(ctx.PlaySessions)).Should().Be(MockRaces.Templates.Length);
        var racks = await Count(ctx.Racks);

        await Seeder(ctx).SeedAsync(SeedMode.Development);
        (await Count(ctx.PlaySessions)).Should().Be(MockRaces.Templates.Length);
        (await Count(ctx.Racks)).Should().Be(racks);

        // A start that died before the session was written leaves its racks behind.
        await ctx.PlaySessions.DeleteOneAsync(s => s.SessionId == MockRaces.IdOf("nine-ball-race"));
        await Seeder(ctx).SeedAsync(SeedMode.Development);
        (await Count(ctx.PlaySessions)).Should().Be(MockRaces.Templates.Length);
        (await Count(ctx.Racks)).Should().Be(racks, "the same race is played again");
    }

    [Fact]
    public async Task BetaSeed_OnAnEmptyDatabase_CreatesOnlyThePublicVenues()
    {
        var ctx = fixture.CreateDbContext();

        await Seeder(ctx).SeedAsync(SeedMode.Beta);

        var names = (await ctx.Players.Find(FilterDefinition<Player>.Empty).ToListAsync())
            .Select(p => p.DisplayName);
        names.Should().BeEmpty("players on the live site register themselves");
        var venues = await ctx.Venues.Find(FilterDefinition<Venue>.Empty).ToListAsync();
        venues.Should().NotBeEmpty().And.OnlyContain(v => !v.Private, "the private dev-only venue is not seeded");
        (await Count(ctx.Games)).Should().Be(0);
    }

    [Fact]
    public async Task BetaSeed_LeavesAnAccountAlone_WhoeverRegisteredTheName()
    {
        var ctx = fixture.CreateDbContext();
        await ctx.Players.InsertOneAsync(new Player
        {
            DisplayName = "tom",
            EmailAddress = "tom@his-own.example",
            PasswordHash = "his own",
            SchemaVersion = 0,
        });

        await Seeder(ctx).SeedAsync(SeedMode.Beta);

        var tom = (await ctx.Players.Find(FilterDefinition<Player>.Empty).ToListAsync()).Single();
        tom.EmailAddress.Should().Be("tom@his-own.example");
        tom.PasswordHash.Should().Be("his own");
    }

    [Fact]
    public async Task Plan_ReportsProblems_AndApplyRefusesThem()
    {
        var ctx = await SeedLikeProduction(fixture);
        var svc = new SitePruneService(ctx, new NoAvatars(), new GridFsFeedbackFileStore(ctx, NullLogger<GridFsFeedbackFileStore>.Instance));

        var plan = await svc.PlanAsync(TheRequest with
        {
            RemoveAccounts = ["carey", "Weatherby66", "no_such_player"],
        });

        plan.IsValid.Should().BeFalse();
        plan.Problems.Should().Contain(p => p.Contains("no_such_player"));
        plan.Problems.Should().Contain(p => p.Contains("successor") && p.Contains("removed"));

        var apply = () => svc.ApplyAsync(plan);
        await apply.Should().ThrowAsync<InvalidOperationException>();
        (await ctx.Players.CountDocumentsAsync(p => p.DisplayName == "carey")).Should().Be(1, "nothing was applied");
    }
}
