using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services;

namespace NinetyNine.Web.Services;

/// <summary>
/// Who is on the rail, and word that a score has changed. Everything stays in
/// this process: the site runs as one server (AD-6). With more than one, this
/// is what would need a backplane.
/// </summary>
public sealed class Rail
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Dictionary<Guid, int>> _watching = [];

    /// <summary>A game or match these players are in has changed.</summary>
    public event Action<IReadOnlyCollection<Guid>>? ScoreChanged;

    /// <summary>Someone came to or left the rail of this game or match.</summary>
    public event Action<Guid>? RailChanged;

    public void Announce(params IReadOnlyCollection<Guid> playerIds) => Raise(ScoreChanged, playerIds);

    /// <summary>Something was said, or taken back, on The Rail of this table.</summary>
    public event Action<Guid>? Talk;

    public void Said(Guid tableId) => Raise(Talk, tableId);

    /// <summary>Puts a viewer on the rail until the result is disposed.</summary>
    public IDisposable Join(Guid tableId, Guid viewerId)
    {
        lock (_lock)
        {
            if (!_watching.TryGetValue(tableId, out var viewers)) _watching[tableId] = viewers = [];
            viewers[viewerId] = viewers.GetValueOrDefault(viewerId) + 1;
        }
        Raise(RailChanged, tableId);
        return new Seat(this, tableId, viewerId);
    }

    /// <summary>Who is on the rail, in the order they came. Two tabs are one person.</summary>
    public IReadOnlyList<Guid> Who(Guid tableId)
    {
        lock (_lock) return _watching.TryGetValue(tableId, out var viewers) ? [.. viewers.Keys] : [];
    }

    /// <summary>How many people are on the rail. Two tabs are one person.</summary>
    public int Count(Guid tableId)
    {
        lock (_lock) return _watching.TryGetValue(tableId, out var viewers) ? viewers.Count : 0;
    }

    private void Leave(Guid tableId, Guid viewerId)
    {
        lock (_lock)
        {
            if (!_watching.TryGetValue(tableId, out var viewers)) return;
            if (--viewers[viewerId] <= 0) viewers.Remove(viewerId);
            if (viewers.Count == 0) _watching.Remove(tableId);
        }
        Raise(RailChanged, tableId);
    }

    /// <summary>One broken listener must not stop the others, or the save that caused this.</summary>
    private static void Raise<T>(Action<T>? handlers, T value)
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try { ((Action<T>)handler)(value); }
            catch (ObjectDisposedException) { /* that page has just closed */ }
        }
    }

    private sealed class Seat(Rail rail, Guid tableId, Guid viewerId) : IDisposable
    {
        private int _left;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _left, 1) == 0) rail.Leave(tableId, viewerId);
        }
    }
}

/// <summary>
/// Tells the <see cref="Rail"/> whenever a game is saved. It sits on the
/// repository so that every way a score can change (finish, undo, edit,
/// abandon, a match inning) is covered without each having to remember.
/// </summary>
public sealed class RailGameRepository(IGameRepository inner, Rail rail) : IGameRepository
{
    public Task<Game?> GetByIdAsync(Guid gameId, CancellationToken ct = default) => inner.GetByIdAsync(gameId, ct);

    public Task<IReadOnlyList<Game>> GetByPlayerAsync(Guid playerId, int skip, int limit, CancellationToken ct = default) =>
        inner.GetByPlayerAsync(playerId, skip, limit, ct);

    public Task<IReadOnlyList<Game>> GetRecentAsync(int limit, CancellationToken ct = default) =>
        inner.GetRecentAsync(limit, ct);

    public Task<IReadOnlyList<Game>> GetCompletedByPlayerAsync(Guid playerId, CancellationToken ct = default) =>
        inner.GetCompletedByPlayerAsync(playerId, ct);

    public Task<Game?> GetActiveForPlayerAsync(Guid playerId, CancellationToken ct = default) =>
        inner.GetActiveForPlayerAsync(playerId, ct);

