using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services;

/// <summary>
/// Implements the full NinetyNine game scoring flow.
/// Delegates state transitions to the <see cref="Game"/> entity and persists via <see cref="IGameRepository"/>.
/// </summary>
public sealed class GameService(
    IGameRepository gameRepository,
    ILogger<GameService> logger,
    IMatchRepository? matchRepository = null)
    : IGameService
{
    public async Task<Game> StartNewGameAsync(
        Guid playerId, Guid venueId, TableSize tableSize,
        bool isEfrenVariant = false, CancellationToken ct = default)
    {
        logger.LogInformation(
            "Starting new game for player {PlayerId} at venue {VenueId} on {TableSize} table (Efren={IsEfren})",
            playerId, venueId, tableSize, isEfrenVariant);

        var game = new Game
        {
            PlayerId = playerId,
            VenueId = venueId,
            TableSize = tableSize,
            WhenPlayed = DateTime.UtcNow,
            IsEfrenVariant = isEfrenVariant
        };

        game.InitializeFrames();

        await gameRepository.CreateAsync(game, ct);
        return game;
    }

    public async Task<Game> RecordFrameAsync(
        Guid gameId, int frameNumber, int breakBonus, int ballCount, string? notes,
        CancellationToken ct = default)
    {
        var game = await GetRequiredGameAsync(gameId, ct);

        if (!game.IsInProgress)
            throw new InvalidOperationException(
                $"Game {gameId} is not in progress (state: {game.GameState}).");

        var frame = game.Frames.FirstOrDefault(f => f.FrameNumber == frameNumber)
            ?? throw new ArgumentException($"Frame {frameNumber} not found in game {gameId}.", nameof(frameNumber));

        if (!frame.IsActive)
            throw new InvalidOperationException(
                $"Frame {frameNumber} is not the active frame (current: {game.CurrentFrameNumber}).");

        logger.LogDebug(
            "Recording frame {FrameNumber} for game {GameId}: breakBonus={BreakBonus}, ballCount={BallCount}",
            frameNumber, gameId, breakBonus, ballCount);

        // CompleteCurrentFrame validates, auto-advances, and auto-finalizes on frame 9
        game.CompleteCurrentFrame(breakBonus, ballCount, notes);

        if (game.IsCompleted)
        {
            logger.LogInformation(
                "Game {GameId} auto-completed after all 9 frames with total score {TotalScore}",
                gameId, game.TotalScore);
        }

        await gameRepository.UpdateAsync(game, ct);
        return game;
    }

    public async Task<Game> ResetFrameAsync(
        Guid gameId, int frameNumber, CancellationToken ct = default)
    {
        var game = await GetRequiredGameAsync(gameId, ct);

        if (!game.IsInProgress)
            throw new InvalidOperationException(
                $"Game {gameId} is not in progress (state: {game.GameState}).");

        var frame = game.Frames.FirstOrDefault(f => f.FrameNumber == frameNumber)
            ?? throw new ArgumentException($"Frame {frameNumber} not found in game {gameId}.", nameof(frameNumber));

        logger.LogInformation("Resetting frame {FrameNumber} in game {GameId}", frameNumber, gameId);

        bool wasActive = frame.IsActive;
        frame.ResetFrame();

        // If we reset the currently active frame, mark it active again
        if (wasActive)
        {
            frame.IsActive = true;
        }
        else if (frame.IsCompleted == false && frameNumber <= game.CurrentFrameNumber)
        {
            // Resetting a previously completed frame — reactivate it and deactivate current
            var currentActive = game.Frames.FirstOrDefault(f => f.IsActive);
            if (currentActive is not null)
            {
                currentActive.IsActive = false;
            }
            frame.IsActive = true;
            game.CurrentFrameNumber = frameNumber;

            // Recalculate running totals for all frames from this point forward
            RecalculateRunningTotals(game, frameNumber);
        }

        await gameRepository.UpdateAsync(game, ct);
        return game;
    }

    public async Task<Game> CompleteGameAsync(Guid gameId, CancellationToken ct = default)
    {
        var game = await GetRequiredGameAsync(gameId, ct);

        if (!game.IsInProgress)
            throw new InvalidOperationException(
                $"Game {gameId} is not in progress (state: {game.GameState}).");

        if (game.CompletedFrames < 9)
            throw new InvalidOperationException(
                $"Cannot complete game {gameId}: only {game.CompletedFrames} of 9 frames are completed.");

        logger.LogInformation("Completing game {GameId} with total score {TotalScore}", gameId, game.TotalScore);

        game.GameState = GameState.Completed;
        game.CompletedAt = DateTime.UtcNow;

        await gameRepository.UpdateAsync(game, ct);
        return game;
    }

    public Task<Game?> GetGameAsync(Guid gameId, CancellationToken ct = default)
        => gameRepository.GetByIdAsync(gameId, ct);

    public async Task<Game> RecordFrameAsync(
        Guid gameId, int frameNumber, FrameEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var game = await GetRequiredGameAsync(gameId, ct);

        if (!game.IsInProgress)
            throw new InvalidOperationException(
                $"Game {gameId} is not in progress (state: {game.GameState}).");

        var frame = game.Frames.FirstOrDefault(f => f.FrameNumber == frameNumber)
            ?? throw new ArgumentException($"Frame {frameNumber} not found in game {gameId}.", nameof(frameNumber));

        if (!frame.IsActive)
            throw new InvalidOperationException(
                $"Frame {frameNumber} is not the active frame (current: {game.CurrentFrameNumber}).");

        game.CompleteCurrentFrame(entry);

        if (game.IsCompleted)
        {
            logger.LogInformation(
                "Game {GameId} auto-completed after all 9 frames with total score {TotalScore}",
                gameId, game.TotalScore);
        }

        await gameRepository.UpdateAsync(game, ct);
        return game;
    }

    public async Task<ServiceResult<Game>> EditFrameAsync(
        Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var game = await gameRepository.GetByIdAsync(gameId, ct);
        if (game is null)
            return ServiceResult<Game>.Fail("GameNotFound", "Game not found.");
        if (game.PlayerId != byPlayerId)
            return ServiceResult<Game>.Fail("NotAuthorized", "You can only edit your own games.");
        if (entry.ProblemFor(game.IsEfrenVariant) is { } problem)
            return ServiceResult<Game>.Fail("InvalidEntry", problem);
        if (await GetMatchForGameAsync(gameId, ct) is not null)
            return ServiceResult<Game>.Fail(
                "GameInMatch", "A frame in a match game can't be changed after it is finished.");

        var frame = game.Frames.FirstOrDefault(f => f.FrameNumber == frameNumber);
        if (frame is null || !frame.IsCompleted)
            return ServiceResult<Game>.Fail("FrameNotCompleted", "Only a finished frame can be edited.");

        game.EditCompletedFrame(frameNumber, entry);
        await gameRepository.UpdateAsync(game, ct);

        logger.LogInformation(
            "Player {PlayerId} edited frame {FrameNumber} of game {GameId}; total is now {TotalScore}",
            byPlayerId, frameNumber, gameId, game.TotalScore);
        return ServiceResult<Game>.Ok(game);
    }

    public async Task<ServiceResult> AbandonGameAsync(Guid gameId, Guid byPlayerId, CancellationToken ct = default)
    {
        var game = await gameRepository.GetByIdAsync(gameId, ct);
        if (game is null)
            return ServiceResult.Fail("GameNotFound", "Game not found.");
        if (game.PlayerId != byPlayerId)
            return ServiceResult.Fail("NotAuthorized", "You can only abandon your own games.");
        if (game.IsCompleted)
            return ServiceResult.Fail("GameCompleted", "A finished game can't be abandoned.");
        // Deleting a game a match still lists would leave the match unable to
        // finish. The match is the thing to abandon.
        if (await GetMatchForGameAsync(gameId, ct) is not null)
            return ServiceResult.Fail("GameInMatch", "This game is part of a match. Abandon the match instead.");

        await gameRepository.DeleteAsync(gameId, ct);
        logger.LogInformation("Player {PlayerId} abandoned game {GameId}", byPlayerId, gameId);
        return ServiceResult.Ok();
    }

    public async Task<IReadOnlyList<Game>> GetInProgressGamesAsync(Guid playerId, CancellationToken ct = default)
    {
        // Recent-first page; an unfinished game older than the last 50 games
        // is not worth surfacing as "resume".
        var recent = await gameRepository.GetByPlayerAsync(playerId, 0, 50, ct);
        var open = recent
            .Where(g => g.IsInProgress)
            .OrderByDescending(g => g.WhenPlayed)
            .ToList();

        // Match games are scored from the match, where the turn rotates;
        // scoring one on the solo screen would desync the match.
        if (matchRepository is not null && open.Count > 0)
        {
            var matches = await matchRepository.GetByGameIdsAsync(open.Select(g => g.GameId).ToList(), ct);
            var inMatch = matches.SelectMany(m => m.GameIds).ToHashSet();
            open.RemoveAll(g => inMatch.Contains(g.GameId));
        }

        return open;
    }

    public async Task<Match?> GetMatchForGameAsync(Guid gameId, CancellationToken ct = default)
    {
        if (matchRepository is null) return null;
        var matches = await matchRepository.GetByGameIdsAsync([gameId], ct);
        return matches.FirstOrDefault();
    }

    public async Task<Game?> GetMostRecentGameAsync(Guid playerId, CancellationToken ct = default)
    {
        var recent = await gameRepository.GetByPlayerAsync(playerId, 0, 5, ct);
        return recent.OrderByDescending(g => g.WhenPlayed).FirstOrDefault();
    }

    private async Task<Game> GetRequiredGameAsync(Guid gameId, CancellationToken ct)
    {
        var game = await gameRepository.GetByIdAsync(gameId, ct);
        if (game is null)
            throw new KeyNotFoundException($"Game {gameId} not found.");
        return game;
    }

    /// <summary>
    /// Recalculates running totals for all completed frames from <paramref name="fromFrameNumber"/> onwards.
    /// </summary>
    private static void RecalculateRunningTotals(Game game, int fromFrameNumber)
    {
        int runningTotal = game.Frames
            .Where(f => f.IsCompleted && f.FrameNumber < fromFrameNumber)
            .OrderByDescending(f => f.FrameNumber)
            .FirstOrDefault()?.RunningTotal ?? 0;

        foreach (var frame in game.Frames
            .Where(f => f.IsCompleted && f.FrameNumber >= fromFrameNumber)
            .OrderBy(f => f.FrameNumber))
        {
            runningTotal += frame.FrameScore;
            frame.RunningTotal = runningTotal;
        }
    }
}
