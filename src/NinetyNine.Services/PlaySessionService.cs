using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services;

/// <inheritdoc cref="IPlaySessionService"/>
public sealed class PlaySessionService(
    IPlaySessionRepository sessions,
    IRackRepository racks,
    IFriendService friends,
    ILogger<PlaySessionService> logger) : IPlaySessionService
{
    private const int MaxGuestName = 40;
    public const int MaxNote = 300;

    /// <summary>How many sessions the results by table size look back over.</summary>
    private const int RecordWindow = 500;

    public async Task<ServiceResult<SessionView>> StartAsync(
        Guid callerId, StartSessionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RuleSet.Find(request.Discipline) is not { } rules)
            return Fail("GameNotSupported", "This game cannot be scored here yet.");

        var theirTarget = request.OpponentTarget ?? request.MyTarget;
        Seat? opponent = null;
        switch (request.Opponent)
        {
            case OpponentKind.Ghost:
                opponent = new Seat { IsGhost = true };
                break;

            case OpponentKind.Friend:
                // A session shows up in both players' histories, so it takes
                // a friend and not just any account.
                if (request.FriendId is not { } friendId || !await friends.AreFriendsAsync(callerId, friendId, ct))
                    return Fail("NotAFriend", "Pick someone from your friends.");
                opponent = new Seat { Players = [new SeatPlayer { PlayerId = friendId }] };
                break;

            case OpponentKind.Guest:
                var name = request.GuestName?.Trim() ?? "";
                if (name.Length is 0 or > MaxGuestName)
                    return Fail("BadPlayer", $"Give your opponent a name of up to {MaxGuestName} characters.");
                opponent = new Seat { Players = [new SeatPlayer { GuestName = name }] };
                break;
        }

        var note = FeedbackService.Clean(request.HandicapNote);
        if (note.Length > MaxNote) return NoteTooLong();

        var me = Seated(new Seat { Players = [new SeatPlayer { PlayerId = callerId }] },
            request.MyTarget, request.MyRackTarget, request.MyHandicap);
        if (opponent is not null)
            opponent = Seated(opponent, theirTarget, request.OpponentRackTarget, request.OpponentHandicap);
        var session = new PlaySession
        {
            VenueId = request.VenueId,
            Table = request.Table,
            Options = request.Options ?? rules.DefaultOptions,
            Format = request.Format,
            HandicapNote = note.Length == 0 ? null : note,
            Seats = opponent is null ? [me] : [me, opponent],
            Parts =
            [
                new SessionPart
                {
                    Discipline = request.Discipline,
                    FirstBreakingSeat = request.OpponentBreaksFirst
                        && request.Opponent is (OpponentKind.Friend or OpponentKind.Guest) ? 1 : 0,
                },
            ],
        };
        if (session.Validate() is { } problem) return Fail(problem.Code, problem.Message);

        // Where balls are counted one each, the two targets may add up to one
        // more than the rack holds. Beyond that the table can be cleared with
        // nobody there. One Pocket allows it by spotting the extra balls of the
        // player who needs more; no such rule was found for banks.
        if (!rules.NumbersMatter && rules.DefaultRackTarget is { } usual && session.Seats.Count == 2)
        {
            var needed = session.Seats.Select(s => s.RackTarget ?? usual).ToList();
            if (needed.Max() > rules.BallsRacked)
                return Fail("HandicapTooHigh", $"There are only {rules.BallsRacked} balls in this game.");
            if (needed.Sum() > rules.BallsRacked + 1
                && (request.Discipline != GameDiscipline.OnePocket || needed[0] == needed[1]))
                return Fail("HandicapTooHigh",
                    $"The balls you both need can add up to {rules.BallsRacked + 1} at most here.");
        }

        // Rotation to 61 settles one point short each by the last ball, as at
        // 60-60, so its targets may add up to two more than the rack is worth.
        if (rules.NumbersMatter && rules.DefaultRackTarget is { } points && session.Seats.Count == 2)
        {
            var needed = session.Seats.Select(s => s.RackTarget ?? points).ToList();
            if (needed.Max() > rules.RackValue || needed.Sum() > rules.RackValue + 2)
                return Fail("HandicapTooHigh",
                    $"The points you both need can add up to {rules.RackValue + 2} at most here.");
        }

        await sessions.CreateAsync(session, ct);
        logger.LogInformation("Player {PlayerId} started {Discipline} session {SessionId}",
            callerId, request.Discipline, session.SessionId);
        return await AdvanceAsync(session, ct);
    }

    public async Task<ServiceResult<SessionView>> GetAsync(
        Guid callerId, Guid sessionId, CancellationToken ct = default) =>
        await FindAsync(callerId, sessionId, ct) is { } session
            ? await AdvanceAsync(session, ct)
            : NotFound();

    public async Task<ServiceResult<SessionView>> RecordAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, TableEvent tableEvent,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tableEvent);
        if (await FindAsync(callerId, sessionId, ct) is not { } session) return NotFound();

        var all = await racks.GetBySessionAsync(sessionId, ct);
        var rack = all.FirstOrDefault(r => !r.IsComplete);
        if (session.Status != SessionStatus.InProgress || rack is null
            || rack.RackId != rackId || rack.Version != rackVersion)
            return MovedOn();

        // The server's clock, whatever the caller sent.
        var replay = RackEngine.Record(
            rack, SetupFor(session, rack, all), tableEvent with { At = DateTime.UtcNow });
        if (replay.Problem is { } problem) return Fail(problem.Code, problem.Message);

        return await racks.TryUpdateAsync(rack, ct) ? await AdvanceAsync(session, ct) : MovedOn();
    }

    public async Task<ServiceResult<SessionView>> UndoAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } session) return NotFound();
        if (session.Status == SessionStatus.Abandoned) return MovedOn();

        var all = await racks.GetBySessionAsync(sessionId, ct);
        var current = all.FirstOrDefault(r => !r.IsComplete) ?? all.LastOrDefault();
        if (current is null || current.RackId != rackId || current.Version != rackVersion) return MovedOn();

        var target = all.LastOrDefault(r => r.Events.Count > 0);
        if (target is null) return Fail("NothingToUndo", "Nothing has been recorded yet.");

        RackEngine.Undo(target, SetupFor(session, target, all));
        if (!await racks.TryUpdateAsync(target, ct)) return MovedOn();

        // The rack before is open again, so the empty one after it goes.
        foreach (var empty in all.Where(r => r.RackNumber > target.RackNumber))
            await racks.DeleteAsync(empty.RackId, ct);

        if (session.Status == SessionStatus.Completed)
        {
            session.Status = SessionStatus.InProgress;
            session.WinningSeat = null;
            session.CompletedAt = null;
            if (!await sessions.TryUpdateAsync(session, ct)) return MovedOn();
        }

        return await AdvanceAsync(session, ct);
    }

    public async Task<ServiceResult<SessionView>> SetNoteAsync(
        Guid callerId, Guid sessionId, string? note, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } session) return NotFound();
        if (session.Status != SessionStatus.InProgress) return MovedOn();

        var text = FeedbackService.Clean(note);
        if (text.Length > MaxNote) return NoteTooLong();
        session.HandicapNote = text.Length == 0 ? null : text;
        return await sessions.TryUpdateAsync(session, ct) ? await AdvanceAsync(session, ct) : MovedOn();
    }

    public async Task<ServiceResult> FinishAsync(Guid callerId, Guid sessionId, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } session)
            return ServiceResult.Fail("SessionNotFound", "Session not found.");
        if (session.Status != SessionStatus.InProgress)
            return ServiceResult.Fail("SessionMovedOn", "This session is already finished.");

        var all = await racks.GetBySessionAsync(sessionId, ct);
        if (!session.HasHadResult && !all.Any(r => r.IsComplete || IsUnderWay(r))) return await AbandonAsync(callerId, sessionId, ct);

        // One long rack is the whole game, so it is closed and not thrown away.
        if (all.FirstOrDefault(r => !r.IsComplete) is { } game && IsUnderWay(game))
        {
            var stopped = await RecordAsync(callerId, sessionId, game.RackId, game.Version, TableEvent.Stopped(), ct);
            return stopped.Success ? ServiceResult.Ok() : ServiceResult.Fail(stopped.ErrorCode!, stopped.ErrorMessage!);
        }

        session.Status = SessionStatus.Completed;
        session.HasHadResult = true;
        session.CompletedAt = DateTime.UtcNow;
        if (!await sessions.TryUpdateAsync(session, ct))
            return ServiceResult.Fail("SessionMovedOn", "The session has changed. Reload and try again.");

        // A rack left half way has no result to keep.
        foreach (var open in all.Where(r => !r.IsComplete)) await racks.DeleteAsync(open.RackId, ct);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> AbandonAsync(Guid callerId, Guid sessionId, CancellationToken ct = default)
    {
        if (await FindAsync(callerId, sessionId, ct) is not { } session)
            return ServiceResult.Fail("SessionNotFound", "Session not found.");

        // A finished session is the other player's record too, and undoing its
        // last event must not turn it into something that can be deleted.
        if (session.Status != SessionStatus.InProgress || session.HasHadResult)
            return ServiceResult.Fail("SessionFinished", "A finished session cannot be abandoned.");

        await racks.DeleteBySessionAsync(sessionId, ct);
        await sessions.DeleteAsync(sessionId, ct);
        logger.LogInformation("Player {PlayerId} abandoned session {SessionId}", callerId, sessionId);
        return ServiceResult.Ok();
    }

    public Task<IReadOnlyList<PlaySession>> ListInProgressAsync(Guid callerId, CancellationToken ct = default) =>
        sessions.GetInProgressForPlayerAsync(callerId, ct);

    public async Task<IReadOnlyList<SessionView>> ListAsync(
        Guid callerId, int skip = 0, int limit = 20, CancellationToken ct = default)
    {
        var mine = await sessions.GetForPlayerAsync(callerId, skip, limit, ct);
        var bySession = await RacksOfAsync(mine, ct);
        return mine.Select(s => View(s, [.. bySession[s.SessionId]])).ToList();
    }

    public async Task<IReadOnlyList<RackRecord>> GetRecordsAsync(Guid callerId, CancellationToken ct = default)
    {
        var played = new List<(GameDiscipline Game, TableSize Size, bool Ghost, bool Won, bool RanOut, int? Points)>();
        var mine = await sessions.GetForPlayerAsync(callerId, 0, RecordWindow, ct);
        var bySession = await RacksOfAsync(mine, ct);
        foreach (var session in mine)
        {
            // Practice with nobody to beat has no wins to count.
            if (session.Seats.Count < 2) continue;
            var mySeat = SeatOf(session, callerId);

            var rules = RuleSet.For(session.Parts[0].Discipline);

            foreach (var rack in bySession[session.SessionId])
            {
                if (!rack.IsComplete) continue;
                if (rules.Scoring == SessionScoring.Points)
                {
                    // The last rack stops at the winning point, so only whole
                    // racks can be compared.
                    if (rack.EndReason != RackEndReason.Cleared) continue;
                    var points = rack.ScoreForSeat(mySeat);
                    played.Add((rack.Discipline, session.Table.Size, false, false,
                        points == rules.RackValue && rack.Turns.Count == 1, points));
                    continue;
                }

                var won = rack.WinningSeat == mySeat;
                played.Add((rack.Discipline, session.Table.Size, session.GhostSeat is not null, won,
                    won && rack.EndReason is (RackEndReason.WinningBall or RackEndReason.TargetReached)
                        && rack.Turns.Count(t => t.Seat == mySeat) == 1, null));
            }
        }

        return played
            .GroupBy(r => (r.Game, r.Size, r.Ghost))
            .Select(g => new RackRecord(
                g.Key.Game, g.Key.Size, g.Key.Ghost, g.Count(), g.Count(r => r.Won), g.Count(r => r.RanOut),
                g.Average(r => r.Points)))
            .OrderByDescending(r => r.Racks)
            .ToList();
    }

    /// <summary>An open rack that is a whole game, and has been played in.</summary>
    private static bool IsUnderWay(Rack rack) =>
        !rack.IsComplete && rack.Events.Count > 0 && RuleSet.For(rack.Discipline).IsOneLongRack;

    public async Task<IReadOnlyList<RunRecord>> GetRunRecordsAsync(Guid callerId, CancellationToken ct = default)
    {
        var mine = (await sessions.GetForPlayerAsync(callerId, 0, RecordWindow, ct))
            .Where(s => RuleSet.For(s.Parts[0].Discipline).IsOneLongRack).ToList();
        var bySession = await RacksOfAsync(mine, ct);

        return mine
            .SelectMany(s => bySession[s.SessionId].Where(r => r.IsComplete).Select(r => (
                s.Table.Size, Alone: s.Seats.Count == 1, On: r.CompletedAt!.Value,
                Runs: SeatRuns.Of(r.Turns, SeatOf(s, callerId)))))
            .Where(g => g.Runs.Innings > 0)
            .GroupBy(g => (g.Size, g.Alone))
            .Select(g =>
            {
                var best = g.OrderByDescending(x => x.Runs.High).ThenBy(x => x.On).First();
                return new RunRecord(g.Key.Size, g.Key.Alone, g.Count(), best.Runs.High, best.On,
                    (double)g.Sum(x => x.Runs.Balls) / g.Sum(x => x.Runs.Innings));
            })
            .OrderBy(r => r.Alone).ThenByDescending(r => r.Games)
            .ToList();
    }

    /// <summary>The seat a player is in, or -1.</summary>
    public static int SeatOf(PlaySession session, Guid playerId) =>
        session.Seats.FindIndex(s => s.Players.Any(p => p.PlayerId == playerId));

    private async Task<ILookup<Guid, Rack>> RacksOfAsync(IReadOnlyList<PlaySession> mine, CancellationToken ct) =>
        (await racks.GetBySessionsAsync([.. mine.Select(s => s.SessionId)], ct)).ToLookup(r => r.SessionId);

    private async Task<PlaySession?> FindAsync(Guid callerId, Guid sessionId, CancellationToken ct)
    {
        var session = await sessions.GetByIdAsync(sessionId, ct);
        return session is not null && SeatOf(session, callerId) >= 0 ? session : null;
    }

    private static RackSetup SetupFor(PlaySession session, Rack rack, IReadOnlyList<Rack> all) =>
        SessionScorer.SetupFor(session, session.Parts[0], rack.RackNumber, all);

    internal static SessionView View(PlaySession session, IReadOnlyList<Rack> all)
    {
        var active = session.Status == SessionStatus.InProgress ? all.FirstOrDefault(r => !r.IsComplete) : null;
        return new SessionView(
            session, all, SessionScorer.Score(session, session.Parts[0], all), active,
            active is null ? null : RackEngine.Replay(SetupFor(session, active, all), active.Events).State);
    }

    /// <summary>
    /// Closes a session that has been won, or racks the next one. Safe to run
    /// again, so a request that died half way is finished by the next one.
    /// </summary>
    private async Task<ServiceResult<SessionView>> AdvanceAsync(PlaySession session, CancellationToken ct)
    {
        var all = await racks.GetBySessionAsync(session.SessionId, ct);
        if (session.Status != SessionStatus.InProgress || all.Any(r => !r.IsComplete))
            return ServiceResult<SessionView>.Ok(View(session, all));

        var part = session.Parts[0];
        var score = SessionScorer.Score(session, part, all);
        if (score.WinningSeat is not null || all.LastOrDefault()?.EndReason == RackEndReason.Stopped)
        {
            session.Status = SessionStatus.Completed;
            session.HasHadResult = true;
            session.WinningSeat = score.WinningSeat;
            session.CompletedAt = all[^1].CompletedAt;
            if (!await sessions.TryUpdateAsync(session, ct)) return MovedOn();
            return ServiceResult<SessionView>.Ok(View(session, all));
        }

        try
        {
            await racks.CreateAsync(new Rack
            {
                SessionId = session.SessionId,
                PartKey = part.Key,
                RackNumber = score.NextRackNumber,
                Discipline = part.Discipline,
                BreakingSeat = score.NextBreakingSeat,
            }, ct);
        }
        catch (MongoWriteException e) when (e.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            // The other open page racked it first.
            logger.LogDebug("Rack {RackNumber} of session {SessionId} already exists",
                score.NextRackNumber, session.SessionId);
        }

        return ServiceResult<SessionView>.Ok(View(session, await racks.GetBySessionAsync(session.SessionId, ct)));
    }

    private static ServiceResult<SessionView> Fail(string code, string message) =>
        ServiceResult<SessionView>.Fail(code, message);

    private static ServiceResult<SessionView> NoteTooLong() =>
        Fail("NoteTooLong", $"Keep the handicap notes to {MaxNote} characters.");

    private static Seat Seated(Seat seat, int? target, int? rackTarget, SeatHandicap? handicap) => seat with
    {
        Target = target,
        RackTarget = rackTarget,
        StartingScore = handicap?.GamesOnTheWire ?? 0,
        HasTheBreaks = handicap?.HasTheBreaks ?? false,
        Spot = handicap?.Spot,
    };

    private static ServiceResult<SessionView> NotFound() => Fail("SessionNotFound", "Session not found.");

    private static ServiceResult<SessionView> MovedOn() =>
        Fail("SessionMovedOn", "The score has changed since this page was loaded.");
}
