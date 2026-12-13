using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>
/// Orchestrates the lifecycle of a NinetyNine game, from creation through frame scoring to completion.
/// </summary>
public interface IGameService
{
    /// <summary>Starts a new game for the given player at the specified venue.</summary>
    /// <param name="isEfrenVariant">
    /// True if the game should be scored under "Efren" variant rules
    /// (no ball-in-hand placement after the break). Defaults to false.
    /// </param>
    Task<Game> StartNewGameAsync(Guid playerId, Guid venueId, TableSize tableSize, bool isEfrenVariant = false, CancellationToken ct = default);

    /// <summary>Records a completed frame score and advances the game state.</summary>
    Task<Game> RecordFrameAsync(Guid gameId, int frameNumber, int breakBonus, int ballCount, string? notes, CancellationToken ct = default);

    /// <summary>Resets a specific frame back to its initial state (e.g. to correct an entry error).</summary>
    Task<Game> ResetFrameAsync(Guid gameId, int frameNumber, CancellationToken ct = default);

    /// <summary>Finalizes the game after all 9 frames are complete.</summary>
    Task<Game> CompleteGameAsync(Guid gameId, CancellationToken ct = default);

    /// <summary>Retrieves a game by ID, or null if not found.</summary>
    Task<Game?> GetGameAsync(Guid gameId, CancellationToken ct = default);

    /// <summary>
    /// Records the active frame from a table-side <see cref="FrameEntry"/>,
    /// storing the ball set and break-scratch flag with the points.
    /// </summary>
    Task<Game> RecordFrameAsync(Guid gameId, int frameNumber, FrameEntry entry, CancellationToken ct = default);

    /// <summary>
    /// Rewrites a completed frame of the player's own game (in progress or
    /// completed) and recomputes running totals. Error codes:
    /// <c>GameNotFound</c>, <c>NotAuthorized</c>, <c>FrameNotCompleted</c>,
    /// <c>InvalidEntry</c>, <c>GameInMatch</c> (a match's result is derived from
    /// its games' totals, so they are not rewritten after the fact).
    /// </summary>
    Task<ServiceResult<Game>> EditFrameAsync(Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId, CancellationToken ct = default);

    /// <summary>
    /// Deletes the player's own unfinished game. A completed game is history
    /// and is not deleted here, and a match game is ended by abandoning the
    /// match. Error codes: <c>GameNotFound</c>, <c>NotAuthorized</c>,
    /// <c>GameCompleted</c>, <c>GameInMatch</c>.
    /// </summary>
    Task<ServiceResult> AbandonGameAsync(Guid gameId, Guid byPlayerId, CancellationToken ct = default);

    /// <summary>
    /// The match a game belongs to, or <c>null</c> for a solo game.
    /// </summary>
    Task<Match?> GetMatchForGameAsync(Guid gameId, CancellationToken ct = default);

    /// <summary>The player's unfinished SOLO games, most recently started first. Games that belong to a match are resumed from the match.</summary>
    Task<IReadOnlyList<Game>> GetInProgressGamesAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>The player's most recently started game of any state, or <c>null</c>.</summary>
    Task<Game?> GetMostRecentGameAsync(Guid playerId, CancellationToken ct = default);
}
