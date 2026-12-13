using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services;

public sealed class MatchService(
    IMatchRepository matches,
    IGameRepository games,
    IGameService gameService,
    ILogger<MatchService> logger) : IMatchService
{
    public async Task<ServiceResult<Match>> CreateMatchAsync(
        Guid creatorPlayerId,
        Guid opponentPlayerId,
        Guid venueId,
        TableSize tableSize,
        MatchFormat format,
        int target,
        BreakMethod breakMethod,
        int? tableNumber = null,
        string? stakes = null,
        CancellationToken ct = default)
    {
        if (creatorPlayerId == opponentPlayerId)
            return ServiceResult<Match>.Fail(
                "SelfMatch", "You cannot start a match against yourself.");

        if (format == MatchFormat.Single && target != 1)
            return ServiceResult<Match>.Fail(
                "InvalidTarget", "Single-game matches must have target 1.");

        if (format != MatchFormat.Single && target < 2)
            return ServiceResult<Match>.Fail(
                "InvalidTarget", "Race-to and best-of matches must have target at least 2.");

        var match = new Match
        {
            Format = format,
            Target = target,
            PlayerIds = [creatorPlayerId, opponentPlayerId],
            BreakMethod = breakMethod,
            TableNumber = tableNumber,
            Stakes = string.IsNullOrWhiteSpace(stakes) ? null : stakes.Trim(),
            VenueId = venueId,
            Status = MatchStatus.InProgress,
        };

        // Create the first game for the creator (seat 0 breaks first).
        var firstGame = await gameService.StartNewGameAsync(
            creatorPlayerId, venueId, tableSize, ct: ct);
        match.GameIds.Add(firstGame.GameId);

        await matches.CreateAsync(match, ct);

        logger.LogInformation(
            "Match {MatchId} created: {Format} to {Target}, players {P1} vs {P2}, first game {GameId}",
            match.MatchId, format, target, creatorPlayerId, opponentPlayerId, firstGame.GameId);

        return ServiceResult<Match>.Ok(match);
    }

    public async Task<MatchDetail?> GetMatchDetailAsync(
        Guid matchId, CancellationToken ct = default)
    {
        var match = await matches.GetByIdAsync(matchId, ct);
        if (match is null) return null;

        var gameList = new List<Game>(match.GameIds.Count);
        foreach (var gameId in match.GameIds)
        {
            var game = await games.GetByIdAsync(gameId, ct);
            if (game is not null) gameList.Add(game);
        }

        return new MatchDetail(match, gameList.AsReadOnly());
    }

    public async Task<ServiceResult<Match>> OnGameCompletedAsync(
        Guid matchId, Guid completedGameId, CancellationToken ct = default)
    {
        var match = await matches.GetByIdAsync(matchId, ct);
        if (match is null)
            return ServiceResult<Match>.Fail("MatchNotFound", "Match not found.");

        if (match.Status != MatchStatus.InProgress)
            return ServiceResult<Match>.Fail(
                "MatchNotInProgress", "This match is not in progress.");

        // Load the constituent games in play order — TallySequentialWins
        // depends on that order to pair them into rounds.
        var gamesInOrder = new List<Game>(match.GameIds.Count);
        foreach (var gameId in match.GameIds)
        {
            var game = await games.GetByIdAsync(gameId, ct);
            if (game is not null) gamesInOrder.Add(game);
        }

        var wins = TallySequentialWins(match, gamesInOrder);

        var winsNeeded = WinsRequired(match);
        var leader = wins.OrderByDescending(kv => kv.Value).First();

        if (leader.Value >= winsNeeded)
        {
            // Match won.
            match.Status = MatchStatus.Completed;
            match.WinnerPlayerId = leader.Key;
            match.CompletedAt = DateTime.UtcNow;
            await matches.UpdateAsync(match, ct);

            logger.LogInformation(
                "Match {MatchId} completed: winner {WinnerId} ({Wins}/{Needed})",
                matchId, leader.Key, leader.Value, winsNeeded);

            return ServiceResult<Match>.Ok(match);
        }

        // Determine who breaks the next game. Default: alternate.
        // For PreviousLoserBreaks mode (standard head-to-head alt break),
        // the loser of the just-completed game breaks next.
        var completedGame = await games.GetByIdAsync(completedGameId, ct);
        if (completedGame is null)
            return ServiceResult<Match>.Fail(
                "GameNotFound", "Completed game not found.");

        Guid nextBreakerId;
        if (match.BreakMethod == BreakMethod.PreviousLoserBreaks)
        {
            // The loser of the last DECIDED round breaks next.
            //
            // This previously read "whoever does not own the completed game",
            // which silently assumed the game's owner had won it. A Game's
            // PlayerId is its breaker, not its winner, so that handed the
            // break to the wrong player whenever the breaker lost — and to an
            // arbitrary player mid-round, when only one of the two runs was in.
            var loserId = LastDecidedRoundLoser(match, gamesInOrder);

            // No decided round yet (first round still in progress, or it was
            // tied): fall back to alternating so play can continue.
            nextBreakerId = loserId
                ?? match.PlayerIds.FirstOrDefault(p => p != completedGame.PlayerId);

            if (nextBreakerId == Guid.Empty)
                nextBreakerId = match.PlayerIds[0];
        }
        else
        {
            // Alternate: whoever didn't break the previous game breaks next.
            var previousBreakerId = completedGame.PlayerId;
            nextBreakerId = match.PlayerIds.FirstOrDefault(p => p != previousBreakerId);
            if (nextBreakerId == Guid.Empty)
                nextBreakerId = match.PlayerIds[0];
        }

        // Create the next game using the completed game's venue + table size.
        var nextGame = await gameService.StartNewGameAsync(
            nextBreakerId, completedGame.VenueId, completedGame.TableSize, ct: ct);
        match.GameIds.Add(nextGame.GameId);
        await matches.UpdateAsync(match, ct);

        logger.LogInformation(
            "Match {MatchId}: game {GameId} completed, next game {NextGameId} ({Breaker} breaks)",
            matchId, completedGameId, nextGame.GameId, nextBreakerId);

        return ServiceResult<Match>.Ok(match);
    }

    public async Task<ServiceResult> AbandonMatchAsync(
        Guid matchId, Guid byPlayerId, CancellationToken ct = default)
    {
        var match = await matches.GetByIdAsync(matchId, ct);
        if (match is null)
            return ServiceResult.Fail("MatchNotFound", "Match not found.");

        if (!match.PlayerIds.Contains(byPlayerId))
            return ServiceResult.Fail(
                "NotAuthorized", "Only match participants can abandon a match.");

        if (match.Status != MatchStatus.InProgress && match.Status != MatchStatus.Created)
            return ServiceResult.Fail(
                "MatchNotActive", "This match is not active.");

        match.Status = MatchStatus.Abandoned;
        match.CompletedAt = DateTime.UtcNow;
        await matches.UpdateAsync(match, ct);

        logger.LogInformation("Match {MatchId} abandoned by {PlayerId}", matchId, byPlayerId);
        return ServiceResult.Ok();
    }

    public Task<IReadOnlyList<Match>> ListForPlayerAsync(
        Guid playerId, MatchStatus? status = null,
        int skip = 0, int limit = 20, CancellationToken ct = default)
        => matches.ListForPlayerAsync(playerId, status, skip, limit, ct);

    // ── Concurrent (multi-player, alternating-innings) matches ───────────────

    /// <summary>
    /// Minimum players for a concurrent match. v0.9.2 lowered this from
    /// 2 to 1 to allow solo matches — a 1-player match is just the
    /// player's own 9-frame game, recorded through the unified match
    /// flow (see CLAUDE.md: there's one workflow for all play).
    /// </summary>
    public const int ConcurrentMinPlayers = 1;
    public const int ConcurrentMaxPlayers = 4;

    public async Task<ServiceResult<Match>> CreateConcurrentMatchAsync(
        Guid creatorPlayerId,
        IReadOnlyList<ConcurrentMatchPlayerSetup> players,
        Guid venueId,
        TableSize tableSize,
        BreakMethod breakMethod,
        int? tableNumber = null,
        string? stakes = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(players);

        if (players.Count < ConcurrentMinPlayers || players.Count > ConcurrentMaxPlayers)
            return ServiceResult<Match>.Fail(
                "InvalidPlayerCount",
                $"Concurrent matches require {ConcurrentMinPlayers}–{ConcurrentMaxPlayers} players.");

        var distinctPlayerIds = players.Select(p => p.PlayerId).Distinct().Count();
        if (distinctPlayerIds != players.Count)
            return ServiceResult<Match>.Fail(
                "DuplicatePlayer", "A concurrent match cannot have the same player in more than one seat.");

        if (!players.Any(p => p.PlayerId == creatorPlayerId))
            return ServiceResult<Match>.Fail(
                "CreatorNotInMatch", "The match creator must be one of the participating players.");

        var match = new Match
        {
            Rotation = MatchRotation.Concurrent,
            // Concurrent matches have a fixed shape (9 frames per player); the
            // Format/Target fields don't drive a win count for them but we
            // record sensible defaults so the persisted document is sane.
            Format = MatchFormat.Single,
            Target = 1,
            PlayerIds = players.Select(p => p.PlayerId).ToList(),
            CurrentPlayerSeat = 0,
            BreakMethod = breakMethod,
            TableNumber = tableNumber,
            Stakes = string.IsNullOrWhiteSpace(stakes) ? null : stakes.Trim(),
            VenueId = venueId,
            Status = MatchStatus.InProgress,
        };

        // Start a complete 9-frame Game for every player up front. All games
        // begin in the InProgress state with frame 1 active; rotation gating
        // happens at the match level via CurrentPlayerSeat.
        foreach (var setup in players)
        {
            var game = await gameService.StartNewGameAsync(
                setup.PlayerId, venueId, tableSize, setup.IsEfrenVariant, ct);
            match.GameIds.Add(game.GameId);
        }

        await matches.CreateAsync(match, ct);

        logger.LogInformation(
            "Concurrent match {MatchId} created: {PlayerCount} players, venue {VenueId}, {GameCount} games",
            match.MatchId, players.Count, venueId, match.GameIds.Count);

        return ServiceResult<Match>.Ok(match);
    }

    public async Task<ServiceResult<Match>> FinishInningAsync(
        Guid matchId, CancellationToken ct = default)
    {
        var match = await matches.GetByIdAsync(matchId, ct);
        if (match is null)
            return ServiceResult<Match>.Fail("MatchNotFound", "Match not found.");

        if (match.Rotation != MatchRotation.Concurrent)
            return ServiceResult<Match>.Fail(
                "WrongMatchRotation",
                "FinishInning is only valid for Concurrent matches; Sequential matches finalize on game completion.");

        if (match.Status != MatchStatus.InProgress)
            return ServiceResult<Match>.Fail(
                "MatchNotInProgress", "This match is not in progress.");

        // Reload all constituent games to evaluate completion + tie-breakers.
        var allGames = new List<Game>(match.GameIds.Count);
        foreach (var gameId in match.GameIds)
        {
            var game = await games.GetByIdAsync(gameId, ct);
            if (game is null)
                return ServiceResult<Match>.Fail(
                    "GameNotFound", $"Constituent game {gameId} not found.");
            allGames.Add(game);
        }

        // If every player's Game is complete the match is over — compute the
        // winner. Every-game-complete is the only end-of-match signal for
        // Concurrent matches; CurrentPlayerSeat doesn't gate completion
        // because the seat may not land on 0 when the last frame finishes.
        if (allGames.All(g => g.GameState == GameState.Completed))
        {
            var winnerId = SelectConcurrentWinner(allGames);
            match.Status = MatchStatus.Completed;
            match.WinnerPlayerId = winnerId;
            match.CompletedAt = DateTime.UtcNow;
            await matches.UpdateAsync(match, ct);

            logger.LogInformation(
                "Concurrent match {MatchId} completed: winner {WinnerId} (final scores: {Scores})",
                matchId, winnerId,
                string.Join(", ", allGames.Select(g => $"{g.PlayerId}={g.TotalScore}")));

            return ServiceResult<Match>.Ok(match);
        }

        // Otherwise rotate to the next seat that still has frames left to play.
        // Skipping fully-completed seats keeps the rotation honest when one
        // player finishes their nine frames before the others (their Game is
        // Completed but the match continues).
        var seatCount = match.PlayerIds.Count;
        for (int step = 1; step <= seatCount; step++)
        {
            var candidateSeat = (match.CurrentPlayerSeat + step) % seatCount;
            var candidatePlayerId = match.PlayerIds[candidateSeat];
            var candidateGame = allGames.FirstOrDefault(g => g.PlayerId == candidatePlayerId);
            if (candidateGame is not null && candidateGame.GameState != GameState.Completed)
            {
                match.CurrentPlayerSeat = candidateSeat;
                await matches.UpdateAsync(match, ct);

                logger.LogDebug(
                    "Concurrent match {MatchId}: inning advanced to seat {Seat} (player {PlayerId}, frame {Frame})",
                    matchId, candidateSeat, candidatePlayerId, candidateGame.CurrentFrameNumber);

                return ServiceResult<Match>.Ok(match);
            }
        }

        // Defensive: if no seat has remaining frames but not every game is
        // Completed, the data is inconsistent. Fail loudly rather than spin.
        return ServiceResult<Match>.Fail(
            "RotationStalled",
            "No seat has remaining frames, but the match is not yet complete. " +
            "This indicates a corrupted Match/Game state.");
    }

    // ── Alternating innings: record / undo / edit ───────────────────────────

    /// <summary>
    /// The seat that shoots next in an alternating-innings match, or
    /// <c>null</c> when every card is complete. In strict rotation this is a
    /// pure function of the games — the unfinished card with the lowest
    /// (current frame, seat) — so it is derived, never trusted from
    /// <see cref="Match.CurrentPlayerSeat"/>, which is kept only as a cache.
    /// </summary>
    public static int? ActiveSeat(Match match, IReadOnlyList<Game> games)
    {
        int? best = null;
        var bestFrame = int.MaxValue;

        for (int seat = 0; seat < match.PlayerIds.Count; seat++)
        {
            var game = GameForSeat(match, games, seat);
            if (game is null || game.IsCompleted) continue;
            if (game.CurrentFrameNumber < bestFrame)
            {
                bestFrame = game.CurrentFrameNumber;
                best = seat;
            }
        }

        return best;
    }

    private static Game? GameForSeat(Match match, IReadOnlyList<Game> games, int seat) =>
        seat >= 0 && seat < match.PlayerIds.Count
            ? games.FirstOrDefault(g => g.PlayerId == match.PlayerIds[seat])
            : null;

    /// <summary>Loads a concurrent match and its games for a caller who must be one of its players.</summary>
    private async Task<(Match? Match, List<Game> Games, ServiceResult? Error)> LoadForPlayerAsync(
        Guid matchId, Guid byPlayerId, CancellationToken ct)
    {
        var match = await matches.GetByIdAsync(matchId, ct);
        if (match is null)
            return (null, [], ServiceResult.Fail("MatchNotFound", "Match not found."));
        if (!match.PlayerIds.Contains(byPlayerId))
            return (null, [], ServiceResult.Fail("NotAuthorized", "Only a player in this match can score it."));
        if (match.Rotation != MatchRotation.Concurrent)
            return (null, [], ServiceResult.Fail("WrongMatchRotation", "This is not an alternating-innings match."));

        var all = new List<Game>(match.GameIds.Count);
        foreach (var gameId in match.GameIds)
        {
            var game = await games.GetByIdAsync(gameId, ct);
            if (game is null)
                return (null, [], ServiceResult.Fail("GameNotFound", $"Constituent game {gameId} not found."));
            all.Add(game);
        }

        return (match, all, null);
    }

    /// <summary>Brings the match's status, winner and cached seat into line with its games.</summary>
    private static void SyncMatchToGames(Match match, IReadOnlyList<Game> all)
    {
        if (all.Count > 0 && all.All(g => g.IsCompleted))
        {
            match.Status = MatchStatus.Completed;
            match.WinnerPlayerId = SelectConcurrentWinner(all);
            match.CompletedAt ??= DateTime.UtcNow;
            return;
        }

        match.Status = MatchStatus.InProgress;
        match.WinnerPlayerId = null;
        match.CompletedAt = null;
        match.CurrentPlayerSeat = ActiveSeat(match, all) ?? 0;
    }

    public async Task<ServiceResult<MatchDetail>> RecordInningAsync(
        Guid matchId, Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var (match, all, error) = await LoadForPlayerAsync(matchId, byPlayerId, ct);
        if (error is not null)
            return ServiceResult<MatchDetail>.Fail(error.ErrorCode!, error.ErrorMessage!);

        if (match!.Status != MatchStatus.InProgress)
            return ServiceResult<MatchDetail>.Fail("MatchNotInProgress", "This match is not in progress.");

        var seat = ActiveSeat(match, all);
        var game = seat is null ? null : GameForSeat(match, all, seat.Value);
        if (game is null || game.GameId != gameId || game.CurrentFrameNumber != frameNumber)
            return ServiceResult<MatchDetail>.Fail(
                "StaleTurn", "The match has moved on. Reload to see whose turn it is.");

        if (entry.ProblemFor(game.IsEfrenVariant) is { } problem)
            return ServiceResult<MatchDetail>.Fail("InvalidEntry", problem);

        game.CompleteCurrentFrame(entry);
        await games.UpdateAsync(game, ct);

        // The game write is the source of truth. If the match write below
        // fails, the next load still derives the right shooter from the games.
        SyncMatchToGames(match, all);
        await matches.UpdateAsync(match, ct);

        logger.LogDebug(
            "Match {MatchId}: player {PlayerId} frame {Frame} recorded ({Points}) by {By}",
            matchId, game.PlayerId, frameNumber, entry.Points, byPlayerId);

        if (match.Status == MatchStatus.Completed)
        {
            logger.LogInformation(
                "Concurrent match {MatchId} completed: winner {WinnerId}", matchId, match.WinnerPlayerId);
        }

        return ServiceResult<MatchDetail>.Ok(new MatchDetail(match, all.AsReadOnly()));
    }

    public async Task<ServiceResult<InningUndo>> UndoInningAsync(
        Guid matchId, Guid byPlayerId, CancellationToken ct = default)
    {
        var (match, all, error) = await LoadForPlayerAsync(matchId, byPlayerId, ct);
        if (error is not null)
            return ServiceResult<InningUndo>.Fail(error.ErrorCode!, error.ErrorMessage!);

        if (match!.Status is not (MatchStatus.InProgress or MatchStatus.Completed))
            return ServiceResult<InningUndo>.Fail("MatchNotActive", "This match can no longer be changed.");

        // The last inning recorded is the completed frame with the highest
        // (frame number, seat): rotation fills frames in exactly that order.
        Game? target = null;
        var targetFrame = 0;
        for (int seat = 0; seat < match.PlayerIds.Count; seat++)
        {
            var game = GameForSeat(match, all, seat);
            var last = game?.Frames.Where(f => f.IsCompleted).Select(f => f.FrameNumber).DefaultIfEmpty(0).Max() ?? 0;
            if (last > 0 && last >= targetFrame)
            {
                target = game;
                targetFrame = last;
            }
        }

        if (target is null)
            return ServiceResult<InningUndo>.Fail("NothingToUndo", "No inning has been recorded yet.");

        var entry = target.ReopenLastCompletedFrame();
        await games.UpdateAsync(target, ct);

        SyncMatchToGames(match, all);
        await matches.UpdateAsync(match, ct);

        logger.LogInformation(
            "Match {MatchId}: player {PlayerId} frame {Frame} reopened by {By}",
            matchId, target.PlayerId, targetFrame, byPlayerId);

        return ServiceResult<InningUndo>.Ok(
            new InningUndo(new MatchDetail(match, all.AsReadOnly()), target.GameId, targetFrame, entry));
    }

    public async Task<ServiceResult<MatchDetail>> EditInningAsync(
        Guid matchId, Guid gameId, int frameNumber, FrameEntry entry, Guid byPlayerId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var (match, all, error) = await LoadForPlayerAsync(matchId, byPlayerId, ct);
        if (error is not null)
            return ServiceResult<MatchDetail>.Fail(error.ErrorCode!, error.ErrorMessage!);

        if (match!.Status is not (MatchStatus.InProgress or MatchStatus.Completed))
            return ServiceResult<MatchDetail>.Fail("MatchNotActive", "This match can no longer be changed.");

        var game = all.FirstOrDefault(g => g.GameId == gameId);
        if (game is null)
            return ServiceResult<MatchDetail>.Fail("GameNotInMatch", "That card is not part of this match.");

        var frame = game.Frames.FirstOrDefault(f => f.FrameNumber == frameNumber);
        if (frame is null || !frame.IsCompleted)
            return ServiceResult<MatchDetail>.Fail("FrameNotCompleted", "Only a finished frame can be edited.");

        if (entry.ProblemFor(game.IsEfrenVariant) is { } problem)
            return ServiceResult<MatchDetail>.Fail("InvalidEntry", problem);

        game.EditCompletedFrame(frameNumber, entry);
        await games.UpdateAsync(game, ct);

        // A changed total can change the result of a finished match.
        SyncMatchToGames(match, all);
        await matches.UpdateAsync(match, ct);

        logger.LogInformation(
            "Match {MatchId}: player {PlayerId} frame {Frame} edited to {Points} by {By}",
            matchId, game.PlayerId, frameNumber, entry.Points, byPlayerId);

        return ServiceResult<MatchDetail>.Ok(new MatchDetail(match, all.AsReadOnly()));
    }

    /// <summary>
    /// Selects the winner of a completed concurrent match.
    /// Primary: highest <see cref="Game.TotalScore"/>.
    /// Tie-break 1: most <see cref="Game.PerfectFrames"/> (frames scoring 11).
    /// Tie-break 2: earliest <see cref="Game.CompletedAt"/> — the player who
    /// finished their nine frames first wins among otherwise-tied scores.
    /// </summary>
    internal static Guid SelectConcurrentWinner(IReadOnlyList<Game> games)
    {
        if (games.Count == 0)
            throw new InvalidOperationException("Cannot select a winner from an empty game list.");

        // DateTime.MaxValue puts any null CompletedAt at the back of the
        // tie-break order (a Completed game without CompletedAt is malformed,
        // but we don't want to crash on it).
        return games
            .OrderByDescending(g => g.TotalScore)
            .ThenByDescending(g => g.PerfectFrames)
            .ThenBy(g => g.CompletedAt ?? DateTime.MaxValue)
            .First()
            .PlayerId;
    }

    /// <summary>
    /// Computes how many game wins are needed to win the match.
    /// Single: 1. RaceTo: Target. BestOf: ⌈Target/2⌉ (first to majority).
    /// </summary>
    private static int WinsRequired(Match match) => match.Format switch
    {
        MatchFormat.Single => 1,
        MatchFormat.RaceTo => match.Target,
        MatchFormat.BestOf => (match.Target / 2) + 1,
        _ => 1,
    };

    // ── Sequential round scoring ─────────────────────────────────────────────

    /// <summary>
    /// Tallies ROUND wins for a <see cref="MatchRotation.Sequential"/> match.
    ///
    /// <para>
    /// In NinetyNine a <see cref="Game"/> is one player's own nine frames —
    /// there is no shared rack — and <see cref="Game.PlayerId"/> is the
    /// player who shot it, not the player who won. A head-to-head round is
    /// therefore a PAIR of games, one each, decided by the higher
    /// <see cref="Game.TotalScore"/>. Games are paired positionally from
    /// <see cref="Match.GameIds"/>: (0,1), (2,3), and so on.
    /// </para>
    ///
    /// <para>
    /// This replaces a tally that incremented on <c>game.PlayerId</c> for
    /// every completed game, which counted games PLAYED rather than won.
    /// Because breaks strictly alternate, that made a race-to-N always
    /// resolve in favour of whoever broke first, whatever the scores. The
    /// path had no UI and so no user ever hit it.
    /// </para>
    ///
    /// <para>
    /// A round with equal totals is a push: neither player banks it and play
    /// continues into the next round. An incomplete round (either game still
    /// in progress) counts for nobody yet.
    /// </para>
    /// </summary>
    /// <param name="match">The match whose players form the tally keys.</param>
    /// <param name="gamesInOrder">
    /// Constituent games in <see cref="Match.GameIds"/> order. Order is
    /// load-bearing — it determines the pairing.
    /// </param>
    public static IReadOnlyDictionary<Guid, int> TallySequentialWins(
        Match match, IReadOnlyList<Game> gamesInOrder)
    {
        var wins = new Dictionary<Guid, int>();
        foreach (var playerId in match.PlayerIds)
            wins[playerId] = 0;

        foreach (var (first, second) in CompletedRounds(gamesInOrder))
        {
            if (first.TotalScore == second.TotalScore)
                continue;   // push — replayed, banked by neither

            var winnerId = first.TotalScore > second.TotalScore
                ? first.PlayerId
                : second.PlayerId;

            if (wins.ContainsKey(winnerId))
                wins[winnerId]++;
        }

        return wins;
    }

    /// <summary>
    /// The player who lost the most recent decided round, or null when no
    /// round has been decided yet (none complete, or every one a push).
    /// </summary>
    private static Guid? LastDecidedRoundLoser(
        Match match, IReadOnlyList<Game> gamesInOrder)
    {
        Guid? loser = null;

        foreach (var (first, second) in CompletedRounds(gamesInOrder))
        {
            if (first.TotalScore == second.TotalScore)
                continue;

            loser = first.TotalScore > second.TotalScore
                ? second.PlayerId
                : first.PlayerId;
        }

        return loser is not null && match.PlayerIds.Contains(loser.Value)
            ? loser
            : null;
    }

    /// <summary>
    /// Consecutive game pairs where both games have finished, in play order.
    /// </summary>
    private static IEnumerable<(Game First, Game Second)> CompletedRounds(
        IReadOnlyList<Game> gamesInOrder)
    {
        for (int i = 0; i + 1 < gamesInOrder.Count; i += 2)
        {
            var first = gamesInOrder[i];
            var second = gamesInOrder[i + 1];

            if (first.GameState != GameState.Completed ||
                second.GameState != GameState.Completed)
            {
                continue;
            }

            yield return (first, second);
        }
    }
}
