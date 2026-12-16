namespace NinetyNine.Model;

/// <summary>
/// A message on a community's board. Plain text, read by members only.
/// Deleting one removes it for good.
/// </summary>
public class CommunityMessage
{
    public const int MaxBodyLength = 1000;

    public Guid MessageId { get; set; } = Guid.NewGuid();
    public Guid CommunityId { get; set; }
    public Guid AuthorId { get; set; }

    /// <summary>What was written. Never markup: it is shown exactly as typed.</summary>
    public string Body { get; set; } = "";

    public DateTime PostedAt { get; set; } = DateTime.UtcNow;
}
