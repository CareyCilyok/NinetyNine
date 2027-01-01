using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository;

/// <summary>
/// The application's MongoDB index set, created once at startup.
/// </summary>
/// <remarks>
/// Kept out of <see cref="NinetyNineDbContext"/> so the scoped context's
/// constructor stays free of I/O (DEF-020). The Web host calls this through
/// <see cref="DependencyInjection.EnsureNinetyNineIndexesAsync"/> before it
/// seeds or serves; integration-test fixtures call it per fresh database.
/// </remarks>
public static class NinetyNineIndexes
{
    /// <summary>
    /// Creates all required indexes idempotently. MongoDB ignores duplicate
    /// index-creation requests for identical definitions, so this is safe to
    /// run on every startup.
    /// </summary>
    /// <exception cref="MongoException">
    /// The server is unreachable or rejects an index (for example, existing
    /// documents violate a new unique index). Callers at startup should let
    /// this propagate so the host fails fast.
    /// </exception>
    public static async Task EnsureAsync(INinetyNineDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        await EnsurePlayerIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureVenueIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureGameIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureRackIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsurePlaySessionIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureDrillSessionIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureCommunityMessageIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureRailIndexes(context, cancellationToken).ConfigureAwait(false);

        // Friends + Communities — plan Sprint 0 S0.3 (15 indexes) + Sprint 2 S2.1 (5 more)
        await EnsureFriendshipIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureFriendRequestIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureCommunityIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureCommunityMemberIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureCommunityInvitationIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureCommunityJoinRequestIndexes(context, cancellationToken).ConfigureAwait(false);

        // Sprint 9 S9.1
        await EnsurePollIndexes(context, cancellationToken).ConfigureAwait(false);
        await EnsureVoteIndexes(context, cancellationToken).ConfigureAwait(false);

        // Sprint 10 S10.1
        await EnsureMatchIndexes(context, cancellationToken).ConfigureAwait(false);

        // Feedback mechanism, phase 1.
        await EnsureFeedbackIndexes(context, cancellationToken).ConfigureAwait(false);

        await EnsureNotificationIndexes(context, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A player's own, newest first. Counted on every page load, so it must not scan everybody's.</summary>
    private static Task EnsureNotificationIndexes(INinetyNineDbContext context, CancellationToken cancellationToken) =>
        context.Notifications.Indexes.CreateOneAsync(
            new CreateIndexModel<Notification>(
                Builders<Notification>.IndexKeys.Ascending(n => n.PlayerId).Descending(n => n.CreatedAt),
                new CreateIndexOptions { Name = "idx_notifications_player_created" }),
            cancellationToken: cancellationToken);

    private static async Task EnsureFeedbackIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        await context.FeedbackItems.Indexes.CreateManyAsync(new CreateIndexModel<FeedbackItem>[]
        {
            // The permanent number: the lookup key, and the backstop against a
            // counter that fell behind (a restore from backup).
            new(Builders<FeedbackItem>.IndexKeys.Ascending(f => f.Number),
                new CreateIndexOptions { Name = "idx_feedback_items_number", Unique = true }),

            // "My feedback".
            new(Builders<FeedbackItem>.IndexKeys
                    .Ascending(f => f.SubmitterId)
                    .Descending(f => f.CreatedAt),
                new CreateIndexOptions { Name = "idx_feedback_items_submitter_createdAt" }),

            // The triage queue.
            new(Builders<FeedbackItem>.IndexKeys
                    .Ascending(f => f.Status)
                    .Ascending(f => f.CreatedAt),
                new CreateIndexOptions { Name = "idx_feedback_items_status_createdAt" }),
        }, cancellationToken).ConfigureAwait(false);

        // Snapshots delete themselves. MongoDB rejects a createIndexes whose
        // options differ from an existing index of the same name, and startup
        // fails fast on that, so the retention is a constant
        // (FeedbackDiagnostic.RetentionDays). To change it, drop this index first.
        await context.FeedbackDiagnostics.Indexes.CreateOneAsync(
            new CreateIndexModel<FeedbackDiagnostic>(
                Builders<FeedbackDiagnostic>.IndexKeys.Ascending(d => d.CapturedAt),
                new CreateIndexOptions
                {
                    Name = "idx_feedback_diagnostics_ttl",
                    ExpireAfter = TimeSpan.FromDays(FeedbackDiagnostic.RetentionDays),
                }),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        await context.FeedbackNotes.Indexes.CreateOneAsync(
            new CreateIndexModel<FeedbackNote>(
                Builders<FeedbackNote>.IndexKeys
                    .Ascending(n => n.FeedbackId)
                    .Ascending(n => n.CreatedAt),
                new CreateIndexOptions { Name = "idx_feedback_notes_feedbackId_createdAt" }),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static Task EnsurePlayerIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var players = context.Players;
        var indexModels = new List<CreateIndexModel<Player>>
        {
            // Unique index on displayName (case-sensitive)
            new(Builders<Player>.IndexKeys.Ascending(p => p.DisplayName),
                new CreateIndexOptions { Unique = true, Name = "idx_players_displayName_unique" }),

            // The score footer's address. Only players who have one: the field is null for everybody else.
            new(Builders<Player>.IndexKeys.Ascending(p => p.OverlayToken),
                new CreateIndexOptions<Player>
                {
                    Unique = true,
                    Name = "idx_players_overlayToken_unique",
                    PartialFilterExpression = Builders<Player>.Filter.Type(p => p.OverlayToken, MongoDB.Bson.BsonType.String),
                }),

            // Unique compound index on linkedIdentities array fields
            new(Builders<Player>.IndexKeys
                    .Ascending("linkedIdentities.provider")
                    .Ascending("linkedIdentities.providerUserId"),
                new CreateIndexOptions
                {
                    Unique = true,
                    Sparse = true,
                    Name = "idx_players_linkedIdentities_unique"
                })
        };

        return players.Indexes.CreateManyAsync(indexModels, cancellationToken);
    }

    private static Task EnsureVenueIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var venues = context.Venues;
        var indexes = new List<CreateIndexModel<Venue>>
        {
            new(Builders<Venue>.IndexKeys.Ascending(v => v.Name),
                new CreateIndexOptions { Name = "idx_venues_name" }),

            // Plan index #15 — "venues in community" lookup. Sparse because
            // most venues are unaffiliated.
            new(Builders<Venue>.IndexKeys.Ascending(v => v.CommunityId),
                new CreateIndexOptions { Name = "idx_venues_communityId", Sparse = true }),
        };

        return venues.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    // ── Friends + Communities indexes (plan S0.3 — 15 indexes total) ────
    // Index numbering below matches the table in
    // docs/plans/friends-communities-v1.md Sprint 0 S0.3.

    private static Task EnsureFriendshipIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var friendships = context.Friendships;
        var indexes = new List<CreateIndexModel<Friendship>>
        {
            // 1. Edge existence check — unique on the canonical pair key.
            new(Builders<Friendship>.IndexKeys.Ascending(f => f.PlayerIdsKey),
                new CreateIndexOptions { Name = "ux_friendships_playerIdsKey", Unique = true }),

            // 2. All friendships where player is the "A" side.
            new(Builders<Friendship>.IndexKeys.Ascending(f => f.PlayerAId),
                new CreateIndexOptions { Name = "idx_friendships_playerA" }),

            // 3. All friendships where player is the "B" side.
            new(Builders<Friendship>.IndexKeys.Ascending(f => f.PlayerBId),
                new CreateIndexOptions { Name = "idx_friendships_playerB" }),
        };
        return friendships.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    private static Task EnsureFriendRequestIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var requests = context.FriendRequests;
        var indexes = new List<CreateIndexModel<FriendRequest>>
        {
            // 4. Inbox filtered by status (typical query: to + Pending).
            new(Builders<FriendRequest>.IndexKeys
                    .Ascending(r => r.ToPlayerId)
                    .Ascending(r => r.Status),
                new CreateIndexOptions { Name = "idx_friend_requests_to_status" }),

            // 5. Outbox filtered by status.
            new(Builders<FriendRequest>.IndexKeys
                    .Ascending(r => r.FromPlayerId)
                    .Ascending(r => r.Status),
                new CreateIndexOptions { Name = "idx_friend_requests_from_status" }),

            // 6. Prevent duplicate Pending request between the same pair.
            // Partial filter on Status = Pending so terminal states can
            // coexist with a new Pending request after a cooldown expires.
            // PartialFilterExpression lives on CreateIndexOptions<T>, not
            // the non-generic base.
            new(Builders<FriendRequest>.IndexKeys
                    .Ascending(r => r.FromPlayerId)
                    .Ascending(r => r.ToPlayerId),
                new CreateIndexOptions<FriendRequest>
                {
                    Name = "ux_friend_requests_pending_pair",
                    Unique = true,
                    PartialFilterExpression = Builders<FriendRequest>.Filter.Eq(
                        r => r.Status, FriendRequestStatus.Pending),
                }),
        };
        return requests.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    private static Task EnsureCommunityIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var communities = context.Communities;

        // 7. Case-insensitive uniqueness on Name via collation strength 2.
        var nameIndex = new CreateIndexModel<Community>(
            Builders<Community>.IndexKeys.Ascending(c => c.Name),
            new CreateIndexOptions
            {
                Name = "ux_communities_name_ci",
                Unique = true,
                Collation = new Collation("en", strength: CollationStrength.Secondary),
            });

        // 8. Slug used for URL lookup — unique and case-sensitive.
        var slugIndex = new CreateIndexModel<Community>(
            Builders<Community>.IndexKeys.Ascending(c => c.Slug),
            new CreateIndexOptions { Name = "ux_communities_slug", Unique = true });

        // 9. Browse public communities.
        var visibilityIndex = new CreateIndexModel<Community>(
            Builders<Community>.IndexKeys.Ascending(c => c.Visibility),
            new CreateIndexOptions { Name = "idx_communities_visibility" });

        // 10. "Communities I own". Kept sparse for compatibility with
        // pre-principle-update dev DBs where the index was originally
        // created sparse. Functionally identical now that OwnerPlayerId
        // is non-nullable — sparse on an always-non-null field indexes
        // every document. Removing `Sparse = true` would trigger
        // MongoDB's "same name, different options" guard.
        var ownerPlayerIndex = new CreateIndexModel<Community>(
            Builders<Community>.IndexKeys.Ascending(c => c.OwnerPlayerId),
            new CreateIndexOptions { Name = "idx_communities_ownerPlayerId", Sparse = true });

        // ── idx_communities_ownerVenueId is intentionally absent.
        // Venues cannot own communities; see the plan's 2026-04-11 fork
        // B reversal. Legacy indexes on existing dev databases are
        // harmless (empty) and can be dropped manually if desired.

        return communities.Indexes.CreateManyAsync(new[]
        {
            nameIndex,
            slugIndex,
            visibilityIndex,
            ownerPlayerIndex,
        }, cancellationToken);
    }

    private static Task EnsureCommunityMemberIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var members = context.CommunityMembers;
        var indexes = new List<CreateIndexModel<CommunityMembership>>
        {
            // 12. Members ordered by join time (for community detail page).
            new(Builders<CommunityMembership>.IndexKeys
                    .Ascending(m => m.CommunityId)
                    .Ascending(m => m.JoinedAt),
                new CreateIndexOptions { Name = "idx_community_members_community_joinedAt" }),

            // 13. "My communities" lookup and dedupe of (player, community).
            new(Builders<CommunityMembership>.IndexKeys
                    .Ascending(m => m.PlayerId)
                    .Ascending(m => m.CommunityId),
                new CreateIndexOptions { Name = "ux_community_members_player_community", Unique = true }),

            // 14. List owners / admins of a community.
            new(Builders<CommunityMembership>.IndexKeys
                    .Ascending(m => m.CommunityId)
                    .Ascending(m => m.Role),
                new CreateIndexOptions { Name = "idx_community_members_community_role" }),
        };
        return members.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    // ── Sprint 2 S2.1 indexes (invitations + join requests) ──────────

    private static Task EnsureCommunityInvitationIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var invitations = context.CommunityInvitations;
        var indexes = new List<CreateIndexModel<CommunityInvitation>>
        {
            // 16. Inbox: "invitations for me" filtered by status.
            new(Builders<CommunityInvitation>.IndexKeys
                    .Ascending(i => i.InvitedPlayerId)
                    .Ascending(i => i.Status),
                new CreateIndexOptions { Name = "idx_community_invitations_invitee_status" }),

            // 17. Community settings: "pending invites for this community".
            new(Builders<CommunityInvitation>.IndexKeys
                    .Ascending(i => i.CommunityId)
                    .Ascending(i => i.Status),
                new CreateIndexOptions { Name = "idx_community_invitations_community_status" }),

            // 18. Partial unique: prevent duplicate Pending invite per
            // (community, invitee). Terminal states can coexist with a
            // new Pending row after cancellation / expiry.
            new(Builders<CommunityInvitation>.IndexKeys
                    .Ascending(i => i.CommunityId)
                    .Ascending(i => i.InvitedPlayerId),
                new CreateIndexOptions<CommunityInvitation>
                {
                    Name = "ux_community_invitations_pending_pair",
                    Unique = true,
                    PartialFilterExpression = Builders<CommunityInvitation>.Filter.Eq(
                        i => i.Status, CommunityInvitationStatus.Pending),
                }),
        };
        return invitations.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    private static Task EnsureCommunityJoinRequestIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var requests = context.CommunityJoinRequests;
        var indexes = new List<CreateIndexModel<CommunityJoinRequest>>
        {
            // 19. Community owner queue: "pending join requests at this community".
            new(Builders<CommunityJoinRequest>.IndexKeys
                    .Ascending(r => r.CommunityId)
                    .Ascending(r => r.Status),
                new CreateIndexOptions { Name = "idx_community_join_requests_community_status" }),

            // 20. Partial unique: prevent duplicate Pending join request
            // from the same (player, community) pair.
            new(Builders<CommunityJoinRequest>.IndexKeys
                    .Ascending(r => r.PlayerId)
                    .Ascending(r => r.CommunityId),
                new CreateIndexOptions<CommunityJoinRequest>
                {
                    Name = "ux_community_join_requests_pending_pair",
                    Unique = true,
                    PartialFilterExpression = Builders<CommunityJoinRequest>.Filter.Eq(
                        r => r.Status, CommunityJoinRequestStatus.Pending),
                }),
        };
        return requests.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    private static Task EnsureGameIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var games = context.Games;
        var indexModels = new List<CreateIndexModel<Game>>
        {
            new(Builders<Game>.IndexKeys.Ascending(g => g.PlayerId),
                new CreateIndexOptions { Name = "idx_games_playerId" }),

            new(Builders<Game>.IndexKeys.Descending(g => g.WhenPlayed),
                new CreateIndexOptions { Name = "idx_games_whenPlayed_desc" }),

            new(Builders<Game>.IndexKeys.Ascending(g => g.GameState),
                new CreateIndexOptions { Name = "idx_games_gameState" })
        };

        return games.Indexes.CreateManyAsync(indexModels, cancellationToken);
    }

    /// <summary>
    /// Indexes for the <c>racks</c> collection. Every read is by session, and
    /// scoring looks up the live rack once per recorded event.
    /// </summary>
    private static Task EnsureRackIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var indexModels = new List<CreateIndexModel<Rack>>
        {
            // Unique, so two open pages cannot both start the next rack.
            new(Builders<Rack>.IndexKeys
                    .Ascending(r => r.SessionId)
                    .Ascending(r => r.PartKey)
                    .Ascending(r => r.RackNumber),
                new CreateIndexOptions { Name = "ux_racks_session_part_number", Unique = true }),

            // The live rack: CompletedAt == null.
            new(Builders<Rack>.IndexKeys
                    .Ascending(r => r.SessionId)
                    .Ascending(r => r.CompletedAt),
                new CreateIndexOptions { Name = "idx_racks_sessionId_completedAt" }),
        };

        return context.Racks.Indexes.CreateManyAsync(indexModels, cancellationToken);
    }

