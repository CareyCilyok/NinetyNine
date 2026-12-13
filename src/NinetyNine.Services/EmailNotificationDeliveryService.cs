using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services;

/// <summary>
/// Delivers a notification by email through the configured
/// <see cref="IEmailSender"/>. Does nothing when the deployment has no mail
/// provider (<see cref="AuthOptions.CanSendEmail"/>). A failed send is logged
/// and swallowed: an email is a courtesy copy of a notification that already
/// exists in the app, and must never fail the action that raised it. The
/// recipient's address is never written to the log.
/// </summary>
public sealed class EmailNotificationDeliveryService(
    IEmailSender sender,
    IOptions<AuthOptions> options,
    ILogger<EmailNotificationDeliveryService> logger) : INotificationDeliveryService
{
    public async Task DeliverAsync(
        string toEmail,
        string displayName,
        string subject,
        string body,
        string? linkUrl = null,
        CancellationToken ct = default)
    {
        if (!options.Value.CanSendEmail) return;

        // Only a relative path of this site becomes a link, and only when the
        // site knows its own public address.
        string? link = null;
        if (options.Value.PublicUrl is { Length: > 0 } root
            && linkUrl is { Length: > 1 } path && path[0] == '/' && path[1] != '/')
        {
            link = root.TrimEnd('/') + path;
        }

        try
        {
            await sender.SendNoticeAsync(toEmail, displayName, subject, body, link, link is null ? null : "Open NinetyNine", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Could not email a notification ({Subject}): {Error}", subject, ex.GetType().Name);
        }
    }
}
