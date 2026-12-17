using Microsoft.AspNetCore.SignalR;
using NinetyNine.Repository.Repositories;
using NinetyNine.Web.Hubs;

namespace NinetyNine.Web.Services;

/// <summary>
/// Looks for a newly finished game on a configurable interval (default 30
/// seconds) and tells open leaderboard pages to refresh. Unread counts do not
/// come this way: see <see cref="Inbox"/>.
/// </summary>
public sealed class LeaderboardPollerService(
    IServiceScopeFactory scopeFactory,
    IHubContext<NotificationHub> hubContext,
    IConfiguration configuration,
    ILogger<LeaderboardPollerService> logger) : BackgroundService
{
    private DateTime _lastLeaderboardCheck = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = configuration.GetValue("SignalR:PollIntervalSeconds", 30);
        logger.LogInformation("LeaderboardPollerService started with {Interval}s interval", intervalSeconds);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await PollLeaderboardAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "LeaderboardPollerService tick failed");
            }
        }
    }

    private async Task PollLeaderboardAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var gameRepo = scope.ServiceProvider.GetRequiredService<IGameRepository>();

        var recent = await gameRepo.GetRecentAsync(limit: 1, ct);
        if (recent.Count == 0) return;

        var latestTime = recent[0].CompletedAt ?? recent[0].WhenPlayed;
        if (latestTime > _lastLeaderboardCheck)
        {
            _lastLeaderboardCheck = latestTime;
            await hubContext.Clients.All.SendAsync("ReceiveLeaderboardUpdate", ct);
        }
    }
}