    /// <summary>History and the resume list: one player's sessions, newest first.</summary>
    private static Task EnsurePlaySessionIndexes(INinetyNineDbContext context, CancellationToken cancellationToken) =>
        context.PlaySessions.Indexes.CreateManyAsync(
        [
            new(Builders<PlaySession>.IndexKeys
                    .Ascending("seats.players.playerId")
                    .Descending(s => s.StartedAt),
                new CreateIndexOptions { Name = "idx_play_sessions_player_startedAt" }),
            // Results on a community's page.
            new(Builders<PlaySession>.IndexKeys.Ascending(s => s.Status).Descending(s => s.CompletedAt),
                new CreateIndexOptions { Name = "idx_play_sessions_status_completedAt" }),
        ], cancellationToken);

    /// <summary>One player's drill sessions, newest first.</summary>
    private static Task EnsureDrillSessionIndexes(INinetyNineDbContext context, CancellationToken cancellationToken) =>
        context.DrillSessions.Indexes.CreateOneAsync(
            new CreateIndexModel<DrillSession>(
                Builders<DrillSession>.IndexKeys
                    .Ascending(s => s.PlayerId)
                    .Descending(s => s.StartedAt),
                new CreateIndexOptions { Name = "idx_drill_sessions_player_startedAt" }),
            cancellationToken: cancellationToken);

