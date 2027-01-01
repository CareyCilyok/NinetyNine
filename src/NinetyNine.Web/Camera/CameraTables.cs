using NinetyNine.Services;

namespace NinetyNine.Web.Camera;

/// <summary>
/// A game on the table, as a page knows it: any game of a 99 game or match (<see cref="IsSet"/> false), or a set's
/// session id. <see cref="ICameraTables"/> turns it into the table the rail uses.
/// </summary>
public readonly record struct CameraTable(Guid Id, bool IsSet);

/// <summary>What the sweat rules say about one person and one table.</summary>
public sealed record TableAccess(Guid TableId, IReadOnlyCollection<Guid> PlayerIds, bool IsOver);

/// <summary>
/// The camera's one source of who may do what: the sweat rules. <c>null</c> means this person may not see that table
/// at all, which is also what a missing or finished-hours-ago game gives.
/// </summary>
public interface ICameraTables
{
    Task<TableAccess?> AccessAsync(Guid personId, CameraTable table, CancellationToken ct = default);
}

/// <summary><see cref="ICameraTables"/> through <see cref="ISweatService"/>, in a scope of its own per question.</summary>
public sealed class SweatCameraTables(IServiceScopeFactory scopes) : ICameraTables
{
    public async Task<TableAccess?> AccessAsync(Guid personId, CameraTable table, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var sweat = scope.ServiceProvider.GetRequiredService<ISweatService>();
        if (table.IsSet)
        {
            var race = (await sweat.GetRaceAsync(personId, table.Id, ct)).Value;
            return race is null ? null : new TableAccess(race.Id, race.PlayerIds, race.IsOver);
        }
        var view = (await sweat.GetAsync(personId, table.Id, ct)).Value;
        return view is null ? null : new TableAccess(view.Id, view.PlayerIds, view.IsOver);
    }
}
