namespace NinetyNine.Model;

/// <summary>Where a request to join a rail stands. Stored by name: append, never rename.</summary>
public enum RailPassStatus
{
    Waiting,
    Allowed,
    Declined,
    Removed,
}

/// <summary>
/// Somebody who is nobody's friend at the table asking to join its rail (owner, 2027-01-01). Any one player lets them
/// in, for this game or set only; a player can remove them again. Lapses with the game (<see cref="ExpiresAt"/>).
/// </summary>
public class RailPass
{
    public Guid PassId { get; set; } = Guid.NewGuid();

    /// <summary>The rail's id, as <see cref="RailMessage.TableId"/>.</summary>
    public Guid TableId { get; set; }

    /// <summary>What the asker opened: a game id of a 99 game or match, or a set's session id.</summary>
    public Guid RefId { get; set; }

    public bool IsSet { get; set; }

    /// <summary>The players when it was asked: the ones who may answer.</summary>
    public List<Guid> PlayerIds { get; set; } = [];

    public Guid RequesterId { get; set; }

    public RailPassStatus Status { get; set; } = RailPassStatus.Waiting;

    public DateTime AskedAt { get; set; } = DateTime.UtcNow;

    public Guid? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow + RailMessage.KeptFor;
}
