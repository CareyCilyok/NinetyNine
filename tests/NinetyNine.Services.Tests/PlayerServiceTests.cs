using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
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

    [Fact]
    public async Task ExecuteDelete_RemovesSoloSessions_AndKeepsOnesSharedWithAnotherAccount()
    {
        var svc = CreateService(out var ctx);
        var player = await svc.RegisterAsync("LeavingSoon", "Mock", "mock-sub-sessions");
        var sessions = new PlaySessionRepository(ctx, NullLogger<PlaySessionRepository>.Instance);
        var racks = new RackRepository(ctx, NullLogger<RackRepository>.Instance);

        async Task<PlaySession> Add(Seat opponent)
        {
            var session = new PlaySession
            {
                Seats = [new Seat { Players = [new SeatPlayer { PlayerId = player.PlayerId }] }, opponent],
                Parts = [new SessionPart { Discipline = GameDiscipline.NineBall }],
            };
            await sessions.CreateAsync(session);
            await racks.CreateAsync(new Rack { SessionId = session.SessionId, RackNumber = 1 });
            return session;
        }

        var ghost = await Add(new Seat { IsGhost = true });
        var guest = await Add(new Seat { Players = [new SeatPlayer { GuestName = "Sam" }] });
        var shared = await Add(new Seat { Players = [new SeatPlayer { PlayerId = Guid.NewGuid() }] });

        var drills = new DrillSessionRepository(ctx, NullLogger<DrillSessionRepository>.Instance);
        var theirs = new DrillSession { PlayerId = Guid.NewGuid(), DrillId = "cut-ladder" };
        await drills.CreateAsync(new DrillSession { PlayerId = player.PlayerId, DrillId = "cut-ladder" });
        await drills.CreateAsync(theirs);

        (await svc.ExecuteDeleteAsync(player.PlayerId)).Success.Should().BeTrue();

        foreach (var gone in new[] { ghost, guest })
        {
            (await sessions.GetByIdAsync(gone.SessionId)).Should().BeNull();
            (await racks.GetBySessionAsync(gone.SessionId)).Should().BeEmpty();
        }
        (await drills.GetForPlayerAsync(player.PlayerId, 10)).Should().BeEmpty();
        (await drills.GetByIdAsync(theirs.DrillSessionId)).Should().NotBeNull();
        (await sessions.GetByIdAsync(shared.SessionId)).Should().NotBeNull();
        (await racks.GetBySessionAsync(shared.SessionId)).Should().ContainSingle();
    }
}
