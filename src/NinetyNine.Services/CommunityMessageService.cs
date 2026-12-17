using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services;

/// <inheritdoc cref="ICommunityMessageService"/>
public sealed class CommunityMessageService(
    ICommunityMessageRepository messages,
    ICommunityRepository communities,
    ICommunityMemberRepository members,
    IPlayerRepository players,
    IFriendService friends,
    INotificationService notifications,
    ILogger<CommunityMessageService> logger) : ICommunityMessageService
{
    public async Task<ServiceResult<BoardPage>> GetPageAsync(
        Guid viewerId, Guid communityId, DateTime? before = null, CancellationToken ct = default)
    {
        if (await members.GetMembershipAsync(communityId, viewerId, ct) is not { } membership)
            return ServiceResult<BoardPage>.Fail("NotAMember", "Only members can read this board.");

        var page = await messages.ListAsync(communityId, before, ICommunityMessageService.PageSize + 1, ct);
        var shown = page.Take(ICommunityMessageService.PageSize).ToList();
        var blocked = (await friends.GetBlockedIdsAsync(viewerId, ct)).ToHashSet();
        return ServiceResult<BoardPage>.Ok(new BoardPage(
            await ViewAsync(shown.Where(m => !blocked.Contains(m.AuthorId)), viewerId, membership, ct),
            page.Count > shown.Count ? shown[^1].PostedAt : null));
    }

    public async Task<ServiceResult<CommunityMessage>> PostAsync(
        Guid authorId, Guid communityId, string? body, CancellationToken ct = default)
    {
        if (await members.GetMembershipAsync(communityId, authorId, ct) is null)
            return ServiceResult<CommunityMessage>.Fail("NotAMember", "Only members can post here.");

        var text = FeedbackService.Clean(body);
        if (text.Length == 0)
            return ServiceResult<CommunityMessage>.Fail("MessageEmpty", "Write something first.");
        if (text.Length > CommunityMessage.MaxBodyLength)
            return ServiceResult<CommunityMessage>.Fail(
                "MessageTooLong", $"Keep it under {CommunityMessage.MaxBodyLength} characters.");
        if (await messages.CountByAuthorSinceAsync(authorId, DateTime.UtcNow.AddHours(-1), ct)
            >= ICommunityMessageService.MaxPerHour)
            return ServiceResult<CommunityMessage>.Fail(
                "MessageRateLimited", "That's a lot of messages in an hour. Try again later.");

        var message = new CommunityMessage { CommunityId = communityId, AuthorId = authorId, Body = text };
        await messages.AddAsync(message, ct);
        await TellMembersAsync(authorId, communityId, ct);
        return ServiceResult<CommunityMessage>.Ok(message);
    }

    /// <summary>
    /// One unread notification a board, however much is said on it, and no
    /// email. The message is posted by now, so a failure here is only logged:
    /// an error would make its author post it again.
    /// </summary>
    private async Task TellMembersAsync(Guid authorId, Guid communityId, CancellationToken ct)
    {
        try
        {
            if (await communities.GetByIdAsync(communityId, ct) is not { } community) return;

            // Blocked players do not see the message, whichever of the two did the blocking.
            var left = (await friends.GetBlockedIdsAsync(authorId, ct)).Append(authorId).ToHashSet();
            const int batch = 100;
            for (var skip = 0; ; skip += batch)
            {
                var page = await members.ListMembersAsync(communityId, skip, batch, ct);
                await notifications.NotifyUnlessWaitingAsync(
                    [.. page.Select(m => m.PlayerId).Where(id => !left.Contains(id))],
                    "CommunityMessagePosted",
                    $"New messages in {community.Name}.",
                    $"/communities/{communityId}#messages",
                    ct);
                if (page.Count < batch) return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not tell the members of {CommunityId} about a message", communityId);
        }
    }

    public async Task<ServiceResult> DeleteAsync(
        Guid callerId, Guid communityId, Guid messageId, CancellationToken ct = default)
    {
        var membership = await members.GetMembershipAsync(communityId, callerId, ct);
        var message = await messages.GetByIdAsync(messageId, ct);

        // The community comes from the address, so it has to be the message's
        // own: an admin of one board is nobody on another.
        if (membership is null || message is null || message.CommunityId != communityId
            || !CanDelete(message, callerId, membership))
            return ServiceResult.Fail("MessageNotFound", "That message isn't there any more.");

        await messages.DeleteAsync(messageId, ct);
        if (message.AuthorId != callerId)
            logger.LogInformation("Player {PlayerId} removed message {MessageId} from community {CommunityId}",
                callerId, messageId, communityId);
        return ServiceResult.Ok();
    }

    public Task MarkReadAsync(Guid viewerId, Guid communityId, CancellationToken ct = default) =>
        members.MarkMessagesReadAsync(communityId, viewerId, DateTime.UtcNow, ct);

    public async Task<IReadOnlyList<UnreadBoard>> ListUnreadAsync(Guid viewerId, CancellationToken ct = default)
    {
        var blocked = (await friends.GetBlockedIdsAsync(viewerId, ct)).ToHashSet();
        var boards = new List<UnreadBoard>();
        foreach (var membership in await members.ListCommunitiesForPlayerAsync(viewerId, ct))
        {
            // What was said before someone joined is not news to them.
            var fresh = (await messages.ListSinceAsync(
                    membership.CommunityId, membership.MessagesReadAt ?? membership.JoinedAt, viewerId,
                    ICommunityMessageService.MaxUnreadCount, ct))
                .Where(m => !blocked.Contains(m.AuthorId))
                .ToList();
            if (fresh.Count == 0 || await communities.GetByIdAsync(membership.CommunityId, ct) is not { } community)
                continue;
            boards.Add(new UnreadBoard(
                community, fresh.Count, (await ViewAsync(fresh.Take(1), viewerId, membership, ct))[0]));
        }

        return boards.OrderByDescending(b => b.Latest.Message.PostedAt).ToList();
    }

    private static bool CanDelete(CommunityMessage message, Guid viewerId, CommunityMembership membership) =>
        message.AuthorId == viewerId || membership.Role is CommunityRole.Owner or CommunityRole.Admin;

    private async Task<IReadOnlyList<BoardMessage>> ViewAsync(
        IEnumerable<CommunityMessage> page, Guid viewerId, CommunityMembership membership, CancellationToken ct)
    {
        var names = new Dictionary<Guid, string>();
        var views = new List<BoardMessage>();
        foreach (var message in page)
        {
            if (!names.TryGetValue(message.AuthorId, out var name))
                names[message.AuthorId] = name =
                    (await players.GetByIdAsync(message.AuthorId, ct))?.DisplayName ?? "Someone who left";
            views.Add(new BoardMessage(message, name, CanDelete(message, viewerId, membership)));
        }
        return views;
    }
}
