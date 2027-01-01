using Microsoft.Extensions.DependencyInjection;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services;

/// <summary>
/// Extension methods for registering NinetyNine domain services with the DI container.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers all domain service implementations as scoped services.
    /// Assumes <c>AddNinetyNineRepository</c> has already been called.
    /// </summary>
    public static IServiceCollection AddNinetyNineServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IGameService, GameService>();
        services.AddScoped<IPlayerService, PlayerService>();
        services.AddScoped<IVenueService, VenueService>();
        services.AddScoped<IStatisticsService, StatisticsService>();
        services.AddScoped<AvatarService>();
        services.AddScoped<IDataSeeder, DataSeeder>();
        services.AddScoped<Maintenance.SiteMaintenanceService>();
        services.AddScoped<Maintenance.SitePruneService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOverlayService, OverlayService>();
        services.AddScoped<Admin.IAdminService, Admin.AdminService>();

        // Friends + Communities (Sprint 1+) — plan docs/plans/friends-communities-v1.md
        services.AddScoped<IFriendService, FriendService>();
        services.AddScoped<ICommunityService, CommunityService>();

        // Sprint 5 S5.2 + S5.3
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationDeliveryService, EmailNotificationDeliveryService>();

        // Feedback mechanism. The host registers BuildStamp and binds FeedbackOptions.
        services.AddScoped<Feedback.IFeedbackService, Feedback.FeedbackService>();

        // Sprint 9 S9.3
        services.AddScoped<IPollService, PollService>();

        // Sprint 10 S10.2
        services.AddScoped<IMatchService, MatchService>();
        services.AddScoped<IPlaySessionService, PlaySessionService>();
        services.AddScoped<IBreakService, BreakService>();
        services.AddScoped<IDrillService, DrillService>();
        services.AddScoped<ISweatService, SweatService>();
        services.AddScoped<ICommunityMessageService, CommunityMessageService>();
        services.AddScoped<IRailService, RailService>();
        services.AddScoped<ICommunityResultsService, CommunityResultsService>();

        return services;
    }
}
