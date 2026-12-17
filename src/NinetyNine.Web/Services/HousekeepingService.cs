using NinetyNine.Repository.Repositories;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>
/// What has to happen because time has passed, at every start and then every
/// hour: accounts whose deletion date has come are erased (DEF-037), and
/// requests and invitations nobody answered expire, so that they stop
/// blocking a new one. The owner commands exit before hosted services start,
/// so they never run it.
/// </summary>
public sealed class HousekeepingService(
    IServiceScopeFactory scopes, ILogger<HousekeepingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            do
            {
                await using var scope = scopes.CreateAsyncScope();
                var sp = scope.ServiceProvider;
                var now = DateTime.UtcNow;

                await TryAsync("deleting accounts", () =>
                    sp.GetRequiredService<IPlayerService>().DeleteDueAccountsAsync(stoppingToken));
                await TryAsync("expiring friend requests", () =>
                    sp.GetRequiredService<IFriendRequestRepository>().SweepExpiredAsync(now.AddDays(-30), stoppingToken));
                await TryAsync("expiring invitations", () =>
                    sp.GetRequiredService<ICommunityInvitationRepository>().SweepExpiredAsync(now.AddDays(-14), stoppingToken));
                await TryAsync("expiring join requests", () =>
                    sp.GetRequiredService<ICommunityJoinRequestRepository>().SweepExpiredAsync(now.AddDays(-30), stoppingToken));
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { /* stopping */ }
    }

    /// <summary>One that fails is tried again in an hour, and does not stop the others.</summary>
    private async Task TryAsync(string what, Func<Task> work)
    {
        try { await work(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Housekeeping failed while {What}; trying again in an hour", what);
        }
    }
}
