using System.Text;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Storage;

namespace NinetyNine.Services.Maintenance;

/// <summary>What to prune. Built by the host from the command line.</summary>
/// <param name="RemoveMock">Remove every account from the Development mock roster.</param>
/// <param name="RemoveAccounts">Display names of further accounts to remove.</param>
/// <param name="Successor">
/// Display name of the account that takes over from <paramref name="InheritFrom"/>:
/// its communities, memberships, friendships and venues. Must be kept.
/// </param>
/// <param name="InheritFrom">A removed account whose role passes to <paramref name="Successor"/>.</param>
/// <param name="ClearGamesOf">Kept accounts whose games (and matches) are deleted, leaving the account.</param>
/// <param name="OwnVenues">Venue names to hand to <paramref name="Successor"/> whoever owns them now.</param>
public sealed record PruneRequest(
    bool RemoveMock,
    IReadOnlyList<string> RemoveAccounts,
    string? Successor,
    string? InheritFrom,
    IReadOnlyList<string> ClearGamesOf,
    IReadOnlyList<string> OwnVenues);

/// <summary>
/// Everything a prune would do, worked out before anything is touched. The
/// dry run prints this; applying it uses exactly these ids.
/// </summary>
public sealed class PrunePlan
{
    public List<string> Problems { get; } = [];

    public List<Player> PlayersToRemove { get; } = [];
    public Player? Successor { get; set; }
    public Player? InheritFrom { get; set; }

    public List<Game> GamesToRemove { get; } = [];
    public List<Match> MatchesToRemove { get; } = [];

    /// <summary>Sessions of the other games in which a removed account has a seat.</summary>
    public List<Guid> SessionsToRemove { get; } = [];

    public List<Friendship> FriendshipsToRemove { get; } = [];
    public List<(Friendship Old, Guid Friend)> FriendshipsToInherit { get; } = [];

    public List<Community> CommunitiesToRemove { get; } = [];
    public List<Community> CommunitiesToInherit { get; } = [];
    public List<CommunityMembership> MembershipsToRemove { get; } = [];
    public List<CommunityMembership> MembershipsToInherit { get; } = [];

    public List<Venue> VenuesToReassign { get; } = [];
    public List<Venue> VenuesToDisown { get; } = [];

    public long FriendRequestsToRemove { get; set; }
    public long InvitationsToRemove { get; set; }
    public long JoinRequestsToRemove { get; set; }
    public long TransfersToRemove { get; set; }
    public long NotificationsToRemove { get; set; }
    public long BlocksToRemove { get; set; }
    public long PollsToRemove { get; set; }
    public long VotesToRemove { get; set; }
    public int AvatarsToRemove { get; set; }

    /// <summary>Feedback items submitted by removed accounts; their notes go with them.</summary>
    public long FeedbackToRemove { get; set; }

    /// <summary>Accounts left afterwards, for the "what remains" section.</summary>
    public List<(string Name, AccountKind Kind, int GamesKept)> Remaining { get; } = [];

    internal Dictionary<Guid, string> NameById { get; } = [];
    internal HashSet<Guid> RemovedIds { get; } = [];
    internal HashSet<Guid> GameIds { get; } = [];
    internal HashSet<Guid> CommunityIds { get; } = [];
    internal HashSet<Guid> PollIds { get; } = [];

    public bool IsValid => Problems.Count == 0;
}

