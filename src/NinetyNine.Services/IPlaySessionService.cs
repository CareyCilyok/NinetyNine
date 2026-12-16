using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>Who plays against the person starting a session.</summary>
public enum OpponentKind
{
    /// <summary>Nobody: practice racks with no winner to beat.</summary>
    None = 0,
    Ghost = 1,
    Friend = 2,

    /// <summary>Someone at the table without an account.</summary>
    Guest = 3,
}

/// <summary>Weight given to one side that the engine can score.</summary>
public sealed record SeatHandicap
{
    public int GamesOnTheWire { get; init; }
    public bool HasTheBreaks { get; init; }
    public SpotBalls? Spot { get; init; }

    public static SeatHandicap Of(Seat seat) =>
        new() { GamesOnTheWire = seat.StartingScore, HasTheBreaks = seat.HasTheBreaks, Spot = seat.Spot };
}

/// <summary>What a new session is.</summary>
public sealed record StartSessionRequest
{
    public required GameDiscipline Discipline { get; init; }
    public required TableSpec Table { get; init; }
    public Guid? VenueId { get; init; }
    public OpponentKind Opponent { get; init; }
    public Guid? FriendId { get; init; }
    public string? GuestName { get; init; }

    public SessionFormat Format { get; init; }

    /// <summary>Racks or points the caller needs, or the lead in an ahead set. Null plays on until somebody stops.</summary>
    public int? MyTarget { get; init; }

    /// <summary>Racks or points the opponent needs. Null means the same as the caller.</summary>
    public int? OpponentTarget { get; init; }

    /// <summary>Balls that win the caller a rack, as in a 9-7 game of One Pocket. Null uses the game's own.</summary>
    public int? MyRackTarget { get; init; }

    /// <summary>Balls that win the opponent a rack. Null uses the game's own.</summary>
    public int? OpponentRackTarget { get; init; }

    public SeatHandicap? MyHandicap { get; init; }
    public SeatHandicap? OpponentHandicap { get; init; }

    /// <summary>What was agreed that the settings cannot say. Plain text, never scored.</summary>
    public string? HandicapNote { get; init; }

    public bool OpponentBreaksFirst { get; init; }

    /// <summary>House rules. Null uses the game's published defaults.</summary>
    public SessionOptions? Options { get; init; }
}

/// <summary>A session as the scoring screen needs it.</summary>
/// <param name="Session">The session.</param>
/// <param name="Racks">Its racks, in order.</param>
/// <param name="Score">The score after the finished racks.</param>
/// <param name="ActiveRack">The rack being played, or null when the session is over.</param>
/// <param name="State">Where that rack stands.</param>
public sealed record SessionView(
    PlaySession Session,
    IReadOnlyList<Rack> Racks,
    SessionScore Score,
    Rack? ActiveRack,
    RackState? State)
{
    public SessionPart Part => Session.Parts[0];
    /// <summary>
    /// The score as it stands now: in a game played to points, the rack being
    /// played counts as it goes.
    /// </summary>
    public IReadOnlyList<int> Totals =>
        State is { } state && RuleSet.For(Part.Discipline).Scoring == SessionScoring.Points
            ? [.. Score.Scores.Zip(state.Scores, (before, now) => before + now)]
            : Score.Scores;

    /// <summary>Each seat's runs, in a game that is told in them.</summary>
    public IReadOnlyList<SeatRuns> Runs =>
        [.. Enumerable.Range(0, Session.Seats.Count).Select(seat => SeatRuns.Of(Racks.SelectMany(r => r.Turns), seat))];

    public bool CanUndo => Session.Status != SessionStatus.Abandoned && Racks.Any(r => r.Events.Count > 0);
}

/// <summary>One seat's runs in a game of straight pool.</summary>
/// <param name="High">The longest run.</param>
/// <param name="Now">The run being shot, or zero.</param>
/// <param name="Balls">Balls made. Fouls are not taken off.</param>
/// <param name="Innings">Turns at the table, the one being played included.</param>
public sealed record SeatRuns(int High, int Now, int Balls, int Innings)
{
    public static SeatRuns Of(IEnumerable<Turn> turns, int seat)
    {
        var mine = turns.Where(t => t.Seat == seat).ToList();
        return new SeatRuns(
            mine.Select(t => t.Run).DefaultIfEmpty().Max(),
            mine.LastOrDefault() is { IsComplete: false } open ? open.Run : 0,
            mine.Sum(t => t.Run), mine.Count);
    }
}

