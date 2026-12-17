using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services;

public sealed class NotificationService(
    INotificationRepository notifications,
    IPlayerRepository players,
    INotificationDeliveryService delivery,
    ILogger<NotificationService> logger) : INotificationService
{
    /// <summary>
    /// The notification types that are also sent by email, with the subject
    /// and the whole body of that email. The email never carries the in-app
    /// message: that message can name a player or a community, and those
    /// names are chosen by players, so anyone who can raise a notification
    /// could otherwise put their own words in an email sent under the site's
    /// name. The email says what kind of thing happened and links to the app,
    /// where the detail is.
    /// </summary>
    private static readonly Dictionary<string, (string Subject, string Body)> EmailSubjects = new(StringComparer.Ordinal)
    {
        ["FriendRequestReceived"] = ("You have a friend request",
            "Someone sent you a friend request on NinetyNine. Open the app to see who."),
        ["CommunityInvitationReceived"] = ("You have a community invitation",
            "You have been invited to join a community on NinetyNine. Open the app to see which."),
        ["OwnershipTransferPending"] = ("A community ownership transfer is waiting for you",
            "The owner of a community on NinetyNine wants to hand it over to you. Open the app to answer."),
        ["FeedbackSubmitted"] = ("New feedback",
            "A player sent new feedback on NinetyNine."),
        ["FeedbackReply"] = ("Your feedback has a reply",
            "There is a reply to feedback you sent on NinetyNine."),
        ["FeedbackStatusChanged"] = ("Your feedback was updated",
            "Feedback you sent on NinetyNine was updated."),
        ["FeedbackFixed"] = ("Your feedback is fixed",
            "Something you reported on NinetyNine is fixed in the update that is live now."),
    };

    /// <summary>True when a notification of this type is also emailed.</summary>
    public static bool IsEmailed(string type) => EmailSubjects.ContainsKey(type);

    public async Task NotifyAsync(
        Guid playerId, string type, string message,
        string? linkUrl = null, CancellationToken ct = default)
    {
        var notification = new Notification
        {
            PlayerId = playerId,
            Type = type,
            Message = message,
            LinkUrl = linkUrl,
        };
        await notifications.CreateAsync(notification, ct);

        // A courtesy copy by email, to an address the player has proved is
        // theirs, unless they turned it off. An unverified address may belong
        // to someone else, so it gets nothing.
        if (EmailSubjects.TryGetValue(type, out var email))
        {
            var player = await players.GetByIdAsync(playerId, ct);
            if (player is { EmailVerified: true, EmailNotificationsEnabled: true, RetiredAt: null }
                && !string.IsNullOrWhiteSpace(player.EmailAddress))
            {
                await delivery.DeliverAsync(
                    player.EmailAddress,
                    player.DisplayName,
                    $"NinetyNine: {email.Subject}",
                    email.Body,
                    linkUrl,
                    ct);
            }
        }
    }

    public async Task NotifyUnlessWaitingAsync(
        IReadOnlyCollection<Guid> playerIds, string type, string message, string linkUrl, CancellationToken ct = default)
    {
        var waiting = await notifications.ListPlayersWithUnreadAsync(playerIds, type, linkUrl, ct);
        foreach (var playerId in playerIds.Except(waiting))
            await NotifyAsync(playerId, type, message, linkUrl, ct);
    }

    public Task<IReadOnlyList<Notification>> ListAsync(
        Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default)
        => notifications.ListForPlayerAsync(playerId, skip, limit, ct);

    public Task<long> CountUnreadAsync(Guid playerId, CancellationToken ct = default)
        => notifications.CountUnreadAsync(playerId, ct);

    public async Task MarkAllReadAsync(Guid playerId, CancellationToken ct = default)
    {
        await notifications.MarkAllReadAsync(playerId, DateTime.UtcNow, ct);
        logger.LogDebug("Marked all notifications read for player {PlayerId}", playerId);
    }

    public Task MarkOpenedAsync(Guid playerId, string path, CancellationToken ct = default)
        => notifications.MarkReadByLinkAsync(playerId, path, DateTime.UtcNow, ct);
}
