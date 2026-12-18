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
        return new PlayerService(playerRepo, avatarStore, avatarSvc,
            friends, members, communities,
            new CommunityMessageRepository(ctx),
            new NotificationService(
                new NotificationRepository(ctx, NullLogger<NotificationRepository>.Instance), playerRepo,
                new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
                NullLogger<NotificationService>.Instance),
            ctx,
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

    [Fact]
    public async Task EditPlayer_SetsANewAddressAsNotVerified_AndNeverPrintsIt()
    {
        var svc = CreateService(out var ctx);
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var editor = new PlayerEditService(repo, svc);
        var player = await svc.RegisterAsync("Gus", "Mock", "mock-sub-gus");
        player.EmailAddress = "gus@example.local";
        player.EmailVerified = true;
        player.PasswordResetToken = "old-link";
        player.PendingEmailAddress = "half-done@players.winnerbreaks.com";
        await repo.UpdateAsync(player);
        var other = await svc.RegisterAsync("Other", "Mock", "mock-sub-other");
        other.EmailAddress = "taken@players.winnerbreaks.com";
        await repo.UpdateAsync(other);

        const string Fresh = "gus.real@players.winnerbreaks.com";
        var dry = await editor.EditAsync(new PlayerEdit("Gus", null, false, $" {Fresh.ToUpperInvariant()} "), apply: false);
        dry.Value.Should().ContainSingle().Which.Should().NotContain("@").And.Contain("not verified");
        (await repo.GetByIdAsync(player.PlayerId))!.EmailAddress.Should().Be("gus@example.local", "a dry run changes nothing");

        (await editor.EditAsync(new PlayerEdit("Gus", null, false, Fresh), apply: true)).Success.Should().BeTrue();
        var after = (await repo.GetByIdAsync(player.PlayerId))!;
        (after.EmailAddress, after.EmailVerified).Should().Be((Fresh, false));
        (after.PasswordResetToken, after.PendingEmailAddress).Should().Be((null, null));

        (await editor.EditAsync(new PlayerEdit("Gus", null, false, "taken@players.winnerbreaks.com"), apply: true))
            .ErrorCode.Should().Be("EmailNotAvailable");
        (await editor.EditAsync(new PlayerEdit("Gus", null, false, "gus@example.local"), apply: true))
            .ErrorCode.Should().Be("EmailCannotReceive");
        (await editor.EditAsync(new PlayerEdit("Gus", null, false, Fresh), apply: true)).Value.Should().BeEmpty("it is already that");
    }
}