    public Task<IReadOnlyList<Game>> GetLiveAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime activeSince, CancellationToken ct = default) =>
        inner.GetLiveAsync(playerIds, activeSince, ct);

    public Task<IReadOnlyList<Game>> GetRecentCompletedAsync(
        IReadOnlyCollection<Guid> playerIds, int limit, CancellationToken ct = default) =>
        inner.GetRecentCompletedAsync(playerIds, limit, ct);

    public async Task CreateAsync(Game game, CancellationToken ct = default)
    {
        await inner.CreateAsync(game, ct);
        rail.Announce(game.PlayerId);
    }

    public async Task UpdateAsync(Game game, CancellationToken ct = default)
    {
        await inner.UpdateAsync(game, ct);
        rail.Announce(game.PlayerId);
    }

    public async Task DeleteAsync(Guid gameId, CancellationToken ct = default)
    {
        var game = await inner.GetByIdAsync(gameId, ct);
        await inner.DeleteAsync(gameId, ct);
        if (game is not null) rail.Announce(game.PlayerId);
    }
}

/// <summary>The same for matches: abandoning one changes no game.</summary>
public sealed class RailMatchRepository(IMatchRepository inner, Rail rail) : IMatchRepository
{
    public Task<Match?> GetByIdAsync(Guid matchId, CancellationToken ct = default) => inner.GetByIdAsync(matchId, ct);

    public Task<IReadOnlyList<Match>> ListForPlayerAsync(
        Guid playerId, MatchStatus? status = null, int skip = 0, int limit = 20, CancellationToken ct = default) =>
        inner.ListForPlayerAsync(playerId, status, skip, limit, ct);

    public Task<IReadOnlyList<Match>> GetByGameIdsAsync(
        IReadOnlyCollection<Guid> gameIds, CancellationToken ct = default) => inner.GetByGameIdsAsync(gameIds, ct);

    public Task<IReadOnlyList<Match>> GetFinishedBetweenAsync(
        IReadOnlyCollection<Guid> playerIds, DateTime since, int limit, CancellationToken ct = default) =>
        inner.GetFinishedBetweenAsync(playerIds, since, limit, ct);

    public async Task CreateAsync(Match match, CancellationToken ct = default)
    {
        await inner.CreateAsync(match, ct);
        rail.Announce(match.PlayerIds);
    }

    public async Task UpdateAsync(Match match, CancellationToken ct = default)
    {
        await inner.UpdateAsync(match, ct);
        rail.Announce(match.PlayerIds);
    }
}

/// <summary>
/// The same for races. It wraps the service and not the repository, because a
/// rack does not know who is playing.
/// </summary>
public sealed class RailPlaySessionService(IPlaySessionService inner, Rail rail) : IPlaySessionService
{
    public async Task<ServiceResult<SessionView>> StartAsync(
        Guid callerId, StartSessionRequest request, CancellationToken ct = default) =>
        Announce(await inner.StartAsync(callerId, request, ct));

    public Task<ServiceResult<SessionView>> GetAsync(Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        inner.GetAsync(callerId, sessionId, ct);

    public async Task<ServiceResult<SessionView>> RecordAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, TableEvent tableEvent,
        CancellationToken ct = default) =>
        Announce(await inner.RecordAsync(callerId, sessionId, rackId, rackVersion, tableEvent, ct));

