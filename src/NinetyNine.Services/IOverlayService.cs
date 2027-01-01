namespace NinetyNine.Services;

/// <summary>
/// What a player's score footer shows: their live 99 game or match, or their live set, as the rail sees it.
/// Both are null when nothing has been played for <see cref="ISweatService.LiveFor"/>.
/// </summary>
public sealed record OverlayScore(SweatView? Game, SweatRace? Set)
{
    public static readonly OverlayScore Nothing = new(null, null);
}

/// <summary>
/// The score footer a player adds to their streaming app (OBS, or a phone app that takes a web page as an overlay).
///
/// <para>
/// It is reached by a secret address, because a streaming app cannot sign in. The address shows only the score of what
/// its owner is playing, the way the rail sees it: finished frames only, never where it is being played. The owner can
/// renew it, which stops the old one, or remove it. The owner is in every game it shows, so their own agreement to
/// stream is what lets it show the others' names and scores; <see cref="Model.Player.FriendsCanSweat"/> is about friends
/// on the site, not about this.
/// </para>
/// </summary>
public interface IOverlayService
{
    /// <summary>The player's footer address token, or null when they have none.</summary>
    Task<string?> TokenAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>Gives the player a new address, which replaces any they had.</summary>
    Task<string> RenewAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>Takes the player's address away: it shows nothing from now on.</summary>
    Task RemoveAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>The owner of an address, or null when it is not one. Deleted accounts have none.</summary>
    Task<Guid?> OwnerAsync(string token, CancellationToken ct = default);

    /// <summary>What the footer of this owner shows now.</summary>
    Task<OverlayScore> ScoreAsync(Guid ownerId, CancellationToken ct = default);
}
