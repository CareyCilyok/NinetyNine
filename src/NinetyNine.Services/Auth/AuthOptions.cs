namespace NinetyNine.Services.Auth;

/// <summary>
/// Authentication behaviour switches, bound from the <c>Auth</c> configuration section.
/// </summary>
public sealed class AuthOptions
{
    /// <summary>
    /// When <c>true</c> (the default), a new account must verify its email address
    /// before it can sign in, and registration is rolled back if the verification
    /// email cannot be sent.
    /// <para>
    /// When <c>false</c>, sign-in does not check <see cref="NinetyNine.Model.Player.EmailVerified"/>
    /// and a failed verification email is logged but does not undo the registration.
    /// This exists for the closed beta, which has no SMTP provider configured: without
    /// it, self-registration on production can never succeed (DEF-018). Accounts are
    /// still stored with <c>EmailVerified = false</c>, so turning the switch back on
    /// later asks those players to verify rather than silently trusting them.
    /// </para>
    /// <para>
    /// Must be <c>true</c> before a public launch.
    /// </para>
    /// </summary>
    public bool RequireEmailVerification { get; set; } = true;

    /// <summary>
    /// Whether this deployment can deliver email at all. Set by the host from
    /// the email configuration (false when the provider is SMTP and no host is
    /// configured), not from the <c>Auth</c> section. Pages use it to tell the
    /// truth: without it, "we sent you a link" is shown for mail that can
    /// never arrive.
    /// </summary>
    public bool CanSendEmail { get; set; } = true;

    /// <summary>
    /// The address players reach the site at, for example
    /// <c>http://example.org</c>, with no trailing slash. Emails that are not
    /// sent in answer to a request (notifications) have no request to take
    /// the address from; with this unset they carry no link.
    /// </summary>
    public string? PublicUrl { get; set; }
}