    public async Task<ServiceResult<SessionView>> UndoAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, CancellationToken ct = default) =>
        Announce(await inner.UndoAsync(callerId, sessionId, rackId, rackVersion, ct));

    public async Task<ServiceResult<SessionView>> SetNoteAsync(
        Guid callerId, Guid sessionId, string? note, CancellationToken ct = default) =>
        Announce(await inner.SetNoteAsync(callerId, sessionId, note, ct));

    public Task<ServiceResult> FinishAsync(Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        EndAsync(callerId, sessionId, () => inner.FinishAsync(callerId, sessionId, ct), ct);

    public Task<ServiceResult> AbandonAsync(Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        EndAsync(callerId, sessionId, () => inner.AbandonAsync(callerId, sessionId, ct), ct);

    public Task<IReadOnlyList<RunRecord>> GetRunRecordsAsync(Guid callerId, CancellationToken ct = default) =>
        inner.GetRunRecordsAsync(callerId, ct);

    public Task<IReadOnlyList<PlaySession>> ListInProgressAsync(Guid callerId, CancellationToken ct = default) =>
        inner.ListInProgressAsync(callerId, ct);

    public Task<IReadOnlyList<SessionView>> ListAsync(
        Guid callerId, int skip = 0, int limit = 20, CancellationToken ct = default) =>
        inner.ListAsync(callerId, skip, limit, ct);

    public Task<IReadOnlyList<RackRecord>> GetRecordsAsync(Guid callerId, CancellationToken ct = default) =>
        inner.GetRecordsAsync(callerId, ct);

    private ServiceResult<SessionView> Announce(ServiceResult<SessionView> result)
    {
        if (result.Value is { } view) rail.Announce([.. view.Session.PlayerIds]);
        return result;
    }

    /// <summary>Who is playing has to be asked first: afterwards the race may be gone.</summary>
    private async Task<ServiceResult> EndAsync(
        Guid callerId, Guid sessionId, Func<Task<ServiceResult>> end, CancellationToken ct)
    {
        var playing = (await inner.GetAsync(callerId, sessionId, ct)).Value?.Session.PlayerIds.ToList();
        var result = await end();
        if (result.Success && playing is not null) rail.Announce(playing);
        return result;
    }
}

/// <summary>
/// Tells the <see cref="Rail"/> about The Rail: a message said or deleted, and somebody let in or removed, whose page
/// then looks again (and whose camera the camera service checks again).
/// </summary>
public sealed class RailTalkService(IRailService inner, IRailRepository passes, Rail rail) : IRailService
{
    public Task<ServiceResult<RailView>> GetAsync(Guid viewerId, RailRef table, CancellationToken ct = default) =>
        inner.GetAsync(viewerId, table, ct);

    public async Task<ServiceResult<RailMessage>> SayAsync(Guid authorId, RailRef table, string? body, CancellationToken ct = default)
    {
        var said = await inner.SayAsync(authorId, table, body, ct);
        if (said.Value is { } message) rail.Said(message.TableId);
        return said;
    }

    public async Task<ServiceResult> DeleteAsync(Guid callerId, RailRef table, Guid messageId, CancellationToken ct = default)
    {
        var message = await passes.GetMessageAsync(messageId, ct);
        var deleted = await inner.DeleteAsync(callerId, table, messageId, ct);
        if (deleted.Success && message is not null) rail.Said(message.TableId);
        return deleted;
    }

    public Task<ServiceResult> AskAsync(Guid requesterId, RailRef table, CancellationToken ct = default) =>
        inner.AskAsync(requesterId, table, ct);

    public Task<bool> CanAskAsync(Guid requesterId, RailRef table, CancellationToken ct = default) =>
        inner.CanAskAsync(requesterId, table, ct);

    public Task<bool> HasAskedAsync(Guid requesterId, RailRef table, CancellationToken ct = default) =>
        inner.HasAskedAsync(requesterId, table, ct);

    public Task<IReadOnlyList<RailAsk>> WaitingAsync(Guid playerId, CancellationToken ct = default) =>
        inner.WaitingAsync(playerId, ct);

    public async Task<ServiceResult> AnswerAsync(Guid playerId, Guid passId, bool letIn, CancellationToken ct = default)
    {
        var answered = await inner.AnswerAsync(playerId, passId, letIn, ct);
        if (answered.Success && await passes.GetPassAsync(passId, ct) is { } pass)
            rail.Announce([.. pass.PlayerIds, pass.RequesterId]);
        return answered;
    }

    public async Task<ServiceResult> RemoveAsync(Guid playerId, RailRef table, Guid guestId, CancellationToken ct = default)
    {
        var removed = await inner.RemoveAsync(playerId, table, guestId, ct);
        if (removed.Success) rail.Announce(playerId, guestId);
        return removed;
    }
}
