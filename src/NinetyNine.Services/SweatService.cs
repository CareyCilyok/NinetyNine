using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services;

/// <inheritdoc cref="ISweatService"/>
public sealed class SweatService(
    IGameRepository games,
    IMatchRepository matches,
    IPlayerRepository players,
    IPlaySessionRepository sessions,
    IRackRepository racks,
    IFriendService friends,
    IRailRepository rail) : ISweatService
{
    public async Task<IReadOnlyList<SweatView>> OnTheTableAsync(Guid viewerId, CancellationToken ct = default)
    {
        var watchable = (await friends.ListFriendsAsync(viewerId, ct))
            .Where(p => p.FriendsCanSweat && p.RetiredAt is null)
            .Select(p => p.PlayerId)
            .ToList();
        if (watchable.Count == 0) return [];

        var live = await games.GetLiveAsync(watchable, DateTime.UtcNow - ISweatService.LiveFor, ct);
        var views = new Dictionary<Guid, SweatView>();
        foreach (var game in live)
        {
            if (views.Values.Any(v => v.Cards.Any(c => c.Game.GameId == game.GameId))) continue;
            var result = await GetAsync(viewerId, game.GameId, ct);

            // The viewer's own match is on their resume list, not on the rail.
            if (result.Value is { IsOver: false } view && !view.PlayerIds.Contains(viewerId))
                views.TryAdd(view.Id, view);
        }

        return views.Values.OrderByDescending(v => v.Cards.Max(c => LastActivity(c.Game))).ToList();
    }

    public async Task<ServiceResult<SweatView>> GetAsync(
        Guid viewerId, Guid gameId, CancellationToken ct = default)
    {
        if (await games.GetByIdAsync(gameId, ct) is not { } game) return NotOnTheTable();

        var match = (await matches.GetByGameIdsAsync([gameId], ct)).FirstOrDefault();
        if (match?.Status == MatchStatus.Abandoned) return NotOnTheTable();

        // Only alternating innings put everyone on one table at once. In any
        // other format each game stands alone.
        var together = match is { Rotation: MatchRotation.Concurrent };
        var all = together
            ? (await Task.WhenAll(match!.GameIds.Select(id => games.GetByIdAsync(id, ct)))).OfType<Game>().ToList()
            : [game];
        var order = together ? match!.PlayerIds : [game.PlayerId];

        var cards = new List<SweatCard>();
        foreach (var playerId in order)
        {
            var player = await players.GetByIdAsync(playerId, ct);
            if (all.FirstOrDefault(g => g.PlayerId == playerId) is not { } card || player is null) continue;
            cards.Add(new SweatCard(playerId, player.DisplayName, card));
        }
        if (cards.Count == 0 || !await MaySweatAsync(viewerId, order, together ? match!.MatchId : gameId, ct))
            return NotOnTheTable();

        Guid? shooter = null;
        if (together && match!.Status == MatchStatus.InProgress)
            shooter = MatchService.ActiveSeat(match, all) is { } seat ? match.PlayerIds[seat] : null;
        else if (!together && game.IsInProgress)
            shooter = game.PlayerId;

        int? best = null;
        if (cards.Count == 1)
        {
            best = (await games.GetCompletedByPlayerAsync(game.PlayerId, ct))
                .Where(g => g.GameId != gameId)
                .Max(g => (int?)g.TotalScore);
        }

        return ServiceResult<SweatView>.Ok(
            new SweatView(together ? match!.MatchId : gameId, gameId, cards, shooter, best));
    }

    public async Task<IReadOnlyList<SweatRace>> RacesOnTheTableAsync(Guid viewerId, CancellationToken ct = default)
    {
        var watchable = (await friends.ListFriendsAsync(viewerId, ct))
            .Where(p => p.FriendsCanSweat && p.RetiredAt is null)
            .Select(p => p.PlayerId)
            .ToList();
        if (watchable.Count == 0) return [];

        var since = DateTime.UtcNow - ISweatService.LiveFor;
        var races = new List<(SweatRace Race, DateTime Last)>();
        foreach (var session in await sessions.GetInProgressForPlayersAsync(watchable, ct))
        {
            // The viewer's own race is on their resume list, not on the rail.
            if (session.PlayerIds.Contains(viewerId)) continue;
            if ((await GetRaceAsync(viewerId, session.SessionId, ct)).Value is not { IsOver: false } race) continue;

            var last = race.View.Racks.SelectMany(r => r.Events).Select(e => e.At)
                .Append(session.StartedAt).Max();
            if (last >= since) races.Add((race, last));
        }

        return races.OrderByDescending(r => r.Last).Select(r => r.Race).ToList();
    }

    public async Task<ServiceResult<SweatRace>> GetRaceAsync(
        Guid viewerId, Guid sessionId, CancellationToken ct = default)
    {
        var gone = ServiceResult<SweatRace>.Fail("NotOnTheTable", "That set isn't on the table.");
        if (await sessions.GetByIdAsync(sessionId, ct) is not { } session) return gone;

        List<Guid> playing = [.. session.PlayerIds];
        var names = new Dictionary<Guid, string>();
        foreach (var playerId in playing)
        {
            if (await players.GetByIdAsync(playerId, ct) is not { } player) continue;
            names[playerId] = player.DisplayName;
        }
        if (!await MaySweatAsync(viewerId, playing, sessionId, ct)) return gone;

        return ServiceResult<SweatRace>.Ok(new SweatRace(
            PlaySessionService.View(session, await racks.GetBySessionAsync(sessionId, ct)), names));
    }

    public async Task SetFriendsCanSweatAsync(Guid playerId, bool allowed, CancellationToken ct = default)
    {
        if (await players.GetByIdAsync(playerId, ct) is not { } player || player.FriendsCanSweat == allowed) return;
        player.FriendsCanSweat = allowed;
        await players.UpdateAsync(player, ct);
    }

    public async Task<TableSeats?> SeatsAsync(Guid gameOrSessionId, bool isSet, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow - ISweatService.LiveFor;
        if (isSet)
        {
            if (await sessions.GetByIdAsync(gameOrSessionId, ct) is not { } session || session.Status == SessionStatus.Abandoned)
                return null;
            var racksPlayed = await racks.GetBySessionAsync(gameOrSessionId, ct);
            var last = racksPlayed.SelectMany(r => r.Events).Select(e => e.At).Append(session.StartedAt).Max();
            return new TableSeats(session.SessionId, [.. session.PlayerIds],
                session.Status == SessionStatus.InProgress && last >= since);
        }

        if (await games.GetByIdAsync(gameOrSessionId, ct) is not { } game) return null;
        var match = (await matches.GetByGameIdsAsync([gameOrSessionId], ct)).FirstOrDefault();
        if (match?.Status == MatchStatus.Abandoned) return null;
        if (match is { Rotation: MatchRotation.Concurrent })
        {
            var all = (await Task.WhenAll(match.GameIds.Select(id => games.GetByIdAsync(id, ct)))).OfType<Game>().ToList();
            return new TableSeats(match.MatchId, match.PlayerIds,
                match.Status == MatchStatus.InProgress && all.Any(g => LastActivity(g) >= since));
        }
        return new TableSeats(game.GameId, [game.PlayerId], game.IsInProgress && LastActivity(game) >= since);
    }

    /// <summary>
    /// A friend of anybody playing may sweat the whole game, everyone in it named (owner, 2027-01-01). A player's
    /// "friends can sweat" switch covers that player's own friends only: off, their friends can't come in through
    /// them, but friends of the others still can. Blocks don't enter into it. Somebody who is nobody's friend gets in
    /// only when a player lets them in (a <see cref="RailPass"/> for this table).
    /// </summary>
    private async Task<bool> MaySweatAsync(Guid viewerId, IReadOnlyList<Guid> playing, Guid tableId, CancellationToken ct)
    {
        if (playing.Contains(viewerId)) return true;
        if (await rail.GetPassAsync(tableId, viewerId, ct) is { Status: RailPassStatus.Allowed }) return true;
        foreach (var playerId in playing)
        {
            if (await players.GetByIdAsync(playerId, ct) is { FriendsCanSweat: true }
                && await friends.AreFriendsAsync(viewerId, playerId, ct))
                return true;
        }
        return false;
    }

    private static DateTime LastActivity(Game game) =>
        game.Frames.Max(f => f.CompletedAt) ?? game.WhenPlayed;

    private static ServiceResult<SweatView> NotOnTheTable() =>
        ServiceResult<SweatView>.Fail("NotOnTheTable", "That game isn't on the table.");
}
