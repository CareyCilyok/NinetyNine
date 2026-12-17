using System.Net.Mail;
using ServicesIEmailSender = NinetyNine.Services.Auth.IEmailSender;

namespace NinetyNine.Web.Auth.EmailSender;

/// <summary>
/// Stands in front of the real sender. The Register and Forgot password pages
/// let a stranger have the site send mail, and a provider stops an account that
/// sends too much or to addresses that bounce.
///
/// <para>
/// The count is kept in memory, by UTC day. A restart forgets it, which is fine:
/// the provider has its own limit, and this one is here so that a flood of one
/// kind of email cannot use up what password resets need.
/// </para>
/// </summary>
internal sealed class GuardedEmailSender(
    ServicesIEmailSender inner, int maxPerDay, TimeProvider time, ILogger<GuardedEmailSender> logger) : ServicesIEmailSender
{
    /// <summary>
    /// How much of the day's mail each kind may reach. Only somebody's first link
    /// of the day may use the last of it, so asking again and again for one
    /// address cannot lock everybody else out.
    /// </summary>
    internal const double NoticeShare = 0.5;
    internal const double VerificationShare = 0.8;
    internal const double RepeatShare = 0.9;

    /// <summary>
    /// How often the same link is sent. There is no limit on new links: those
    /// come only as fast as old ones run out, and a limit a stranger can use up
    /// would lock the player out of their own account. After this many, a link
    /// that works is already in the inbox.
    /// </summary>
    internal const int TimesPerLink = 2;

    // Reserved by RFC 2606 and RFC 6762: nobody can ever receive mail there. The
    // seeded accounts have such addresses.
    private static readonly string[] NowhereDomains =
        ["example.com", "example.net", "example.org", "example", "test", "invalid", "localhost", "local"];

    private readonly Lock _lock = new();
    private DateOnly _day;
    private int _sent;

    // By address and kind. Kept by address alone, asking for the two kinds in
    // turn would start the count again every time.
    private readonly Dictionary<string, (string Link, int Times)> _links = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _addresses = new(StringComparer.OrdinalIgnoreCase);

    public Task SendVerificationAsync(string toEmail, string displayName, string verifyUrl, CancellationToken ct) =>
        SendAsync("verification", toEmail, VerificationShare, verifyUrl, () => inner.SendVerificationAsync(toEmail, displayName, verifyUrl, ct));

    public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl, CancellationToken ct) =>
        SendAsync("password reset", toEmail, 1, resetUrl, () => inner.SendPasswordResetAsync(toEmail, displayName, resetUrl, ct));

    public Task SendNoticeAsync(string toEmail, string displayName, string subject, string text, string? linkUrl, string? linkLabel, CancellationToken ct) =>
        SendAsync("notice", toEmail, NoticeShare, link: null, () => inner.SendNoticeAsync(toEmail, displayName, subject, text, linkUrl, linkLabel, ct));

    private Task SendAsync(string kind, string toEmail, double share, string? link, Func<Task> send)
    {
        if (!CanReceive(toEmail))
        {
            // The address is not logged (DEF-021).
            logger.LogInformation("Skipped a {Kind} email: nobody can receive mail at that address.", kind);
            return Task.CompletedTask;
        }

        lock (_lock)
        {
            var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            if (today != _day)
            {
                (_day, _sent) = (today, 0);
                _links.Clear();
                _addresses.Clear();
            }

            var key = $"{kind} {toEmail}";
            var times = link is not null && _links.TryGetValue(key, out var last) && last.Link == link ? last.Times : 0;
            if (times >= TimesPerLink)
                throw new InvalidOperationException($"The same {kind} link has been sent {times} times already.");
            if (_addresses.Contains(toEmail)) share = Math.Min(share, RepeatShare);

            if (_sent >= maxPerDay * share)
                throw new InvalidOperationException($"The day's limit for {kind} email has been reached ({_sent} of {maxPerDay} sent).");
            _sent++;
            if (link is not null)
            {
                _links[key] = (link, times + 1);
                _addresses.Add(toEmail);
            }
        }

        return send();
    }

    internal static bool CanReceive(string address)
    {
        if (!MailAddress.TryCreate(address, out var parsed)) return false;
        var host = parsed.Host.TrimEnd('.');
        return host.Contains('.') && !NowhereDomains.Any(d =>
            host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith($".{d}", StringComparison.OrdinalIgnoreCase));
    }
}