/// <summary>
/// Removes accounts and everything hanging off them — the one-time cleanup
/// that turns a database seeded with the Development mock dataset into one
/// holding only real people. <see cref="PlanAsync"/> reads; only
/// <see cref="ApplyAsync"/> writes, and it does exactly what the plan lists.
/// </summary>
public sealed class SitePruneService(INinetyNineDbContext db, IAvatarStore avatars, IFeedbackFileStore feedbackFiles)
{
    public async Task<PrunePlan> PlanAsync(PruneRequest request, CancellationToken ct = default)
    {
        var plan = new PrunePlan();

        var players = await db.Players.Find(FilterDefinition<Player>.Empty).ToListAsync(ct);
        foreach (var p in players) plan.NameById[p.PlayerId] = p.DisplayName;
        var byName = players.GroupBy(p => p.DisplayName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        Player? Find(string? name, string what)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            if (byName.TryGetValue(name, out var p)) return p;
            plan.Problems.Add($"{what} '{name}' does not exist (display names are case-sensitive).");
            return null;
        }

        // ── Who goes ────────────────────────────────────────────────────────
        if (request.RemoveMock)
        {
            plan.PlayersToRemove.AddRange(
                players.Where(p => SiteMaintenanceService.Classify(p.DisplayName) == AccountKind.Mock));
        }
        foreach (var name in request.RemoveAccounts)
        {
            if (Find(name, "Account to remove") is { } p && !plan.PlayersToRemove.Contains(p))
                plan.PlayersToRemove.Add(p);
        }
        foreach (var p in plan.PlayersToRemove) plan.RemovedIds.Add(p.PlayerId);
        var removed = plan.RemovedIds;

        plan.Successor = Find(request.Successor, "Successor");
        plan.InheritFrom = Find(request.InheritFrom, "Inherit-from account");

        if (plan.Successor is not null && removed.Contains(plan.Successor.PlayerId))
            plan.Problems.Add($"The successor '{plan.Successor.DisplayName}' is itself being removed.");
        if (plan.InheritFrom is not null && !removed.Contains(plan.InheritFrom.PlayerId))
            plan.Problems.Add($"'{plan.InheritFrom.DisplayName}' is not being removed, so there is nothing to inherit from it.");
        if (plan.InheritFrom is not null && plan.Successor is null)
            plan.Problems.Add("An inherit-from account needs a successor.");
        if (request.OwnVenues.Count > 0 && plan.Successor is null)
            plan.Problems.Add("Handing over venues needs a successor.");

        var clearGames = new HashSet<Guid>();
        foreach (var name in request.ClearGamesOf)
        {
            if (Find(name, "Clear-games account") is { } p)
            {
                if (removed.Contains(p.PlayerId))
                    plan.Problems.Add($"'{name}' is being removed, so its games go anyway; drop it from the clear-games list.");
                clearGames.Add(p.PlayerId);
            }
        }

        var successorId = plan.Successor?.PlayerId;
        var inheritId = plan.InheritFrom?.PlayerId;

        // ── Games and matches ───────────────────────────────────────────────
        var games = await db.Games.Find(FilterDefinition<Game>.Empty).ToListAsync(ct);
        var matches = await db.Matches.Find(FilterDefinition<Match>.Empty).ToListAsync(ct);

        // A match cannot survive losing a player: it goes whole, with every
        // card in it, including a kept player's.
        plan.MatchesToRemove.AddRange(
            matches.Where(m => m.PlayerIds.Any(id => removed.Contains(id) || clearGames.Contains(id))));
        foreach (var id in plan.MatchesToRemove.SelectMany(m => m.GameIds)) plan.GameIds.Add(id);

        var sessions = await db.PlaySessions.Find(FilterDefinition<PlaySession>.Empty).ToListAsync(ct);
        plan.SessionsToRemove.AddRange(
            sessions.Where(s => s.PlayerIds.Any(plan.RemovedIds.Contains)).Select(s => s.SessionId));
        foreach (var g in games.Where(g => removed.Contains(g.PlayerId) || clearGames.Contains(g.PlayerId)))
            plan.GameIds.Add(g.GameId);
        plan.GamesToRemove.AddRange(games.Where(g => plan.GameIds.Contains(g.GameId)));

        // ── Friendships ─────────────────────────────────────────────────────
        var friendships = await db.Friendships.Find(FilterDefinition<Friendship>.Empty).ToListAsync(ct);
        var successorFriends = successorId is null
            ? []
            : friendships
                .Where(f => f.PlayerAId == successorId || f.PlayerBId == successorId)
                .Select(f => f.PlayerAId == successorId ? f.PlayerBId : f.PlayerAId)
                .ToHashSet();

        foreach (var f in friendships.Where(f => removed.Contains(f.PlayerAId) || removed.Contains(f.PlayerBId)))
        {
            plan.FriendshipsToRemove.Add(f);

            // The inherit-from account's friendships with people who stay pass
            // to the successor (unless they are already friends, or it is the
            // successor itself).
            if (inheritId is null || successorId is null) continue;
            if (f.PlayerAId != inheritId && f.PlayerBId != inheritId) continue;

            var friend = f.PlayerAId == inheritId ? f.PlayerBId : f.PlayerAId;
            if (removed.Contains(friend) || friend == successorId || !successorFriends.Add(friend)) continue;
            plan.FriendshipsToInherit.Add((f, friend));
        }

        // ── Communities ─────────────────────────────────────────────────────
        var communities = await db.Communities.Find(FilterDefinition<Community>.Empty).ToListAsync(ct);
        foreach (var c in communities.Where(c => removed.Contains(c.OwnerPlayerId)))
        {
            if (inheritId is not null && c.OwnerPlayerId == inheritId) plan.CommunitiesToInherit.Add(c);
            else plan.CommunitiesToRemove.Add(c);
        }
        foreach (var c in plan.CommunitiesToRemove) plan.CommunityIds.Add(c.CommunityId);

        var orphaned = communities
            .Where(c => c.ParentCommunityId is { } parent && plan.CommunityIds.Contains(parent)
                        && !plan.CommunityIds.Contains(c.CommunityId))
            .ToList();
        foreach (var c in orphaned)
            plan.Problems.Add($"Community '{c.Name}' would be left under the removed community it belongs to.");

        var members = await db.CommunityMembers.Find(FilterDefinition<CommunityMembership>.Empty).ToListAsync(ct);
        var successorCommunities = successorId is null
            ? []
            : members.Where(m => m.PlayerId == successorId).Select(m => m.CommunityId).ToHashSet();

        foreach (var m in members.Where(m => removed.Contains(m.PlayerId) || plan.CommunityIds.Contains(m.CommunityId)))
        {
            plan.MembershipsToRemove.Add(m);

            if (inheritId is null || m.PlayerId != inheritId) continue;
            if (plan.CommunityIds.Contains(m.CommunityId) || !successorCommunities.Add(m.CommunityId)) continue;
            plan.MembershipsToInherit.Add(m);
        }

        // ── Venues ──────────────────────────────────────────────────────────
        var venues = await db.Venues.Find(FilterDefinition<Venue>.Empty).ToListAsync(ct);
        foreach (var name in request.OwnVenues)
        {
            var venue = venues.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
            if (venue is null) plan.Problems.Add($"Venue '{name}' does not exist.");
            else if (venue.CreatedByPlayerId != successorId) plan.VenuesToReassign.Add(venue);
        }
        foreach (var v in venues.Where(v => v.CreatedByPlayerId is { } owner && removed.Contains(owner)))
        {
            if (plan.VenuesToReassign.Contains(v)) continue;
            if (inheritId is not null && v.CreatedByPlayerId == inheritId) plan.VenuesToReassign.Add(v);
            else plan.VenuesToDisown.Add(v);
        }

        // ── Everything else that names a removed player ─────────────────────
        var ids = removed.ToList();
        var communityIds = plan.CommunityIds.ToList();

        plan.FriendRequestsToRemove = await db.FriendRequests.CountDocumentsAsync(
            r => ids.Contains(r.FromPlayerId) || ids.Contains(r.ToPlayerId), cancellationToken: ct);
        plan.InvitationsToRemove = await db.CommunityInvitations.CountDocumentsAsync(
            i => ids.Contains(i.InvitedPlayerId) || ids.Contains(i.InvitedByPlayerId) || communityIds.Contains(i.CommunityId),
            cancellationToken: ct);
        plan.JoinRequestsToRemove = await db.CommunityJoinRequests.CountDocumentsAsync(
            r => ids.Contains(r.PlayerId) || communityIds.Contains(r.CommunityId), cancellationToken: ct);
        plan.TransfersToRemove = await db.OwnershipTransfers.CountDocumentsAsync(
            t => ids.Contains(t.FromPlayerId) || ids.Contains(t.ToPlayerId) || communityIds.Contains(t.CommunityId),
            cancellationToken: ct);
        plan.NotificationsToRemove = await db.Notifications.CountDocumentsAsync(
            n => ids.Contains(n.PlayerId), cancellationToken: ct);
        plan.BlocksToRemove = await db.PlayerBlocks.CountDocumentsAsync(
            b => ids.Contains(b.BlockerPlayerId) || ids.Contains(b.BlockedPlayerId), cancellationToken: ct);

        var polls = await db.Polls
            .Find(p => ids.Contains(p.CreatedByPlayerId) || (p.CommunityId != null && communityIds.Contains(p.CommunityId.Value)))
            .ToListAsync(ct);
        foreach (var p in polls) plan.PollIds.Add(p.PollId);
        plan.PollsToRemove = polls.Count;
        var pollIds = plan.PollIds.ToList();
        plan.VotesToRemove = await db.Votes.CountDocumentsAsync(
            v => ids.Contains(v.PlayerId) || pollIds.Contains(v.PollId), cancellationToken: ct);

        plan.AvatarsToRemove = plan.PlayersToRemove.Count(p => p.Avatar is not null);

        // Feedback from removed accounts goes with them. Feedback from players
        // who stay is never touched.
        plan.FeedbackToRemove = await db.FeedbackItems.CountDocumentsAsync(
            f => ids.Contains(f.SubmitterId), cancellationToken: ct);

        // ── What is left ────────────────────────────────────────────────────
        foreach (var p in players.Where(p => !removed.Contains(p.PlayerId))
                     .OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            plan.Remaining.Add((
                p.DisplayName,
                SiteMaintenanceService.Classify(p.DisplayName),
                games.Count(g => g.PlayerId == p.PlayerId && !plan.GameIds.Contains(g.GameId))));
        }

        return plan;
    }

