using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services;

/// <inheritdoc cref="IOverlayService"/>
public sealed class OverlayService(
    IPlayerRepository players,
    IGameRepository games,
    IPlaySessionRepository sessions,
    ISweatService sweat,
    TimeProvider? clock = null) : IOverlayService
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<string?> TokenAsync(Guid playerId, CancellationToken ct = default) =>
        (await players.GetByIdAsync(playerId, ct))?.OverlayToken;

    public async Task<string> RenewAsync(Guid playerId, CancellationToken ct = default)
    {
        var player = await players.GetByIdAsync(playerId, ct)
            ?? throw new InvalidOperationException("No such player.");
        player.OverlayToken = TokenGenerator.Generate();
        await players.UpdateAsync(player, ct);
        return player.OverlayToken;
    }

    public async Task RemoveAsync(Guid playerId, CancellationToken ct = default)
    {
        if (await players.GetByIdAsync(playerId, ct) is not { OverlayToken: not null } player) return;
        player.OverlayToken = null;
        await players.UpdateAsync(player, ct);
    }

    public async Task<Guid?> OwnerAsync(string token, CancellationToken ct = default) =>
        await players.GetByOverlayTokenAsync(token, ct) is { RetiredAt: null } player ? player.PlayerId : null;

    public async Task<OverlayScore> ScoreAsync(Guid ownerId, CancellationToken ct = default)
    {
        var since = _clock.GetUtcNow().UtcDateTime - ISweatService.LiveFor;

        // The latest 99 game: one being played, or one finished lately so the final score stays up a while.
        (SweatView View, DateTime Last)? game = null;
        if ((await games.GetByPlayerAsync(ownerId, 0, 1, ct)).FirstOrDefault() is { } latest
            && LastActivity(latest) >= since
            && (await sweat.GetAsync(ownerId, latest.GameId, ct)).Value is { } view)
        {
            game = (view with
            {
                Cards = [.. await Task.WhenAll(view.Cards.Select(async c =>
                c with { Name = await NameAsync(ownerId, c.PlayerId, c.Name, ct) }))]
            },
                view.Cards.Max(c => LastActivity(c.Game)));
        }

        // The latest set, the same way.
        (SweatRace Race, DateTime Last)? set = null;
        foreach (var session in await sessions.GetForPlayerAsync(ownerId, 0, 3, ct))
        {
            if (session.Status == SessionStatus.Abandoned) continue;
            if ((await sweat.GetRaceAsync(ownerId, session.SessionId, ct)).Value is not { } race) continue;
            var last = race.View.Racks.SelectMany(r => r.Events).Select(e => e.At)
                .Append(session.StartedAt).Append(session.CompletedAt ?? DateTime.MinValue).Max();
            if (last < since || (set is not null && last <= set.Value.Last)) continue;

            var names = new Dictionary<Guid, string>();
            foreach (var (playerId, name) in race.Names) names[playerId] = await NameAsync(ownerId, playerId, name, ct);
            set = (race with { Names = names }, last);
        }

        return (game, set) switch
        {
            ({ } g, { } s) => g.Last >= s.Last ? new(g.View, null) : new(null, s.Race),
            ({ } g, null) => new(g.View, null),
            (null, { } s) => new(null, s.Race),
            _ => OverlayScore.Nothing,
        };
    }

    /// <summary>
    /// A stream is public, so another player is named on it only if they let friends sweat their games. Otherwise they
    /// are "Opponent": the owner chose to stream, not them.
    /// </summary>
    private async Task<string> NameAsync(Guid ownerId, Guid playerId, string name, CancellationToken ct) =>
        playerId == ownerId || await players.GetByIdAsync(playerId, ct) is { FriendsCanSweat: true } ? name : Opponent;

    public const string Opponent = "Opponent";

    private static DateTime LastActivity(Game game) =>
        game.Frames.Max(f => f.CompletedAt) ?? game.WhenPlayed;
}
