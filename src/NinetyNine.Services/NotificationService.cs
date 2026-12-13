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
    /// The notification types that are also sent by email: the ones a player
    /// would want to know about without opening the app. Every message for
    /// these types is a fixed sentence written by the app, never text a
    /// player typed.
    /// </summary>
    private static readonly Dictionary<string, string> EmailSubjects = new(StringComparer.Ordinal)
    {
        ["FriendRequestReceived"] = "You have a friend request",
        ["CommunityInvitationReceived"] = "You have a community invitation",
        ["OwnershipTransferPending"] = "A community ownership transfer is waiting for you",
        ["FeedbackSubmitted"] = "New feedback",
        ["FeedbackReply"] = "Your feedback has a reply",
        ["FeedbackStatusChanged"] = "Your feedback was updated",
        ["FeedbackFixed"] = "Your feedback is fixed",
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
        if (EmailSubjects.TryGetValue(type, out var subject))
        {
            var player = await players.GetByIdAsync(playerId, ct);
            if (player is { EmailVerified: true, EmailNotificationsEnabled: true, RetiredAt: null }
                && !string.IsNullOrWhiteSpace(player.EmailAddress))
            {
                await delivery.DeliverAsync(
                    player.EmailAddress,
                    player.DisplayName,
                    $"NinetyNine: {subject}",
                    message,
                    linkUrl,
                    ct);
            }
        }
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
}