    /// <summary>A board newest first, and one author's recent messages for the hourly limit.</summary>
    private static Task EnsureCommunityMessageIndexes(INinetyNineDbContext context, CancellationToken cancellationToken) =>
        context.CommunityMessages.Indexes.CreateManyAsync(
        [
            new(Builders<CommunityMessage>.IndexKeys
                    .Ascending(m => m.CommunityId)
                    .Descending(m => m.PostedAt),
                new CreateIndexOptions { Name = "idx_community_messages_community_postedAt" }),
            new(Builders<CommunityMessage>.IndexKeys
                    .Ascending(m => m.AuthorId)
                    .Descending(m => m.PostedAt),
                new CreateIndexOptions { Name = "idx_community_messages_author_postedAt" }),
        ], cancellationToken);

    /// <summary>
    /// The Rail: a table's messages in order, one author's for the hourly limit, and both kinds deleted by their
    /// <c>ExpiresAt</c>. The TTL's options must never change: changing them makes startup fail (drop the index first).
    /// </summary>
    private static async Task EnsureRailIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        await context.RailMessages.Indexes.CreateManyAsync(
        [
            new(Builders<RailMessage>.IndexKeys.Ascending(m => m.TableId).Descending(m => m.PostedAt),
                new CreateIndexOptions { Name = "idx_rail_messages_table_postedAt" }),
            new(Builders<RailMessage>.IndexKeys.Ascending(m => m.AuthorId).Descending(m => m.PostedAt),
                new CreateIndexOptions { Name = "idx_rail_messages_author_postedAt" }),
            new(Builders<RailMessage>.IndexKeys.Ascending(m => m.ExpiresAt),
                new CreateIndexOptions { Name = "idx_rail_messages_ttl", ExpireAfter = TimeSpan.Zero }),
        ], cancellationToken).ConfigureAwait(false);
        await context.RailPasses.Indexes.CreateManyAsync(
        [
            new(Builders<RailPass>.IndexKeys.Ascending(p => p.TableId).Ascending(p => p.RequesterId),
                new CreateIndexOptions { Name = "idx_rail_passes_table_requester_unique", Unique = true }),
            new(Builders<RailPass>.IndexKeys.Ascending(p => p.PlayerIds).Ascending(p => p.Status),
                new CreateIndexOptions { Name = "idx_rail_passes_players_status" }),
            new(Builders<RailPass>.IndexKeys.Ascending(p => p.RequesterId).Descending(p => p.AskedAt),
                new CreateIndexOptions { Name = "idx_rail_passes_requester_askedAt" }),
            new(Builders<RailPass>.IndexKeys.Ascending(p => p.ExpiresAt),
                new CreateIndexOptions { Name = "idx_rail_passes_ttl", ExpireAfter = TimeSpan.Zero }),
        ], cancellationToken).ConfigureAwait(false);
    }

    // ── Sprint 9 S9.1 indexes ──────────────────────────────────────

    private static Task EnsurePollIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var polls = context.Polls;
        var indexes = new List<CreateIndexModel<Poll>>
        {
            new(Builders<Poll>.IndexKeys
                    .Ascending(p => p.CommunityId)
                    .Ascending(p => p.Status),
                new CreateIndexOptions { Name = "idx_polls_community_status" }),

            new(Builders<Poll>.IndexKeys
                    .Ascending(p => p.Status)
                    .Ascending(p => p.ExpiresAt),
                new CreateIndexOptions { Name = "idx_polls_status_expiresAt" }),
        };
        return polls.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    private static Task EnsureVoteIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var votes = context.Votes;
        var indexes = new List<CreateIndexModel<Vote>>
        {
            // One-vote-per-player enforced at the database level.
            new(Builders<Vote>.IndexKeys
                    .Ascending(v => v.PollId)
                    .Ascending(v => v.PlayerId),
                new CreateIndexOptions { Name = "ux_votes_poll_player", Unique = true }),
        };
        return votes.Indexes.CreateManyAsync(indexes, cancellationToken);
    }

    // ── Sprint 10 S10.1 indexes ─────────────────────────────────────

    private static Task EnsureMatchIndexes(INinetyNineDbContext context, CancellationToken cancellationToken)
    {
        var matches = context.Matches;
        var indexes = new List<CreateIndexModel<Match>>
        {
            // "My matches" lookup.
            new(Builders<Match>.IndexKeys.Ascending(m => m.PlayerIds),
                new CreateIndexOptions { Name = "idx_matches_playerIds" }),

            // Active matches listing.
            new(Builders<Match>.IndexKeys
                    .Ascending(m => m.Status)
                    .Descending(m => m.CreatedAt),
                new CreateIndexOptions { Name = "idx_matches_status_createdAt" }),

            // Results on a community's page.
            new(Builders<Match>.IndexKeys.Ascending(m => m.Status).Descending(m => m.CompletedAt),
                new CreateIndexOptions { Name = "idx_matches_status_completedAt" }),

            // "Which match is this game part of?" (GetByGameIdsAsync).
            new(Builders<Match>.IndexKeys.Ascending(m => m.GameIds),
                new CreateIndexOptions { Name = "idx_matches_gameIds" }),
        };
        return matches.Indexes.CreateManyAsync(indexes, cancellationToken);
    }
}