/// <summary>A player's straight pool on one size of table, alone or against people.</summary>
/// <param name="HighRunOn">When the longest run was shot.</param>
public sealed record RunRecord(
    TableSize Size, bool Alone, int Games, int HighRun, DateTime HighRunOn, double BallsPerInning);

/// <summary>A player's results at one game, on one size of table, against one kind of opponent.</summary>
/// <param name="RunOuts">Racks the player won in their first turn after the break, or straight from it.</param>
/// <param name="PointsPerRack">
/// Average points from a finished rack, in games played to points. Their racks
/// have no winner, so <paramref name="Won"/> is zero and means nothing.
/// </param>
public sealed record RackRecord(
    GameDiscipline Discipline, TableSize Size, bool AgainstGhost, int Racks, int Won, int RunOuts,
    double? PointsPerRack = null);

/// <summary>
/// Matches and ghost races scored by <see cref="RackEngine"/>.
///
/// <para>
/// Only someone with a seat can see or change a session. Anything else gets
/// <c>SessionNotFound</c>, the same as a session that does not exist.
/// </para>
/// </summary>
public interface IPlaySessionService
{
    /// <summary>
    /// Starts a session and its first rack. Error codes: <c>NotAFriend</c>,
    /// and those of <see cref="PlaySession.Validate"/>.
    /// </summary>
    Task<ServiceResult<SessionView>> StartAsync(
        Guid callerId, StartSessionRequest request, CancellationToken ct = default);

    Task<ServiceResult<SessionView>> GetAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    /// <summary>
    /// Records one event on the rack being played. <paramref name="rackId"/>
    /// and <paramref name="rackVersion"/> say which state the caller was
    /// looking at: <c>SessionMovedOn</c> means it has changed since. A code
    /// from <see cref="RackProblem"/> means the rules refuse the event.
    /// </summary>
    Task<ServiceResult<SessionView>> RecordAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, TableEvent tableEvent,
        CancellationToken ct = default);

    /// <summary>
    /// Takes back the last event, reopening the rack before or the whole
    /// session if that is where it was.
    /// </summary>
    Task<ServiceResult<SessionView>> UndoAsync(
        Guid callerId, Guid sessionId, Guid rackId, long rackVersion, CancellationToken ct = default);

    /// <summary>
    /// Changes the handicap note while the session is being played. Either
    /// player may. An empty note removes it. <c>NoteTooLong</c> past
    /// <see cref="PlaySessionService.MaxNote"/> characters.
    /// </summary>
    Task<ServiceResult<SessionView>> SetNoteAsync(
        Guid callerId, Guid sessionId, string? note, CancellationToken ct = default);

    /// <summary>
    /// Ends an open-ended session, keeping its finished racks, or the score as
    /// it stands in a game that is one long rack. Nobody wins.
    /// A session with no finished rack is deleted instead.
    /// </summary>
    Task<ServiceResult> FinishAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    /// <summary>Deletes a session and its racks.</summary>
    Task<ServiceResult> AbandonAsync(Guid callerId, Guid sessionId, CancellationToken ct = default);

    Task<IReadOnlyList<PlaySession>> ListInProgressAsync(Guid callerId, CancellationToken ct = default);

    /// <summary>The caller's sessions with their scores, newest first.</summary>
    Task<IReadOnlyList<SessionView>> ListAsync(
        Guid callerId, int skip = 0, int limit = 20, CancellationToken ct = default);

    /// <summary>The caller's finished racks, never mixing table sizes.</summary>
    Task<IReadOnlyList<RackRecord>> GetRecordsAsync(Guid callerId, CancellationToken ct = default);

    /// <summary>The caller's finished straight pool, never mixing table sizes or practice with games.</summary>
    Task<IReadOnlyList<RunRecord>> GetRunRecordsAsync(Guid callerId, CancellationToken ct = default);
}
