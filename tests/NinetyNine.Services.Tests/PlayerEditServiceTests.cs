using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;
using NinetyNine.Services;
using NinetyNine.Services.Maintenance;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class PlayerEditServiceTests(MongoFixture fixture)
{
    private IPlayerService CreateService(out INinetyNineDbContext ctx)
    {
        ctx = fixture.CreateDbContext();
        var playerRepo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var avatarStore = new GridFsAvatarStore(ctx, NullLogger<GridFsAvatarStore>.Instance);
        var avatarSvc = new AvatarService(avatarStore, NullLogger<AvatarService>.Instance);
        var friends = new FriendshipRepository(ctx, NullLogger<FriendshipRepository>.Instance);
        var members = new CommunityMemberRepository(ctx, NullLogger<CommunityMemberRepository>.Instance);
        var communities = new CommunityRepository(ctx, NullLogger<CommunityRepository>.Instance);
        var blocks = new PlayerBlockRepository(ctx, NullLogger<PlayerBlockRepository>.Instance);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:EmailHashKey"] = "test-key" })
            .Build();
        return new PlayerService(playerRepo, avatarStore, avatarSvc,
            friends, members, communities, blocks,
            new PlaySessionRepository(ctx, NullLogger<PlaySessionRepository>.Instance),
            new RackRepository(ctx, NullLogger<RackRepository>.Instance),
            new DrillSessionRepository(ctx, NullLogger<DrillSessionRepository>.Instance),
            new CommunityMessageRepository(ctx), config,
            NullLogger<PlayerService>.Instance);
    }

    [Fact]
    public async Task EditPlayer_RenamesAndClearsFargo_OnlyWhenApplied()
    {
        var svc = CreateService(out var ctx);
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var editor = new PlayerEditService(repo, svc);
        var player = await svc.RegisterAsync("gina", "Mock", "mock-sub-edit");
        player.FargoRating = 625;
        await repo.UpdateAsync(player);
        await svc.RegisterAsync("Taken", "Mock", "mock-sub-taken");
        var edit = new PlayerEdit("gina", "Gina", ClearFargo: true);

        (await editor.EditAsync(edit, apply: false)).Value.Should().Equal("display name: gina -> Gina", "Fargo: 625 -> blank");
        (await repo.GetByIdAsync(player.PlayerId))!.DisplayName.Should().Be("gina");

        (await editor.EditAsync(edit, apply: true)).Success.Should().BeTrue();
        var after = (await repo.GetByIdAsync(player.PlayerId))!;
        after.DisplayName.Should().Be("Gina");
        after.FargoRating.Should().BeNull();
        after.EmailAddress.Should().Be(player.EmailAddress);

        (await editor.EditAsync(edit, apply: true)).ErrorCode.Should().Be("PlayerNotFound");
        foreach (var bad in new[] { "Taken", "no spaces", "<b>" })
            (await editor.EditAsync(new PlayerEdit("Gina", bad, false), apply: true)).ErrorCode.Should().Be("NameNotAvailable");
    }
}
