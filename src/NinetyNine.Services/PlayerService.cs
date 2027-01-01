using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;
using NinetyNine.Services.Models;

namespace NinetyNine.Services;

/// <summary>
/// Implements player registration, login, profile management, and avatar operations.
/// </summary>
public sealed partial class PlayerService(
    IPlayerRepository playerRepository,
    IAvatarStore avatarStore,
    AvatarService avatarService,
    IFriendshipRepository friendshipRepository,
    ICommunityMemberRepository communityMemberRepository,
    ICommunityRepository communityRepository,
    ICommunityMessageRepository communityMessageRepository,
    INotificationService notifications,
    INinetyNineDbContext db,
    ILogger<PlayerService> logger)
    : IPlayerService
{
    [GeneratedRegex(@"^[a-zA-Z0-9_\-]{2,32}$", RegexOptions.Compiled)]
    private static partial Regex DisplayNameRegex();

    public async Task<Player> RegisterAsync(
        string displayName, string provider, string providerUserId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        // provider and providerUserId are kept in the signature for interface compatibility;
        // they are no longer persisted on the Player. WP-05 will replace this method body
        // with email/password registration.

        ValidateDisplayNameFormat(displayName);

        bool nameExists = await playerRepository.DisplayNameExistsAsync(displayName, ct);
        if (nameExists)
            throw new InvalidOperationException($"Display name '{displayName}' is already taken.");

        var player = new Player
        {
            DisplayName = displayName,
            CreatedAt = DateTime.UtcNow
        };

        await playerRepository.CreateAsync(player, ct);
        logger.LogInformation(
            "Registered new player {PlayerId} with DisplayName '{DisplayName}'",
            player.PlayerId, displayName);

        return player;
    }

    public Task<Player?> LoginAsync(
        string provider, string providerUserId, CancellationToken ct = default)
    {
        // TODO(WP-05): implement email/password login. OAuth login removed in WP-01.
        return Task.FromResult<Player?>(null);
    }

    public async Task<Player> UpdateProfileAsync(
        Guid playerId, PlayerProfileUpdate update, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        var player = await GetRequiredPlayerAsync(playerId, ct);

        if (update.DisplayName is not null)
        {
            ValidateDisplayNameFormat(update.DisplayName);

            if (!string.Equals(update.DisplayName, player.DisplayName, StringComparison.Ordinal))
            {
                bool nameExists = await playerRepository.DisplayNameExistsAsync(update.DisplayName, ct);
                if (nameExists)
                    throw new InvalidOperationException($"Display name '{update.DisplayName}' is already taken.");

                player.DisplayName = update.DisplayName;
            }
        }

        if (update.EmailAddress is not null) player.EmailAddress = update.EmailAddress.ToLowerInvariant();
        if (update.PhoneNumber is not null) player.PhoneNumber = update.PhoneNumber;
        if (update.FirstName is not null) player.FirstName = update.FirstName;
        if (update.MiddleName is not null) player.MiddleName = update.MiddleName;
        if (update.LastName is not null) player.LastName = update.LastName;
        if (update.Visibility is not null) player.Visibility = update.Visibility;

        await playerRepository.UpdateAsync(player, ct);
        logger.LogDebug("Updated profile for player {PlayerId}", playerId);

        return player;
    }

    public async Task<bool> IsDisplayNameAvailableAsync(
        string displayName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        if (!DisplayNameRegex().IsMatch(displayName))
            return false;

        return !await playerRepository.DisplayNameExistsAsync(displayName, ct);
    }

    public async Task<ServiceResult> SetAvatarAsync(
        Guid playerId, Stream imageContent, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(imageContent);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        var player = await GetRequiredPlayerAsync(playerId, ct);

        // Store the new avatar BEFORE touching the old one. Deleting first meant a
        // rejected upload left the player pointing at a deleted blob — a broken avatar.
        var stored = await avatarService.ProcessAndStoreAsync(player, imageContent, contentType, ct);
        if (!stored.Success)
            return ServiceResult.Fail(stored.ErrorCode!, stored.ErrorMessage!);

        var previous = player.Avatar;
        player.Avatar = stored.Value;
        await playerRepository.UpdateAsync(player, ct);

        // The player now references the new blob, so the old one is unreachable.
        // A failure here only leaks an orphaned blob; it must not fail the upload.
        if (previous is not null)
        {
            try
            {
                await avatarStore.DeleteAsync(previous.StorageKey, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed to delete replaced avatar {StorageKey} for player {PlayerId}",
                    previous.StorageKey, playerId);
            }
        }

        return ServiceResult.Ok();
    }

    public async Task RemoveAvatarAsync(Guid playerId, CancellationToken ct = default)
    {
        var player = await GetRequiredPlayerAsync(playerId, ct);

        if (player.Avatar is null)
        {
            logger.LogDebug("Player {PlayerId} has no avatar to remove", playerId);
            return;
        }

        await avatarStore.DeleteAsync(player.Avatar.StorageKey, ct);
        player.Avatar = null;
        await playerRepository.UpdateAsync(player, ct);
        logger.LogInformation("Removed avatar for player {PlayerId}", playerId);
    }

    private async Task<Player> GetRequiredPlayerAsync(Guid playerId, CancellationToken ct)
    {
        var player = await playerRepository.GetByIdAsync(playerId, ct);
        if (player is null)
            throw new KeyNotFoundException($"Player {playerId} not found.");
        return player;
    }

    private static void ValidateDisplayNameFormat(string displayName)
    {
        if (!DisplayNameRegex().IsMatch(displayName))
            throw new ArgumentException(
                "Display name must be 2–32 characters and contain only letters, digits, underscores, or hyphens.",
                nameof(displayName));
    }

    /// <inheritdoc/>
    public async Task<ViewerScopedPlayerProfile?> GetProfileForViewerAsync(
        Guid targetId, Guid? viewerId, CancellationToken ct = default)
    {
        var target = await playerRepository.GetByIdAsync(targetId, ct);
        if (target is null) return null;

        var relationship = await ResolveRelationshipAsync(targetId, viewerId, ct);
        return Project(target, relationship);
    }

    /// <summary>
    /// Resolves the viewer → target relationship in the locked order:
    /// Self → Friend → CommunityMember → Public → Anonymous. Performs at
    /// most two data-store round trips for non-trivial cases (friendship
    /// lookup + shared-community intersection) and returns immediately
    /// on the first match.
    /// </summary>
    private async Task<ViewerRelationship> ResolveRelationshipAsync(
        Guid targetId, Guid? viewerId, CancellationToken ct)
    {
        if (viewerId is null) return ViewerRelationship.Anonymous;
        var vid = viewerId.Value;

        if (vid == targetId) return ViewerRelationship.Self;

        // A block undoes anything the two have in common, whoever made it.
        if (await db.PlayerBlocks.Find(b =>
                (b.BlockerPlayerId == vid && b.BlockedPlayerId == targetId)
                || (b.BlockerPlayerId == targetId && b.BlockedPlayerId == vid)).AnyAsync(ct))
            return ViewerRelationship.Public;

        var friendship = await friendshipRepository.GetByPairAsync(vid, targetId, ct);
        if (friendship is not null) return ViewerRelationship.Friend;

        if (await SharesCommunityAsync(vid, targetId, ct))
            return ViewerRelationship.CommunityMember;

        return ViewerRelationship.Public;
    }

    /// <summary>
    /// Returns true when the viewer and target are co-members of at
    /// least one private community. A public one does not count: any stranger
    /// can join it with one click. Uses two single-filter lookups against the
    /// <c>ux_community_members_player_community</c> index (one per
    /// player) and intersects in memory — the working set is tiny
    /// (≤ soft cap of 10 communities per player) so a single aggregate
    /// pipeline would be more machinery than the call deserves.
    /// </summary>
    private async Task<bool> SharesCommunityAsync(
        Guid viewerId, Guid targetId, CancellationToken ct)
    {
        var viewerMemberships = await communityMemberRepository
            .ListCommunitiesForPlayerAsync(viewerId, ct);
        if (viewerMemberships.Count == 0) return false;

        var targetMemberships = await communityMemberRepository
            .ListCommunitiesForPlayerAsync(targetId, ct);
        if (targetMemberships.Count == 0) return false;

        foreach (var communityId in viewerMemberships.Select(m => m.CommunityId)
                     .Intersect(targetMemberships.Select(m => m.CommunityId)))
            if (await communityRepository.GetByIdAsync(communityId, ct) is { Visibility: CommunityVisibility.Private })
                return true;
        return false;
    }

    /// <summary>
    /// Applies the audience matrix to a target player and produces the
    /// viewer-scoped projection. The comparison uses
    /// <c>(int)relationship &lt;= (int)audience</c>, which matches the
    /// enum ordering (most-private-first) and the semantic "my floor
    /// is at or below the field's audience tier".
    /// </summary>
    private static ViewerScopedPlayerProfile Project(
        Player target, ViewerRelationship relationship)
    {
        bool Visible(Audience audience) => CanSee(relationship, audience);

        var vis = target.Visibility;
        bool realNameVisible = Visible(vis.RealNameAudience);

        return new ViewerScopedPlayerProfile
        {
            PlayerId = target.PlayerId,
            DisplayName = target.DisplayName,
            CreatedAt = target.CreatedAt,
            IsOwnProfile = relationship == ViewerRelationship.Self,
            Relationship = relationship,
            IsRetired = target.RetiredAt is not null,
            EmailAddress = Visible(vis.EmailAudience) ? NullIfBlank(target.EmailAddress) : null,
            PhoneNumber = Visible(vis.PhoneAudience) ? NullIfBlank(target.PhoneNumber) : null,
            FirstName = realNameVisible ? NullIfBlank(target.FirstName) : null,
            MiddleName = realNameVisible ? NullIfBlank(target.MiddleName) : null,
            LastName = realNameVisible ? NullIfBlank(target.LastName) : null,
            Avatar = Visible(vis.AvatarAudience) ? target.Avatar : null,
        };
    }

    /// <summary>
    /// Audience gate. Anonymous viewers only ever see Public fields.
    /// Authenticated viewers use the integer comparison described in
    /// <see cref="ViewerRelationship"/>.
    /// </summary>
    private static bool CanSee(ViewerRelationship relationship, Audience audience)
    {
        if (relationship == ViewerRelationship.Anonymous)
            return audience == Audience.Public;

        return (int)relationship <= (int)audience;
    }

    private static string? NullIfBlank(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s;

    // ── Account deletion (Sprint 7 S7.3) ───────────────────────────

    private static readonly TimeSpan DeletionCooldown = TimeSpan.FromDays(7);

    public async Task<ServiceResult> InitiateDeleteAsync(
        Guid playerId, CancellationToken ct = default)
    {
        var player = await playerRepository.GetByIdAsync(playerId, ct);
        if (player is null) return ServiceResult.Fail("PlayerNotFound", "Player not found.");

        if (player.RetiredAt is not null)
            return ServiceResult.Fail("AlreadyRetired", "This account is already deleted.");

        if (player.DeletionScheduledAt is not null)
            return ServiceResult.Fail("DeletionAlreadyScheduled", "Deletion is already scheduled.");

        // Block if player owns communities.
        var owned = await ListOwnedCommunitiesBlockingDeletionAsync(playerId, ct);
        if (owned.Count > 0)
            return ServiceResult.Fail("OwnerMustTransferFirst",
                $"Transfer ownership of {owned.Count} community(ies) before deleting your account.");

        player.DeletionScheduledAt = DateTime.UtcNow + DeletionCooldown;
        await playerRepository.UpdateAsync(player, ct);

        logger.LogInformation(
            "Deletion scheduled for player {PlayerId} at {ScheduledAt}",
            playerId, player.DeletionScheduledAt);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CancelDeleteAsync(
        Guid playerId, CancellationToken ct = default)
    {
        var player = await playerRepository.GetByIdAsync(playerId, ct);
        if (player is null) return ServiceResult.Fail("PlayerNotFound", "Player not found.");

        if (player.DeletionScheduledAt is null)
            return ServiceResult.Fail("NoDeletionScheduled", "No deletion is scheduled.");

        player.DeletionScheduledAt = null;
        await playerRepository.UpdateAsync(player, ct);

        logger.LogInformation("Deletion cancelled for player {PlayerId}", playerId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ExecuteDeleteAsync(
        Guid playerId, CancellationToken ct = default)
    {
        var player = await playerRepository.GetByIdAsync(playerId, ct);
        if (player is null) return ServiceResult.Fail("PlayerNotFound", "Player not found.");

        if (player.RetiredAt is not null)
            return ServiceResult.Ok(); // Already retired — idempotent.

        // Everything they played stays, and so does the display name, retired:
        // it is how past sets with other players still show who was there
        // (owner, 2026-12-17).
        //
        // What ties them to other players goes first and the account last. Until
        // the account is marked deleted it is still due, so one interrupted
        // halfway is finished the next time.
        var friendships = await friendshipRepository.ListForPlayerAsync(playerId, ct);
        foreach (var f in friendships)
            await friendshipRepository.DeleteAsync(f.PlayerAId, f.PlayerBId, ct);

        var memberships = await communityMemberRepository.ListCommunitiesForPlayerAsync(playerId, ct);
        foreach (var m in memberships)
            await communityMemberRepository.RemoveAsync(m.CommunityId, playerId, ct);

        // Blocks, requests and invitations in either direction.
        var blocks = await db.PlayerBlocks.DeleteManyAsync(
            b => b.BlockerPlayerId == playerId || b.BlockedPlayerId == playerId, ct);
        await db.FriendRequests.DeleteManyAsync(r => r.FromPlayerId == playerId || r.ToPlayerId == playerId, ct);
        await db.CommunityInvitations.DeleteManyAsync(
            i => i.InvitedPlayerId == playerId || i.InvitedByPlayerId == playerId, ct);
        await db.CommunityJoinRequests.DeleteManyAsync(r => r.PlayerId == playerId, ct);
        await db.OwnershipTransfers.DeleteManyAsync(
            t => t.FromPlayerId == playerId || t.ToPlayerId == playerId, ct);
        await db.Notifications.DeleteManyAsync(n => n.PlayerId == playerId, ct);

        // A private venue can be somebody's home. Its name stays, because other
        // players' games can have been played there.
        await db.Venues.UpdateManyAsync(
            v => v.Private && v.CreatedByPlayerId == playerId,
            Builders<Venue>.Update.Set(v => v.Address, "").Set(v => v.PhoneNumber, ""),
            cancellationToken: ct);

        // What they wrote on community boards.
        await communityMessageRepository.DeleteByAuthorAsync(playerId, ct);

        // What they said on The Rail, and their requests to join one.
        await db.RailMessages.DeleteManyAsync(m => m.AuthorId == playerId, ct);
        await db.RailPasses.DeleteManyAsync(p => p.RequesterId == playerId, ct);

        if (player.Avatar is not null)
        {
            await avatarStore.DeleteAsync(player.Avatar.StorageKey, ct);
            player.Avatar = null;
        }

        player.EmailAddress = "";
        player.PhoneNumber = null;
        player.FirstName = null;
        player.MiddleName = null;
        player.LastName = null;
        player.PasswordHash = "";
        player.EmailVerified = false;
        player.EmailVerificationToken = null;
        player.EmailVerificationTokenExpiresAt = null;
        player.PasswordResetToken = null;
        player.PasswordResetTokenExpiresAt = null;
        player.OverlayToken = null;
        player.PendingEmailAddress = null;
        player.PendingEmailToken = null;
        player.PendingEmailTokenExpiresAt = null;
        player.FailedLoginAttempts = 0;
        player.LockedOutUntil = null;
        player.LastLoginAt = null;
        player.MigrationBannerDismissed = true;
        player.Visibility = new ProfileVisibility(); // All Private defaults.
        player.DeletionScheduledAt = null;
        player.RetiredAt = DateTime.UtcNow;
        await playerRepository.UpdateAsync(player, ct);

        logger.LogInformation(
            "Account deleted for player {PlayerId}. {Friendships} friendships, {Memberships} memberships, {Blocks} blocks removed.",
            playerId, friendships.Count, memberships.Count, blocks.DeletedCount);

        return ServiceResult.Ok();
    }

    public async Task<int> DeleteDueAccountsAsync(CancellationToken ct = default)
    {
        var deleted = 0;
        foreach (var playerId in await playerRepository.ListDueForDeletionAsync(DateTime.UtcNow, ct))
        {
            try
            {
                // Read again: they may have changed their mind since the list was made.
                var player = await playerRepository.GetByIdAsync(playerId, ct);
                if (player is null || !(player.DeletionScheduledAt <= DateTime.UtcNow)) continue;

                // They owned nothing when they asked, but may have since. Without
                // an owner nobody could run the community again.
                if ((await ListOwnedCommunitiesBlockingDeletionAsync(playerId, ct)).Count > 0)
                {
                    player.DeletionScheduledAt = DateTime.UtcNow.AddDays(1);
                    await playerRepository.UpdateAsync(player, ct);
                    await notifications.NotifyUnlessWaitingAsync(
                        [playerId], "DeletionPutOff",
                        "Your account was not deleted, because you own a community. Hand it over first.",
                        "/settings/delete/scheduled", ct);
                    logger.LogInformation("Deletion put off for player {PlayerId}, who owns a community", playerId);
                    continue;
                }

                if ((await ExecuteDeleteAsync(playerId, ct)).Success) deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The others still get what they asked for, and this one is tried again.
                logger.LogError(ex, "Could not delete the account of player {PlayerId}", playerId);
            }
        }
        return deleted;
    }

    public async Task<IReadOnlyList<Community>> ListOwnedCommunitiesBlockingDeletionAsync(
        Guid playerId, CancellationToken ct = default)
    {
        var owned = await communityRepository.ListByOwnerPlayerAsync(playerId, ct);
        return owned;
    }
}
