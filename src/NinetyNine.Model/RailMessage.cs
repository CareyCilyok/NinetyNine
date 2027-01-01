namespace NinetyNine.Model;

/// <summary>
/// Something said on The Rail of a game being sweated: plain text, by somebody on the rail. Kept a day after the game
/// at most (<see cref="ExpiresAt"/>, a TTL index): it is talk, not part of the game's record.
/// </summary>
public class RailMessage
{
    public const int MaxBodyLength = 500;

    /// <summary>How long a message is kept: the longest a game stays on the table, then a day.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromHours(27);

    public Guid MessageId { get; set; } = Guid.NewGuid();

    /// <summary>The rail's id: the match for an alternating-innings match, else the game, or the set's session.</summary>
    public Guid TableId { get; set; }

    public Guid AuthorId { get; set; }

    public string Body { get; set; } = "";

    public DateTime PostedAt { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow + KeptFor;

    /// <summary>Deleted: the text is gone and it isn't shown, but it still counts toward the hourly limit.</summary>
    public DateTime? DeletedAt { get; set; }
}
