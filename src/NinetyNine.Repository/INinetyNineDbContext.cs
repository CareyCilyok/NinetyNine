using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository;

/// <summary>
/// Provides access to the MongoDB collections used by the NinetyNine application.
/// </summary>
public interface INinetyNineDbContext
{
    IMongoCollection<Player> Players { get; }
    IMongoCollection<Venue> Venues { get; }
    IMongoCollection<Game> Games { get; }

    // Friends + Communities (Sprint 0 S0.3 — docs/plans/friends-communities-v1.md)
    IMongoCollection<Friendship> Friendships { get; }
    IMongoCollection<FriendRequest> FriendRequests { get; }
    IMongoCollection<Community> Communities { get; }
    IMongoCollection<CommunityMembership> CommunityMembers { get; }
    IMongoCollection<CommunityInvitation> CommunityInvitations { get; }
    IMongoCollection<CommunityJoinRequest> CommunityJoinRequests { get; }

    // Sprint 4 S4.3
    IMongoCollection<OwnershipTransfer> OwnershipTransfers { get; }

    // Sprint 5 S5.2
    IMongoCollection<Notification> Notifications { get; }

    // Sprint 5 S5.4
    IMongoCollection<PlayerBlock> PlayerBlocks { get; }

    // Sprint 9 S9.1
    IMongoCollection<Poll> Polls { get; }
    IMongoCollection<Vote> Votes { get; }

    // Sprint 10 S10.1
    IMongoCollection<Match> Matches { get; }

    /// <summary>
    /// Racks for the multi-discipline aggregate. Empty until a discipline
    /// other than NinetyNine ships — nine-frame games still write
    /// <see cref="Games"/> + embedded frames, which hold the live data.
    /// </summary>
    IMongoCollection<Rack> Racks { get; }

    /// <summary>Matches and solo play on shared racks. NinetyNine games are not here.</summary>
    IMongoCollection<PlaySession> PlaySessions { get; }

    /// <summary>Drill sessions, each private to one player.</summary>
    IMongoCollection<DrillSession> DrillSessions { get; }

    /// <summary>Messages on community boards.</summary>
    IMongoCollection<CommunityMessage> CommunityMessages { get; }
    IMongoCollection<RailMessage> RailMessages { get; }
    IMongoCollection<RailPass> RailPasses { get; }

    /// <summary>Feedback items players have flagged (collection <c>feedback_items</c>).</summary>
    IMongoCollection<FeedbackItem> FeedbackItems { get; }

    /// <summary>The notes on feedback items (collection <c>feedback_notes</c>).</summary>
    IMongoCollection<FeedbackNote> FeedbackNotes { get; }

    /// <summary>Purgeable diagnostic snapshots (collection <c>feedback_diagnostics</c>), keyed by item id.</summary>
    IMongoCollection<FeedbackDiagnostic> FeedbackDiagnostics { get; }

    /// <summary>
    /// Named sequences (collection <c>counters</c>): one document per sequence,
    /// <c>{ _id: name, seq: n }</c>. Feedback numbers come from here.
    /// </summary>
    IMongoCollection<MongoDB.Bson.BsonDocument> Counters { get; }

    IMongoDatabase Database { get; }
}
