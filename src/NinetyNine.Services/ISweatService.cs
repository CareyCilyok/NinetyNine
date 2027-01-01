using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>One player's card in a game being sweated.</summary>
public sealed record SweatCard(Guid PlayerId, string Name, Game Game);

/// <summary>
/// A live game or match as the rail sees it: finished frames only. What the
/// shooter has tapped but not finished never leaves their screen.
/// </summary>
/// <param name="Id">Match id, or game id for a game played alone.</param>
/// <param name="GameId">A game in it, which is what the page's address uses.</param>
/// <param name="Cards">The players' cards, in shooting order.</param>
/// <param name="ShooterId">Who is at the table, or null when it is over.</param>
/// <param name="BestBefore">Alone only: the player's best finished total before this game.</param>
public sealed record SweatView(
    Guid Id, Guid GameId, IReadOnlyList<SweatCard> Cards, Guid? ShooterId, int? BestBefore)
{
    public bool IsOver => ShooterId is null;
    public bool IsMatch => Cards.Count > 1;
    public IReadOnlyCollection<Guid> PlayerIds => [.. Cards.Select(c => c.PlayerId)];

    /// <summary>
    /// The total this game is heading for, once it says something and only
    /// when it is near the player's best. Nobody needs a bad game projected.
    /// </summary>
    public int? Pace
    {
        get
        {
            if (IsMatch || IsOver || BestBefore is not { } best) return null;
            var game = Cards[0].Game;
            if (game.CompletedFrames < 3) return null;
            var pace = (int)Math.Round(game.TotalScore * 9.0 / game.CompletedFrames);
            return pace >= best * 0.9 ? pace : null;
        }
    }
}

/// <summary>
/// A race as the rail sees it. Everything in it has been recorded: a race is
/// scored press by press, so there is nothing half entered to leak.
/// </summary>
/// <param name="View">The session, its racks and the one being played.</param>
/// <param name="Names">Display names of the account holders.</param>
public sealed record SweatRace(SessionView View, IReadOnlyDictionary<Guid, string> Names)
{
    public Guid Id => View.Session.SessionId;
    public bool IsOver => View.ActiveRack is null;
    public IReadOnlyCollection<Guid> PlayerIds => [.. View.Session.PlayerIds];
}

/// <summary>
/// Sweating: watching a friend's game as the scores go up.
///
/// <para>
/// Only a friend of someone playing may sweat a game, and only while everyone
/// playing allows it (<see cref="Player.FriendsCanSweat"/>). A game that may
/// not be sweated looks the same as one that does not exist.
/// </para>
/// </summary>
/// <summary>Who is playing at a table, whoever is asking: for somebody not on its rail yet to ask to join.</summary>
public sealed record TableSeats(Guid TableId, IReadOnlyList<Guid> PlayerIds, bool IsLive);

public interface ISweatService
{
    /// <summary>How long after the last finished frame a game still counts as being played.</summary>
    static readonly TimeSpan LiveFor = TimeSpan.FromHours(3);

    /// <summary>Friends' games on the table now, most recently active first.</summary>
    Task<IReadOnlyList<SweatView>> OnTheTableAsync(Guid viewerId, CancellationToken ct = default);

    /// <summary>One game or match, live or just finished. Fails with <c>NotOnTheTable</c>.</summary>
    Task<ServiceResult<SweatView>> GetAsync(Guid viewerId, Guid gameId, CancellationToken ct = default);

    /// <summary>Friends' races on the table now, most recently active first.</summary>
    Task<IReadOnlyList<SweatRace>> RacesOnTheTableAsync(Guid viewerId, CancellationToken ct = default);

    /// <summary>One race, live or just finished. Fails with <c>NotOnTheTable</c>.</summary>
    Task<ServiceResult<SweatRace>> GetRaceAsync(Guid viewerId, Guid sessionId, CancellationToken ct = default);

    /// <summary>Lets friends sweat a player's games, or stops them.</summary>
    Task SetFriendsCanSweatAsync(Guid playerId, bool allowed, CancellationToken ct = default);

    /// <summary>
    /// The rail id and players of a 99 game (any game of a match) or a set, with no viewer check: it says only who is
    /// playing and whether it is still on the table, which "ask to join the rail" needs. Null for a missing or
    /// abandoned one.
    /// </summary>
    Task<TableSeats?> SeatsAsync(Guid gameOrSessionId, bool isSet, CancellationToken ct = default);
}
