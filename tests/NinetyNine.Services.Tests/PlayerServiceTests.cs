using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;
using NinetyNine.Services;
using NinetyNine.Services.Models;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class PlayerServiceTests(MongoFixture fixture)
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

    private IPlayerService CreateService() => CreateService(out _);

    [Fact]
    public async Task RegisterAsync_CreatesPlayer()
    {
        var svc = CreateService();
        var player = await svc.RegisterAsync("NewPlayer1", "Mock", "mock-sub-001");

        player.Should().NotBeNull();
        player.DisplayName.Should().Be("NewPlayer1");
    }

    [Fact]
    public async Task RegisterAsync_Throws_WhenDisplayNameTaken()
    {
        var svc = CreateService();
        await svc.RegisterAsync("TakenName", "Google", Guid.NewGuid().ToString());

        var act = async () => await svc.RegisterAsync("TakenName", "Google", Guid.NewGuid().ToString());
        await act.Should().ThrowAsync<InvalidOperationException>(
            "duplicate display names should be rejected");
    }

    [Theory]
    [InlineData("x")]         // too short (1 char)
    [InlineData("")]          // empty
    [InlineData("this_name_is_way_too_long_to_be_valid_here")] // > 32 chars
    [InlineData("bad name!")]  // contains invalid characters (space, !)
    [InlineData("has space")]  // space not allowed
    public async Task RegisterAsync_Throws_WhenDisplayNameInvalid(string invalidName)
    {
        var svc = CreateService();
        var act = async () => await svc.RegisterAsync(invalidName, "Google", Guid.NewGuid().ToString());
        await act.Should().ThrowAsync<Exception>(
            $"display name '{invalidName}' should be rejected");
    }

    // LoginAsync is stubbed in WP-01 (returns null); WP-05 will re-implement
    // email/password login and restore these tests.
    [Fact]
    public async Task LoginAsync_ReturnsNull_Stub()
    {
        var svc = CreateService();
        var result = await svc.LoginAsync("Mock", "anyone");
        result.Should().BeNull("LoginAsync is a stub until WP-05 wires email/password auth");
    }

    [Fact]
    public async Task UpdateProfileAsync_UpdatesFieldsAndVisibility()
    {
        var svc = CreateService();
        var providerUserId = Guid.NewGuid().ToString();
        var player = await svc.RegisterAsync("UpdateMe", "Google", providerUserId);

        var update = new PlayerProfileUpdate(
            DisplayName: null,
            EmailAddress: "me@example.com",
            PhoneNumber: "555-4321",
            FirstName: "Updated",
            MiddleName: null,
            LastName: "Last",
            Visibility: new ProfileVisibility { RealNameAudience = Audience.Friends, EmailAudience = Audience.Friends });

        var updated = await svc.UpdateProfileAsync(player.PlayerId, update);
        updated.EmailAddress.Should().Be("me@example.com");
        updated.PhoneNumber.Should().Be("555-4321");
        updated.FirstName.Should().Be("Updated");
        updated.LastName.Should().Be("Last");
        updated.Visibility.RealNameAudience.Should().Be(Audience.Friends);
        updated.Visibility.EmailAudience.Should().Be(Audience.Friends);
    }

    [Fact]
    public async Task IsDisplayNameAvailableAsync_ReturnsTrueWhenFree()
    {
        var svc = CreateService();
        var available = await svc.IsDisplayNameAvailableAsync("CompletelyFreeNameXYZ");
        available.Should().BeTrue();
    }

    [Fact]
    public async Task IsDisplayNameAvailableAsync_ReturnsFalseWhenTaken()
    {
        var svc = CreateService();
        await svc.RegisterAsync("TakenCheck", "Google", Guid.NewGuid().ToString());

        var available = await svc.IsDisplayNameAvailableAsync("TakenCheck");
        available.Should().BeFalse();
    }

    [Fact]
    public async Task IsDisplayNameAvailableAsync_ReturnsFalseWhenInvalidFormat()
    {
        var svc = CreateService();
        // Invalid format — service returns false without querying DB
        var available = await svc.IsDisplayNameAvailableAsync("invalid name!");
        available.Should().BeFalse();
    }

    [Fact]
    public async Task SetAvatarAsync_UploadsAndSetsRef()
    {
        var svc = CreateService(out var ctx);
        var player = await svc.RegisterAsync("AvatarPlayer", "Google", Guid.NewGuid().ToString());

        // Minimal 1×1 PNG
        var pngBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        using var stream = new MemoryStream(pngBytes);
        var result = await svc.SetAvatarAsync(player.PlayerId, stream, "image/png");
        result.Success.Should().BeTrue(result.ErrorMessage);

        // Verify avatar ref was persisted by loading the player from the repository
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var updated = await repo.GetByIdAsync(player.PlayerId);
        updated.Should().NotBeNull();
        updated!.Avatar.Should().NotBeNull("avatar should be set after upload");
        updated.Avatar!.ContentType.Should().Be("image/png");
        updated.Avatar.StorageKey.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SetAvatarAsync_Rejects_InvalidContentType()
    {
        var svc = CreateService();
        var player = await svc.RegisterAsync("AvatarRejectType", "Google", Guid.NewGuid().ToString());

        using var stream = new MemoryStream(new byte[] { 0x00, 0x01 });
        var result = await svc.SetAvatarAsync(player.PlayerId, stream, "application/octet-stream");
        result.Success.Should().BeFalse("unsupported content type must be rejected");
        result.ErrorCode.Should().Be(AvatarService.ErrorUnsupportedType);
    }

    [Fact]
    public async Task SetAvatarAsync_Rejects_OversizedImage()
    {
        var svc = CreateService();
        var player = await svc.RegisterAsync("AvatarRejectSize", "Google", Guid.NewGuid().ToString());

        // Create a seekable stream > 2MB
        var oversized = new byte[3 * 1024 * 1024]; // 3MB
        using var stream = new MemoryStream(oversized);
        var result = await svc.SetAvatarAsync(player.PlayerId, stream, "image/png");
        result.Success.Should().BeFalse("images > 2MB must be rejected");
        result.ErrorCode.Should().Be(AvatarService.ErrorTooLarge);
    }

    [Fact]
    public async Task SetAvatarAsync_RejectedUpload_LeavesExistingAvatarIntact()
    {
        // Regression: the old implementation deleted the current avatar BEFORE
        // processing the new one, so a rejected upload left the player pointing
        // at a deleted blob.
        var svc = CreateService(out var ctx);
        var player = await svc.RegisterAsync("AvatarKeepOld", "Google", Guid.NewGuid().ToString());
        var pngBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        using (var good = new MemoryStream(pngBytes))
            (await svc.SetAvatarAsync(player.PlayerId, good, "image/png")).Success.Should().BeTrue();

        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var original = (await repo.GetByIdAsync(player.PlayerId))!.Avatar!;

        using var bad = new MemoryStream("not an image"u8.ToArray());
        var result = await svc.SetAvatarAsync(player.PlayerId, bad, "image/png");

        result.Success.Should().BeFalse();
        var after = (await repo.GetByIdAsync(player.PlayerId))!.Avatar;
        after.Should().NotBeNull();
        after!.StorageKey.Should().Be(original.StorageKey, "a rejected upload must not replace the avatar");
        var store = new GridFsAvatarStore(ctx, NullLogger<GridFsAvatarStore>.Instance);
        (await store.DownloadAsync(original.StorageKey)).Should().NotBeNull(
            "the existing avatar's blob must survive a rejected upload");
    }

    [Fact]
    public async Task SetAvatarAsync_Replacement_DeletesThePreviousBlob()
    {
        var svc = CreateService(out var ctx);
        var player = await svc.RegisterAsync("AvatarReplace", "Google", Guid.NewGuid().ToString());
        var pngBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        using (var first = new MemoryStream(pngBytes))
            (await svc.SetAvatarAsync(player.PlayerId, first, "image/png")).Success.Should().BeTrue();
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var firstKey = (await repo.GetByIdAsync(player.PlayerId))!.Avatar!.StorageKey;

        using (var second = new MemoryStream(pngBytes))
            (await svc.SetAvatarAsync(player.PlayerId, second, "image/png")).Success.Should().BeTrue();

        var secondKey = (await repo.GetByIdAsync(player.PlayerId))!.Avatar!.StorageKey;
        secondKey.Should().NotBe(firstKey);
        var store = new GridFsAvatarStore(ctx, NullLogger<GridFsAvatarStore>.Instance);
        (await store.DownloadAsync(firstKey)).Should().BeNull("the replaced blob is deleted");
        (await store.DownloadAsync(secondKey)).Should().NotBeNull();
    }

    [Fact]
    public async Task RemoveAvatarAsync_ClearsRefAndDeletesBlob()
    {
        var svc = CreateService(out var ctx);
        var player = await svc.RegisterAsync("RemoveAvatar", "Google", Guid.NewGuid().ToString());

        // Upload an avatar first
        var pngBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        using var stream = new MemoryStream(pngBytes);
        (await svc.SetAvatarAsync(player.PlayerId, stream, "image/png")).Success.Should().BeTrue();

        // Now remove it
        await svc.RemoveAvatarAsync(player.PlayerId);

        // Verify via repository that avatar ref is cleared
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var updated = await repo.GetByIdAsync(player.PlayerId);
        updated!.Avatar.Should().BeNull("avatar ref should be cleared after removal");
    }

    private static async Task<Player> Leaver(IPlayerService svc, INinetyNineDbContext ctx, string name, DateTime? due)
    {
        var player = await svc.RegisterAsync(name, "Mock", Guid.NewGuid().ToString());
        player.EmailAddress = $"{name.ToLowerInvariant()}@example.local";
        player.FirstName = "Pat";
        player.PasswordHash = "hash";
        player.DeletionScheduledAt = due;
        await ctx.Players.ReplaceOneAsync(p => p.PlayerId == player.PlayerId, player);
        return player;
    }

    [Fact]
    public async Task DeleteDueAccounts_ErasesOnlyThoseWhoseDateHasCome_AndWorksForSeveral()
    {
        var svc = CreateService(out var ctx);
        var due = await Leaver(svc, ctx, "DueOne", DateTime.UtcNow.AddMinutes(-1));
        var alsoDue = await Leaver(svc, ctx, "DueTwo", DateTime.UtcNow.AddDays(-3));
        var later = await Leaver(svc, ctx, "Later", DateTime.UtcNow.AddHours(1));
        var staying = await Leaver(svc, ctx, "Staying", null);

        (await svc.DeleteDueAccountsAsync()).Should().Be(2);
        (await svc.DeleteDueAccountsAsync()).Should().Be(0);

        var players = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        foreach (var gone in new[] { due, alsoDue })
        {
            var after = (await players.GetByIdAsync(gone.PlayerId))!;
            after.RetiredAt.Should().NotBeNull();
            after.DeletionScheduledAt.Should().BeNull();
            (after.EmailAddress, after.FirstName, after.PasswordHash).Should().Be(("", null, ""));
            after.DisplayName.Should().Be(gone.DisplayName, "past sets still show who played");
        }
        foreach (var kept in new[] { later, staying })
        {
            var after = (await players.GetByIdAsync(kept.PlayerId))!;
            after.RetiredAt.Should().BeNull();
            after.EmailAddress.Should().NotBeEmpty();
        }

        (await players.SearchAsync("DueOne", 10)).Should().BeEmpty("nobody can befriend a deleted account");
        (await players.DisplayNameExistsAsync("DueOne")).Should().BeTrue("the name stays taken");
    }

    [Fact]
    public async Task DeleteDueAccounts_PutsOffAnOwner_AndTellsThemOnce()
    {
        var svc = CreateService(out var ctx);
        var owner = await Leaver(svc, ctx, "LateOwner", DateTime.UtcNow.AddMinutes(-1));
        await ctx.Communities.InsertOneAsync(new Community { Name = "Late", Slug = "late", OwnerPlayerId = owner.PlayerId });

        (await svc.DeleteDueAccountsAsync()).Should().Be(0);
        (await svc.DeleteDueAccountsAsync()).Should().Be(0);

        var after = await ctx.Players.Find(p => p.PlayerId == owner.PlayerId).SingleAsync();
        after.RetiredAt.Should().BeNull();
        after.DeletionScheduledAt.Should().BeAfter(DateTime.UtcNow.AddHours(23));
        (await ctx.Notifications.CountDocumentsAsync(n => n.PlayerId == owner.PlayerId)).Should().Be(1);
    }

    [Fact]
    public async Task ExecuteDelete_KeepsEverythingPlayed_AndRemovesWhatTiesThemToOthers()
    {
        var svc = CreateService(out var ctx);
        var player = await Leaver(svc, ctx, "LeavingSoon", null);
        var (me, other, third) = (player.PlayerId, Guid.NewGuid(), Guid.NewGuid());

        foreach (var opponent in new[]
                 {
                     new Seat { IsGhost = true },
                     new Seat { Players = [new SeatPlayer { GuestName = "Sam" }] },
                     new Seat { Players = [new SeatPlayer { PlayerId = other }] },
                 })
        {
            var session = new PlaySession
            {
                Seats = [new Seat { Players = [new SeatPlayer { PlayerId = me }] }, opponent],
                Parts = [new SessionPart { Discipline = GameDiscipline.NineBall }],
            };
            await ctx.PlaySessions.InsertOneAsync(session);
            await ctx.Racks.InsertOneAsync(new Rack { SessionId = session.SessionId, RackNumber = 1 });
        }
        await ctx.DrillSessions.InsertOneAsync(new DrillSession { PlayerId = me, DrillId = "cut-ladder" });

        await ctx.Friendships.InsertOneAsync(Friendship.Create(me, other));
        await ctx.PlayerBlocks.InsertOneAsync(new PlayerBlock { BlockerPlayerId = third, BlockedPlayerId = me });
        await ctx.FriendRequests.InsertManyAsync([
            new FriendRequest { FromPlayerId = me, ToPlayerId = third },
            new FriendRequest { FromPlayerId = other, ToPlayerId = me },
            new FriendRequest { FromPlayerId = other, ToPlayerId = third }]);
        await ctx.CommunityInvitations.InsertOneAsync(new CommunityInvitation { InvitedPlayerId = me, InvitedByPlayerId = other });
        await ctx.CommunityJoinRequests.InsertOneAsync(new CommunityJoinRequest { PlayerId = me });
        await ctx.Notifications.InsertManyAsync([new Notification { PlayerId = me }, new Notification { PlayerId = other }]);
        await ctx.Venues.InsertManyAsync([
            new Venue { Name = "Home", Address = "1 Main St", Private = true, CreatedByPlayerId = me },
            new Venue { Name = "The Hall", Address = "2 Main St", CreatedByPlayerId = me }]);

        (await svc.ExecuteDeleteAsync(me)).Success.Should().BeTrue();

        (await ctx.PlaySessions.CountDocumentsAsync(_ => true)).Should().Be(3);
        (await ctx.Racks.CountDocumentsAsync(_ => true)).Should().Be(3);
        (await ctx.DrillSessions.CountDocumentsAsync(d => d.PlayerId == me)).Should().Be(1);

        (await ctx.Friendships.CountDocumentsAsync(_ => true)).Should().Be(0);
        (await ctx.PlayerBlocks.CountDocumentsAsync(_ => true)).Should().Be(0);
        (await ctx.FriendRequests.CountDocumentsAsync(_ => true)).Should().Be(1, "only the one between two others is left");
        (await ctx.CommunityInvitations.CountDocumentsAsync(_ => true)).Should().Be(0);
        (await ctx.CommunityJoinRequests.CountDocumentsAsync(_ => true)).Should().Be(0);
        (await ctx.Notifications.Find(_ => true).SingleAsync()).PlayerId.Should().Be(other);
        (await ctx.Venues.Find(v => v.Name == "Home").SingleAsync()).Address.Should().BeEmpty();
        (await ctx.Venues.Find(v => v.Name == "The Hall").SingleAsync()).Address.Should().Be("2 Main St");
    }
}
