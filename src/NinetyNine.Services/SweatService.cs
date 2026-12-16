using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services;

/// <inheritdoc cref="ISweatService"/>
public sealed class SweatService(
    IGameRepository games,
    IMatchRepository matches,
    IPlayerRepository players,
    IFriendService friends) : ISweatService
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
            if (!player.FriendsCanSweat && !order.Contains(viewerId)) return NotOnTheTable();
            cards.Add(new SweatCard(playerId, player.DisplayName, card));
        }
        if (cards.Count == 0 || !await MaySweatAsync(viewerId, order, ct)) return NotOnTheTable();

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

    public async Task SetFriendsCanSweatAsync(Guid playerId, bool allowed, CancellationToken ct = default)
    {
        if (await players.GetByIdAsync(playerId, ct) is not { } player || player.FriendsCanSweat == allowed) return;
        player.FriendsCanSweat = allowed;
        await players.UpdateAsync(player, ct);
    }

    private async Task<bool> MaySweatAsync(Guid viewerId, IReadOnlyList<Guid> playing, CancellationToken ct)
    {
        if (playing.Contains(viewerId)) return true;
        foreach (var playerId in playing)
            if (await friends.AreFriendsAsync(viewerId, playerId, ct))
                return true;
        return false;
    }

    private static DateTime LastActivity(Game game) =>
        game.Frames.Max(f => f.CompletedAt) ?? game.WhenPlayed;

    private static ServiceResult<SweatView> NotOnTheTable() =>
        ServiceResult<SweatView>.Fail("NotOnTheTable", "That game isn't on the table.");
}