    /// <summary>Carries out a valid plan. Ordered so an interruption leaves no dangling references to a deleted player.</summary>
    public async Task ApplyAsync(PrunePlan plan, CancellationToken ct = default)
    {
        if (!plan.IsValid)
            throw new InvalidOperationException("The prune plan has problems: " + string.Join(" ", plan.Problems));

        var ids = plan.RemovedIds.ToList();
        var gameIds = plan.GameIds.ToList();
        var communityIds = plan.CommunityIds.ToList();
        var pollIds = plan.PollIds.ToList();
        var matchIds = plan.MatchesToRemove.Select(m => m.MatchId).ToList();
        var successorId = plan.Successor?.PlayerId;

        // 1. Hand over what passes to the successor, before its old owner goes.
        if (successorId is { } successor)
        {
            foreach (var c in plan.CommunitiesToInherit)
            {
                await db.Communities.UpdateOneAsync(
                    x => x.CommunityId == c.CommunityId,
                    Builders<Community>.Update
                        .Set(x => x.OwnerPlayerId, successor)
                        .Set(x => x.CreatedByPlayerId, successor),
                    cancellationToken: ct);
            }

            foreach (var m in plan.MembershipsToInherit)
            {
                await db.CommunityMembers.UpdateOneAsync(
                    x => x.CommunityId == m.CommunityId && x.PlayerId == m.PlayerId,
                    Builders<CommunityMembership>.Update.Set(x => x.PlayerId, successor),
                    cancellationToken: ct);
            }

            foreach (var (old, friend) in plan.FriendshipsToInherit)
            {
                var inherited = Friendship.Create(successor, friend, old.InitiatedByPlayerId == plan.InheritFrom?.PlayerId ? successor : old.InitiatedByPlayerId, old.CreatedVia);
                inherited.Since = old.Since;
                await db.Friendships.InsertOneAsync(inherited, cancellationToken: ct);
            }

            foreach (var v in plan.VenuesToReassign)
            {
                await db.Venues.UpdateOneAsync(
                    x => x.VenueId == v.VenueId,
                    Builders<Venue>.Update.Set(x => x.CreatedByPlayerId, successor),
                    cancellationToken: ct);
            }
        }

        foreach (var v in plan.VenuesToDisown)
        {
            await db.Venues.UpdateOneAsync(
                x => x.VenueId == v.VenueId,
                Builders<Venue>.Update.Set(x => x.CreatedByPlayerId, (Guid?)null),
                cancellationToken: ct);
        }

        // 2. Play history.
        await db.Matches.DeleteManyAsync(m => matchIds.Contains(m.MatchId), ct);
        await db.Games.DeleteManyAsync(g => gameIds.Contains(g.GameId), ct);

        var sessionIds = plan.SessionsToRemove;
        await db.Racks.DeleteManyAsync(r => sessionIds.Contains(r.SessionId), ct);
        await db.PlaySessions.DeleteManyAsync(s => sessionIds.Contains(s.SessionId), ct);
        await db.DrillSessions.DeleteManyAsync(s => ids.Contains(s.PlayerId), ct);

        // 3. Social records. Inherited memberships were re-pointed above, so
        //    the filters below no longer match them.
        await db.Friendships.DeleteManyAsync(f => ids.Contains(f.PlayerAId) || ids.Contains(f.PlayerBId), ct);
        await db.FriendRequests.DeleteManyAsync(r => ids.Contains(r.FromPlayerId) || ids.Contains(r.ToPlayerId), ct);
        await db.CommunityMembers.DeleteManyAsync(
            m => ids.Contains(m.PlayerId) || communityIds.Contains(m.CommunityId), ct);
        await db.CommunityMessages.DeleteManyAsync(
            m => ids.Contains(m.AuthorId) || communityIds.Contains(m.CommunityId), ct);
        await db.CommunityInvitations.DeleteManyAsync(
            i => ids.Contains(i.InvitedPlayerId) || ids.Contains(i.InvitedByPlayerId) || communityIds.Contains(i.CommunityId), ct);
        await db.CommunityJoinRequests.DeleteManyAsync(
            r => ids.Contains(r.PlayerId) || communityIds.Contains(r.CommunityId), ct);
        await db.OwnershipTransfers.DeleteManyAsync(
            t => ids.Contains(t.FromPlayerId) || ids.Contains(t.ToPlayerId) || communityIds.Contains(t.CommunityId), ct);
        await db.Votes.DeleteManyAsync(v => ids.Contains(v.PlayerId) || pollIds.Contains(v.PollId), ct);
        await db.Polls.DeleteManyAsync(p => pollIds.Contains(p.PollId), ct);
        await db.Notifications.DeleteManyAsync(n => ids.Contains(n.PlayerId), ct);

        var feedback = await db.FeedbackItems.Find(f => ids.Contains(f.SubmitterId)).ToListAsync(ct);
        var feedbackIds = feedback.Select(f => f.FeedbackId).ToList();
        foreach (var attachment in feedback.SelectMany(f => f.Attachments))
            await feedbackFiles.DeleteAsync(attachment.FileId, ct);
        await db.FeedbackDiagnostics.DeleteManyAsync(d => feedbackIds.Contains(d.FeedbackId), ct);
        await db.FeedbackNotes.DeleteManyAsync(n => feedbackIds.Contains(n.FeedbackId), ct);
        await db.FeedbackItems.DeleteManyAsync(f => feedbackIds.Contains(f.FeedbackId), ct);
        await db.PlayerBlocks.DeleteManyAsync(
            b => ids.Contains(b.BlockerPlayerId) || ids.Contains(b.BlockedPlayerId), ct);
        await db.Communities.DeleteManyAsync(c => communityIds.Contains(c.CommunityId), ct);

        // 4. Avatars, then the accounts themselves, last.
        foreach (var p in plan.PlayersToRemove.Where(p => p.Avatar is not null))
        {
            try { await avatars.DeleteAsync(p.Avatar!.StorageKey, ct); }
            catch (Exception) { /* a missing file must not stop the prune */ }
        }
        await db.Players.DeleteManyAsync(p => ids.Contains(p.PlayerId), ct);
    }

