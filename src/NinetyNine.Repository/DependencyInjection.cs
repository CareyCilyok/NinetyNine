using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;

namespace NinetyNine.Repository;

/// <summary>
/// Extension methods for registering NinetyNine repository services with the DI container.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers MongoDB client, database context, repositories, and avatar store.
    /// Also calls <see cref="BsonConfiguration.Register"/> to configure BSON serialization.
    /// </summary>
    /// <param name="services">The service collection to add services to.</param>
    /// <param name="configuration">Application configuration providing the "MongoDb" section.</param>
    public static IServiceCollection AddNinetyNineRepository(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Register BSON class maps before any MongoDB interaction
        BsonConfiguration.Register();

        // Bind settings via options pattern
        services.Configure<MongoDbSettings>(
            options => configuration.GetSection("MongoDb").Bind(options));

        // Singleton MongoClient — one per application lifetime per driver recommendations
        services.AddSingleton<IMongoClient>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
            return new MongoClient(settings.ConnectionString);
        });

        // Scoped context + repositories. The context does no I/O on construction;
        // indexes are created once at startup via EnsureNinetyNineIndexesAsync.
        services.AddScoped<INinetyNineDbContext, NinetyNineDbContext>();
        services.AddScoped<IPlayerRepository, PlayerRepository>();
        services.AddScoped<IVenueRepository, VenueRepository>();
        services.AddScoped<IGameRepository, GameRepository>();
        services.AddScoped<IAvatarStore, GridFsAvatarStore>();

        // Friends + Communities repositories (Sprint 0 S0.4 + Sprint 2 S2.1)
        services.AddScoped<IFriendshipRepository, FriendshipRepository>();
        services.AddScoped<IFriendRequestRepository, FriendRequestRepository>();
        services.AddScoped<ICommunityRepository, CommunityRepository>();
        services.AddScoped<ICommunityMemberRepository, CommunityMemberRepository>();
        services.AddScoped<ICommunityInvitationRepository, CommunityInvitationRepository>();
        services.AddScoped<ICommunityJoinRequestRepository, CommunityJoinRequestRepository>();

        // Sprint 4 S4.3
        services.AddScoped<IOwnershipTransferRepository, OwnershipTransferRepository>();

        // Sprint 5 S5.2 + S5.4
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IPlayerBlockRepository, PlayerBlockRepository>();

        // Feedback mechanism
        services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        services.AddScoped<IFeedbackNoteRepository, FeedbackNoteRepository>();
        services.AddScoped<IFeedbackDiagnosticRepository, FeedbackDiagnosticRepository>();
        services.AddScoped<IFeedbackFileStore, GridFsFeedbackFileStore>();

        // Sprint 9 S9.1
        services.AddScoped<IPollRepository, PollRepository>();
        services.AddScoped<IVoteRepository, VoteRepository>();

        // Sprint 10 S10.1
        services.AddScoped<IMatchRepository, MatchRepository>();

        // Multi-discipline aggregate. NinetyNine still writes Games; the
        // racks collection stays empty until a non-NinetyNine discipline ships.
        services.AddScoped<IRackRepository, RackRepository>();
        services.AddScoped<IPlaySessionRepository, PlaySessionRepository>();
        services.AddScoped<IDrillSessionRepository, DrillSessionRepository>();
        services.AddScoped<ICommunityMessageRepository, CommunityMessageRepository>();
        services.AddScoped<IRailRepository, RailRepository>();

        return services;
    }

    /// <summary>
    /// Creates the application's MongoDB indexes once, in a short-lived scope.
    /// Call after the host is built and before it seeds or serves requests.
    /// </summary>
    /// <remarks>
    /// The scoped <see cref="NinetyNineDbContext"/> no longer does this in its
    /// constructor (DEF-020). Any failure — server unreachable, or existing
    /// documents violating a unique index — propagates so the host fails fast.
    /// </remarks>
    public static async Task EnsureNinetyNineIndexesAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<INinetyNineDbContext>();
        await NinetyNineIndexes.EnsureAsync(context, cancellationToken).ConfigureAwait(false);
    }
}
