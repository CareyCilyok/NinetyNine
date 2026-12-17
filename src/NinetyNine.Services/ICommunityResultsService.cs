using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>One side of a finished game: usually one player, or a pair.</summary>
public sealed record ResultSide(IReadOnlyList<(Guid PlayerId, string Name)> Players, int Score, bool Won);

/// <summary>
/// A finished game as a community sees it. It leaves out where it was played
/// and anything the players wrote about it.
/// </summary>
/// <param name="Handicapped">Somebody was given something. What it was stays between the players.</param>
public sealed record CommunityResult(
    DateTime FinishedAt, GameDiscipline Game, TableSize Table, IReadOnlyList<ResultSide> Sides, bool Handicapped);

/// <summary>
/// Games members of a community finished against each other.
///
/// <para>
/// A game is listed only when everyone in it is a member who had agreed
/// before it finished. Never practice, the ghost, drills, a game with a guest,
/// or one that was stopped.
/// </para>
/// </summary>
public interface ICommunityResultsService
{
    const int PageSize = 20;

    /// <summary>The latest results, or null for someone who may not see them, or where they are not shown.</summary>
    Task<IReadOnlyList<CommunityResult>?> ListAsync(Guid viewerId, Guid communityId, CancellationToken ct = default);

    /// <summary>Whether this member's results are shown.</summary>
    Task<bool> IsSharingAsync(Guid playerId, Guid communityId, CancellationToken ct = default);

    /// <summary>Starts or stops showing a member's results. Starting covers games finished from now on.</summary>
    Task<ServiceResult> SetSharingAsync(Guid playerId, Guid communityId, bool share, CancellationToken ct = default);

    /// <summary>
    /// A public community with results, run by the site's owner, where this
    /// player's results are not shown yet. Null when there is none. Only the
    /// site's owner, because anybody can create a community, and this one
    /// is put in front of every player.
    /// </summary>
    Task<(Community Community, bool IsMember)?> FindSuggestionAsync(Guid playerId, CancellationToken ct = default);
}