    /// <summary>Plain-text rendering of a plan, for the dry run.</summary>
    public static string Render(PrunePlan plan, bool applied)
    {
        static string S(string? v) => SiteMaintenanceService.Safe(v);
        var sb = new StringBuilder();

        sb.AppendLine(applied ? "PRUNE APPLIED" : "PRUNE DRY RUN: nothing has been changed");
        sb.AppendLine();

        if (!plan.IsValid)
        {
            sb.AppendLine("PROBLEMS (nothing can be applied until these are fixed)");
            foreach (var p in plan.Problems) sb.AppendLine("  ! " + S(p));
            sb.AppendLine();
        }

        var byKind = plan.PlayersToRemove.GroupBy(p => SiteMaintenanceService.Classify(p.DisplayName)).ToList();
        sb.AppendLine($"ACCOUNTS REMOVED ({plan.PlayersToRemove.Count})");
        foreach (var g in byKind.OrderBy(g => g.Key))
        {
            if (g.Key == AccountKind.Mock)
                sb.AppendLine($"  mock roster: {g.Count()} accounts");
            else
                foreach (var p in g.OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase))
                    sb.AppendLine($"  {S(p.DisplayName),-22} ({g.Key})");
        }

        var removedIds = plan.RemovedIds;
        var keptPlayersGames = plan.GamesToRemove.Where(g => !removedIds.Contains(g.PlayerId)).ToList();
        sb.AppendLine();
        sb.AppendLine($"GAMES REMOVED ({plan.GamesToRemove.Count}), MATCHES REMOVED ({plan.MatchesToRemove.Count}), SESSIONS REMOVED ({plan.SessionsToRemove.Count})");
        sb.AppendLine($"  of removed accounts: {plan.GamesToRemove.Count - keptPlayersGames.Count}");
        sb.AppendLine($"  of accounts that stay: {keptPlayersGames.Count}");
        foreach (var g in keptPlayersGames.OrderBy(g => g.WhenPlayed))
        {
            var owner = plan.NameById.GetValueOrDefault(g.PlayerId, "?");
            sb.AppendLine($"    {S(owner),-12} {g.WhenPlayed:yyyy-MM-dd HH:mm}  {g.GameState,-10} total {g.TotalScore,2}, {g.CompletedFrames} frames");
        }

