using NinetyNine.Model;

namespace NinetyNine.Services;

/// <summary>A message as one member sees it.</summary>
public sealed record BoardMessage(CommunityMessage Message, string AuthorName, bool CanDelete);

/// <summary>One page of a board, newest first.</summary>
/// <param name="OlderThan">Pass as <c>before</c> to get the next page, or null at the end.</param>
public sealed record BoardPage(IReadOnlyList<BoardMessage> Messages, DateTime? OlderThan);

/// <summary>What a member has not read yet on one board.</summary>
/// <param name="Count">Capped at <see cref="ICommunityMessageService.MaxUnreadCount"/>.</param>
public sealed record UnreadBoard(Community Community, int Count, BoardMessage Latest);

/// <summary>
/// Community message boards. Only members can read or write one, whatever the
/// community's visibility; anyone else gets <c>NotAMember</c>. Messages are
/// plain text. Authors delete their own, and the owner or an admin any.
/// </summary>
public interface ICommunityMessageService
{
    const int PageSize = 20;
    const int MaxPerHour = 20;
    const int MaxUnreadCount = 50;

    /// <summary>A page of the board. Leaves out players the viewer has blocked, or is blocked by.</summary>
    Task<ServiceResult<BoardPage>> GetPageAsync(
        Guid viewerId, Guid communityId, DateTime? before = null, CancellationToken ct = default);

    /// <summary>
    /// Posts a message, and tells the other members unless they already have
    /// unread word of this board. Error codes: <c>NotAMember</c>, <c>MessageEmpty</c>,
    /// <c>MessageTooLong</c>, <c>MessageRateLimited</c>.
    /// </summary>
    Task<ServiceResult<CommunityMessage>> PostAsync(
        Guid authorId, Guid communityId, string? body, CancellationToken ct = default);

    /// <summary>Fails with <c>MessageNotFound</c> when the caller may not delete it, or it does not exist.</summary>
    Task<ServiceResult> DeleteAsync(
        Guid callerId, Guid communityId, Guid messageId, CancellationToken ct = default);

    /// <summary>Everything posted so far counts as read by this member.</summary>
    Task MarkReadAsync(Guid viewerId, Guid communityId, CancellationToken ct = default);

    /// <summary>Boards with something new for this player, most recent first.</summary>
    Task<IReadOnlyList<UnreadBoard>> ListUnreadAsync(Guid viewerId, CancellationToken ct = default);
}
