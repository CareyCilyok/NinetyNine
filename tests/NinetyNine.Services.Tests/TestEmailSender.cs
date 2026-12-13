namespace NinetyNine.Services.Tests;

using NinetyNine.Services.Auth;

/// <summary>
/// In-memory test double for <see cref="IEmailSender"/> that records every call so
/// tests can assert on email delivery without sending real messages.
/// Thread-safe for parallel test execution.
/// </summary>
public sealed class TestEmailSender : IEmailSender
{
    public sealed record SentEmail(string Kind, string To, string DisplayName, string Url);

    private readonly List<SentEmail> _sent = new();

    public IReadOnlyList<SentEmail> SentEmails
    {
        get { lock (_sent) return _sent.ToList(); }
    }

    public Task SendVerificationAsync(
        string toEmail,
        string displayName,
        string verifyUrl,
        CancellationToken ct = default)
    {
        lock (_sent) _sent.Add(new("Verification", toEmail, displayName, verifyUrl));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(
        string toEmail,
        string displayName,
        string resetUrl,
        CancellationToken ct = default)
    {
        lock (_sent) _sent.Add(new("PasswordReset", toEmail, displayName, resetUrl));
        return Task.CompletedTask;
    }

    /// <summary>Recorded with Kind "Notice", the subject in <c>DisplayName</c>'s place is not used: see <see cref="Notices"/>.</summary>
    public Task SendNoticeAsync(
        string toEmail,
        string displayName,
        string subject,
        string text,
        string? linkUrl,
        string? linkLabel,
        CancellationToken ct = default)
    {
        lock (_sent)
        {
            _sent.Add(new("Notice", toEmail, displayName, linkUrl ?? ""));
            _notices.Add((toEmail, subject, text, linkUrl));
        }
        return Task.CompletedTask;
    }

    private readonly List<(string To, string Subject, string Text, string? Link)> _notices = new();

    /// <summary>Every notice sent, with its subject and text.</summary>
    public IReadOnlyList<(string To, string Subject, string Text, string? Link)> Notices
    {
        get { lock (_sent) return _notices.ToList(); }
    }

    public void Clear()
    {
        lock (_sent)
        {
            _sent.Clear();
            _notices.Clear();
        }
    }
}
