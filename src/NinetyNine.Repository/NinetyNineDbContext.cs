using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository;

/// <summary>
/// Concrete MongoDB database context: typed accessors over the application's
/// collections.
/// </summary>
/// <remarks>
/// The constructor performs no I/O. The context is registered scoped, so
/// anything done here runs once per HTTP request and per Blazor circuit —
/// index creation used to live here and re-issued every <c>createIndexes</c>
/// command to Atlas on each page (DEF-020). Indexes are now created once at
/// startup by <see cref="NinetyNineIndexes.EnsureAsync"/>.
/// </remarks>
public sealed class NinetyNineDbContext : INinetyNineDbContext
{
    private readonly IMongoDatabase _database;

    public NinetyNineDbContext(IMongoClient client, IOptions<MongoDbSettings> settings)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(settings);

        _database = client.GetDatabase(settings.Value.DatabaseName);
    }

    public IMongoCollection<Player> Players =>
        _database.GetCollection<Player>("players");

    public IMongoCollection<Venue> Venues =>
        _database.GetCollection<Venue>("venues");

    public IMongoCollection<Game> Games =>
        _database.GetCollection<Game>("games");

    // Friends + Communities (Sprint 0 S0.3)
    public IMongoCollection<Friendship> Friendships =>
        _database.GetCollection<Friendship>("friendships");

    public IMongoCollection<FriendRequest> FriendRequests =>
        _database.GetCollection<FriendRequest>("friend_requests");

    public IMongoCollection<Community> Communities =>
        _database.GetCollection<Community>("communities");

    public IMongoCollection<CommunityMembership> CommunityMembers =>
        _database.GetCollection<CommunityMembership>("community_members");

    public IMongoCollection<CommunityInvitation> CommunityInvitations =>
        _database.GetCollection<CommunityInvitation>("community_invitations");

    public IMongoCollection<CommunityJoinRequest> CommunityJoinRequests =>
        _database.GetCollection<CommunityJoinRequest>("community_join_requests");

    // Sprint 4 S4.3
    public IMongoCollection<OwnershipTransfer> OwnershipTransfers =>
        _database.GetCollection<OwnershipTransfer>("ownership_transfers");

    // Sprint 5 S5.2
    public IMongoCollection<Notification> Notifications =>
        _database.GetCollection<Notification>("notifications");

    // Sprint 5 S5.4
    public IMongoCollection<PlayerBlock> PlayerBlocks =>
        _database.GetCollection<PlayerBlock>("player_blocks");

    // Sprint 9 S9.1
    public IMongoCollection<Poll> Polls =>
        _database.GetCollection<Poll>("polls");
    public IMongoCollection<Vote> Votes =>
        _database.GetCollection<Vote>("votes");

    // Sprint 10 S10.1
    public IMongoCollection<Match> Matches =>
        _database.GetCollection<Match>("matches");

    public IMongoCollection<Rack> Racks =>
        _database.GetCollection<Rack>("racks");

    public IMongoCollection<PlaySession> PlaySessions =>
        _database.GetCollection<PlaySession>("play_sessions");

    public IMongoCollection<DrillSession> DrillSessions =>
        _database.GetCollection<DrillSession>("drill_sessions");

    public IMongoCollection<CommunityMessage> CommunityMessages =>
        _database.GetCollection<CommunityMessage>("community_messages");

    public IMongoCollection<RailMessage> RailMessages =>
        _database.GetCollection<RailMessage>("rail_messages");

    public IMongoCollection<RailPass> RailPasses =>
        _database.GetCollection<RailPass>("rail_passes");

    public IMongoCollection<FeedbackItem> FeedbackItems =>
        _database.GetCollection<FeedbackItem>("feedback_items");

    public IMongoCollection<FeedbackNote> FeedbackNotes =>
        _database.GetCollection<FeedbackNote>("feedback_notes");

    public IMongoCollection<FeedbackDiagnostic> FeedbackDiagnostics =>
        _database.GetCollection<FeedbackDiagnostic>("feedback_diagnostics");

    public IMongoCollection<MongoDB.Bson.BsonDocument> Counters =>
        _database.GetCollection<MongoDB.Bson.BsonDocument>("counters");

    public IMongoDatabase Database => _database;
}