        sb.AppendLine();
        sb.AppendLine("HANDED TO " + (plan.Successor is null ? "(no successor)" : S(plan.Successor.DisplayName)));
        foreach (var c in plan.CommunitiesToInherit) sb.AppendLine($"  community ownership: {S(c.Name)}");
        sb.AppendLine($"  community memberships: {plan.MembershipsToInherit.Count}");
        sb.AppendLine($"  friendships: {plan.FriendshipsToInherit.Count}");
        foreach (var v in plan.VenuesToReassign) sb.AppendLine($"  venue ownership: {S(v.Name)}");

        sb.AppendLine();
        sb.AppendLine($"COMMUNITIES REMOVED ({plan.CommunitiesToRemove.Count})");
        foreach (var c in plan.CommunitiesToRemove.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            sb.AppendLine($"  {S(c.Name)}");

        sb.AppendLine();
        sb.AppendLine("OTHER RECORDS REMOVED");
        sb.AppendLine($"  friendships {plan.FriendshipsToRemove.Count}, friend requests {plan.FriendRequestsToRemove}, memberships {plan.MembershipsToRemove.Count - plan.MembershipsToInherit.Count}");
        sb.AppendLine($"  invitations {plan.InvitationsToRemove}, join requests {plan.JoinRequestsToRemove}, ownership transfers {plan.TransfersToRemove}");
        sb.AppendLine($"  notifications {plan.NotificationsToRemove}, blocks {plan.BlocksToRemove}, polls {plan.PollsToRemove}, votes {plan.VotesToRemove}, avatars {plan.AvatarsToRemove}");
        sb.AppendLine($"  feedback items {plan.FeedbackToRemove}");
        if (plan.VenuesToDisown.Count > 0)
            sb.AppendLine($"  venues left without an owner: {plan.VenuesToDisown.Count}");

        sb.AppendLine();
        sb.AppendLine($"ACCOUNTS THAT REMAIN ({plan.Remaining.Count})");
        foreach (var (name, kind, gamesKept) in plan.Remaining)
            sb.AppendLine($"  {S(name),-22} {kind,-13} games kept {gamesKept}");

        return sb.ToString();
    }
}
