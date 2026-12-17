using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>
/// Erases accounts whose deletion date has come, at every start and then every
/// hour. Before this, players were given a date and nothing happened (DEF-037).
/// The owner commands exit before hosted services start, so they never run it.
/// </summary>
public sealed class AccountDeletionService(
    IServiceScopeFactory scopes, ILogger<AccountDeletionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IPlayerService>().DeleteDueAccountsAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Looking for accounts to delete failed; trying again in an hour");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { /* stopping */ }
    }
}
