using Microsoft.Extensions.Logging;

namespace NinetyNine.Services;

/// <summary>
/// Dev-only stub that logs formatted notification emails to the
/// structured logger rather than sending real email. Mirrors the
/// <c>ConsoleEmailSender</c> pattern from auth.
/// <para>See <c>docs/plans/friends-communities-v1.md</c> Sprint 5 S5.3.</para>
/// </summary>
public sealed class ConsoleNotificationDeliveryService(
    ILogger<ConsoleNotificationDeliveryService> logger) : INotificationDeliveryService
{
    public Task DeliverAsync(
        string toEmail,
        string displayName,
        string subject,
        string body,
        string? linkUrl = null,
        CancellationToken ct = default)
    {
        // The address and the body stay out of the log (DEF-021).
        logger.LogInformation("[EMAIL STUB] {Subject}", subject);

        return Task.CompletedTask;
    }
}
