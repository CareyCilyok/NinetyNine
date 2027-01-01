using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>What the page opened: a game id of a 99 game or match, or a set's session id.</summary>
public readonly record struct RailRef(Guid Id, bool IsSet);

public sealed record RailSaid(RailMessage Message, string AuthorName, bool CanDelete);

/// <summary>Somebody let in by asking, whom a player may remove.</summary>
public sealed record RailGuest(Guid PlayerId, string Name);

/// <summary>The Rail of one table as one person sees it.</summary>
public sealed record RailView(
    Guid TableId,
    IReadOnlyCollection<Guid> PlayerIds,
    bool IsPlayer,
    bool CanSay,
    IReadOnlyList<RailSaid> Messages,
    IReadOnlyList<RailGuest> Guests);

/// <summary>A request to join waiting for a player's answer.</summary>
public sealed record RailAsk(RailPass Pass, string RequesterName, string Players, RailRef Ref);

/// <summary>
/// The Rail: talk on a game being sweated, and letting in somebody who is nobody's friend at the table (owner,
/// 2027-01-01). The sweat rules (<see cref="ISweatService"/>) decide who is on a rail. The people on it type; the
/// players in the box read and answer by voice, so only somebody on the rail and not playing may post. Messages are
/// plain text, 20 an hour, hidden both ways between two people who have blocked each other, and kept a day.
/// </summary>
public interface IRailService
{
    const int MaxPerHour = 20;
    const int MaxAsksPerHour = 10;
    const int Shown = 100;

    Task<ServiceResult<RailView>> GetAsync(Guid viewerId, RailRef table, CancellationToken ct = default);

    Task<ServiceResult<RailMessage>> SayAsync(Guid authorId, RailRef table, string? body, CancellationToken ct = default);

    /// <summary>The author, or any player at the table.</summary>
    Task<ServiceResult> DeleteAsync(Guid callerId, RailRef table, Guid messageId, CancellationToken ct = default);

    /// <summary>Somebody who can't sweat a live game asks to join its rail. The players hear in their notifications.</summary>
    Task<ServiceResult> AskAsync(Guid requesterId, RailRef table, CancellationToken ct = default);

    /// <summary>Whether this person may ask to join: a live table, nobody's friend there, not blocked either way.</summary>
    Task<bool> CanAskAsync(Guid requesterId, RailRef table, CancellationToken ct = default);

    /// <summary>Whether this person has asked to join this table's rail and is waiting.</summary>
    Task<bool> HasAskedAsync(Guid requesterId, RailRef table, CancellationToken ct = default);

    /// <summary>Requests waiting for this player, on games still on the table.</summary>
    Task<IReadOnlyList<RailAsk>> WaitingAsync(Guid playerId, CancellationToken ct = default);

    /// <summary>Any one player lets them in, for this game or set only, or says no. Either is final.</summary>
    Task<ServiceResult> AnswerAsync(Guid playerId, Guid passId, bool letIn, CancellationToken ct = default);

    /// <summary>A player removes somebody who came in by asking. A friend who came in through a player stays.</summary>
    Task<ServiceResult> RemoveAsync(Guid playerId, RailRef table, Guid guestId, CancellationToken ct = default);
}
