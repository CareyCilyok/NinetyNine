using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;


namespace NinetyNine.Services.Auth;

/// <summary>
/// Email/password-based authentication service.
/// Implements registration, login, email verification, and password reset flows
/// with security controls against user enumeration, timing attacks, and brute-force.
/// </summary>
public sealed partial class AuthService : IAuthService
{
    // DisplayName constraints — must match PlayerService rules exactly.
    private const int DisplayNameMinLength = 2;
    private const int DisplayNameMaxLength = 32;

    /// <summary>
    /// The one message for every refused registration — bad format, email
    /// taken, or name taken — so the response never reveals which it was.
    /// </summary>
    public const string RegistrationRefused =
        "That email or display name can't be used. If you already have an account, sign in instead.";

    private const string ChangeLockedOut =
        "Too many wrong attempts. Changing the password is paused for 15 minutes.";

    // Lockout policy constants
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Token expiry constants
    private static readonly TimeSpan VerificationTokenExpiry = TimeSpan.FromHours(24);
    private static readonly TimeSpan PasswordResetTokenExpiry = TimeSpan.FromHours(1);

    /// <summary>How long to wait before emailing the same account another link.</summary>
    private static readonly TimeSpan ResendAfter = TimeSpan.FromMinutes(1);

    /// <summary>While this much of a link's life is left, asking again sends the same link.</summary>
    private static readonly TimeSpan ResetLinkKept = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VerificationLinkKept = TimeSpan.FromHours(21);

    // Pre-computed dummy hash used to keep timing constant when email is not found.
    // This is a valid PBKDF2 hash of the string "DUMMY_CONSTANT_PASSWORD_FOR_TIMING" —
    // computing a verify against it takes the same time as a real failed verification.
    private static readonly string _dummyHash;

    [GeneratedRegex(@"^[a-zA-Z0-9_\-]{2,32}$", RegexOptions.Compiled)]
    private static partial Regex DisplayNameRegex();

    private readonly IPlayerRepository _playerRepository;
    private readonly IEmailSender _emailSender;
    private readonly IPasswordHasher<Player> _passwordHasher;
    private readonly ILogger<AuthService> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly AuthOptions _options;

    static AuthService()
    {
        // Generate the dummy hash once at class initialization time.
        // This avoids the first-call timing anomaly.
        var hasher = new PasswordHasher<Player>();
        _dummyHash = hasher.HashPassword(new Player(), "DUMMY_CONSTANT_PASSWORD_FOR_TIMING_12345!");
    }

    /// <summary>
    /// Initializes a new <see cref="AuthService"/>.
    /// </summary>
    /// <param name="playerRepository">Player data access layer.</param>
    /// <param name="emailSender">Transactional email delivery abstraction.</param>
    /// <param name="passwordHasher">PBKDF2 password hasher from ASP.NET Core Identity.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="timeProvider">Time provider for testability. Defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="options">Authentication switches. Defaults to <see cref="AuthOptions"/>'s defaults (verification required).</param>
    public AuthService(
        IPlayerRepository playerRepository,
        IEmailSender emailSender,
        IPasswordHasher<Player> passwordHasher,
        ILogger<AuthService> logger,
        TimeProvider? timeProvider = null,
        IOptions<AuthOptions>? options = null)
    {
        _playerRepository = playerRepository;
        _emailSender = emailSender;
        _passwordHasher = passwordHasher;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _options = options?.Value ?? new AuthOptions();
    }

    /// <inheritdoc />
    public async Task<AuthResult<Player>> RegisterAsync(
        string email,
        string displayName,
        string password,
        string confirmPassword,
        string verifyUrlBase,
        CancellationToken ct = default)
    {
        var normalizedEmail = email?.Trim().ToLowerInvariant() ?? "";

        // Validate email format — return generic message to prevent enumeration.
        if (!new EmailAddressAttribute().IsValid(normalizedEmail))
        {
            _logger.LogWarning("Registration rejected: invalid email format (normalized).");
            return AuthResult<Player>.Fail(RegistrationRefused);
        }

        // Validate display name format.
        if (string.IsNullOrWhiteSpace(displayName) || !DisplayNameRegex().IsMatch(displayName))
        {
            _logger.LogWarning("Registration rejected: display name failed format validation.");
            return AuthResult<Player>.Fail(RegistrationRefused);
        }

        // Validate passwords match before hitting the complexity rules.
        if (password != confirmPassword)
            return AuthResult<Player>.Fail("Passwords do not match.");

        // Validate password complexity.
        var passwordErrors = PasswordValidator.Validate(password);
        if (passwordErrors.Count > 0)
        {
            var combined = string.Join(" ", passwordErrors);
            return AuthResult<Player>.Fail($"Password requirements: {combined}");
        }

        // Check uniqueness — return the same generic message whether email or name is taken.
        // This prevents enumeration of existing accounts.
        var emailTaken = await _playerRepository.EmailExistsAsync(normalizedEmail, ct);
        var nameTaken = await _playerRepository.DisplayNameExistsAsync(displayName, ct);
        if (emailTaken || nameTaken)
        {
            _logger.LogWarning(
                "Registration rejected: email or display name already in use (email={EmailTaken}, name={NameTaken}).",
                emailTaken, nameTaken);
            return AuthResult<Player>.Fail(RegistrationRefused);
        }

        // Hash the password. Pass a stub Player — PasswordHasher<T> PBKDF2 implementation
        // does not use the user object; the stub prevents a null-reference in any future override.
        var passwordHash = _passwordHasher.HashPassword(new Player(), password);

        // Generate a 32-byte URL-safe verification token.
        var verificationToken = TokenGenerator.Generate();
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var player = new Player
        {
            PlayerId = Guid.NewGuid(),
            EmailAddress = normalizedEmail,
            DisplayName = displayName,
            PasswordHash = passwordHash,
            EmailVerified = false,
            EmailVerificationToken = verificationToken,
            EmailVerificationTokenExpiresAt = now.Add(VerificationTokenExpiry),
            CreatedAt = now,
            FailedLoginAttempts = 0
        };

        await _playerRepository.CreateAsync(player, ct);

        _logger.LogInformation(
            "Registered new player {PlayerId}.", player.PlayerId);

        // Construct the absolute verification URL and send the email.
        var verifyUrl = $"{LinkBase(verifyUrlBase)}/verify-email?token={Uri.EscapeDataString(verificationToken)}";
        var sent = await TrySendEmailAsync(
            () => _emailSender.SendVerificationAsync(normalizedEmail, displayName, verifyUrl, ct),
            "verification", player.PlayerId);

        if (!sent && _options.RequireEmailVerification)
        {
            // The player could never verify, so could never sign in — and the
            // display name and email would stay reserved by a dead record.
            // Undo the registration so the person can simply try again (DEF-018).
            await _playerRepository.DeleteAsync(player.PlayerId, CancellationToken.None);
            _logger.LogWarning(
                "Registration of player {PlayerId} rolled back: verification email could not be sent.",
                player.PlayerId);
            return AuthResult<Player>.Fail(
                "We couldn't send your verification email, so your account wasn't created. Please try again later.");
        }

        return AuthResult<Player>.Ok(player);
    }

    /// <inheritdoc />
    public async Task<AuthResult<Player>> LoginAsync(
        string emailOrDisplayName,
        string password,
        CancellationToken ct = default)
    {
        var input = emailOrDisplayName?.Trim() ?? "";

        // Dispatch by '@'. Email branch normalizes to lowercase (matches
        // registration); display-name branch preserves case (matches the
        // case-sensitive unique-name guarantee in PlayerRepository).
        var player = input.Length > 0 ? await FindByIdentifierAsync(input, ct) : null;

        // Timing guard: even when the player is not found, execute a dummy hash verification
        // so the response time is indistinguishable from a real failed verification.
        if (player is null)
        {
            // Discard result — purely for constant-time behavior.
            _passwordHasher.VerifyHashedPassword(new Player(), _dummyHash, password);
            _logger.LogWarning("Login failed: identifier not found.");
            return AuthResult<Player>.Fail("Invalid credentials.");
        }

        // Check email verification before lockout to give actionable feedback to legitimate users.
        // Per spec §7.5 note: this is an acceptable minor enumeration leak for UX reasons.
        if (_options.RequireEmailVerification && !player.EmailVerified)
        {
            _logger.LogWarning("Login failed: email not verified for player {PlayerId}.", player.PlayerId);
            return AuthResult<Player>.Fail("Please verify your email before signing in.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Check account lockout.
        if (player.LockedOutUntil.HasValue && player.LockedOutUntil > now)
        {
            _logger.LogWarning(
                "Login failed: account locked for player {PlayerId} until {LockedOutUntil}.",
                player.PlayerId, player.LockedOutUntil);
            return AuthResult<Player>.Fail("Account locked. Please try again later.");
        }

        var verifyResult = _passwordHasher.VerifyHashedPassword(player, player.PasswordHash, password);

        if (verifyResult == PasswordVerificationResult.Failed)
        {
            player.FailedLoginAttempts++;

            if (player.FailedLoginAttempts >= MaxFailedAttempts)
            {
                player.LockedOutUntil = now.Add(LockoutDuration);
                player.FailedLoginAttempts = 0; // Reset so next 5-strike window starts fresh after unlock.
                _logger.LogWarning(
                    "Player {PlayerId} locked out until {LockedOutUntil} after {MaxFailedAttempts} failed attempts.",
                    player.PlayerId, player.LockedOutUntil, MaxFailedAttempts);
            }
            else
            {
                _logger.LogWarning(
                    "Login failed for player {PlayerId}: attempt {FailedAttempts}/{MaxFailedAttempts}.",
                    player.PlayerId, player.FailedLoginAttempts, MaxFailedAttempts);
            }

            await _playerRepository.UpdateAsync(player, ct);
            return AuthResult<Player>.Fail("Invalid credentials.");
        }

        // SuccessRehashNeeded: re-hash with the current algorithm before falling through.
        if (verifyResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            player.PasswordHash = _passwordHasher.HashPassword(player, password);
            _logger.LogInformation("Re-hashed password for player {PlayerId}.", player.PlayerId);
        }

        // Successful login: reset failure tracking and record last login time.
        player.FailedLoginAttempts = 0;
        player.LastLoginAt = now;
        player.LockedOutUntil = null;

        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogInformation("Player {PlayerId} logged in successfully.", player.PlayerId);
        return AuthResult<Player>.Ok(player);
    }

    /// <inheritdoc />
    public async Task<AuthResult> VerifyEmailAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return AuthResult.Fail("Invalid or expired verification link.");

        var player = await _playerRepository.GetByEmailVerificationTokenAsync(token, ct);
        if (player is null && await _playerRepository.GetByPendingEmailTokenAsync(token, ct) is { } changing)
            return await ConfirmEmailChangeAsync(changing, ct);

        if (player is null)
        {
            _logger.LogWarning("Email verification failed: token not found.");
            return AuthResult.Fail("Invalid or expired verification link.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (player.EmailVerificationTokenExpiresAt < now)
        {
            _logger.LogWarning(
                "Email verification failed: token expired for player {PlayerId}.", player.PlayerId);
            return AuthResult.Fail("Invalid or expired verification link.");
        }

        player.EmailVerified = true;
        player.EmailVerificationToken = null;
        player.EmailVerificationTokenExpiresAt = null;

        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogInformation("Email verified for player {PlayerId}.", player.PlayerId);
        return AuthResult.Ok();
    }

    /// <inheritdoc />
    public async Task<AuthResult> ResendVerificationAsync(
        string email,
        string verifyUrlBase,
        CancellationToken ct = default)
    {
        var normalizedEmail = email?.Trim().ToLowerInvariant() ?? "";

        // Always return Ok — no enumeration regardless of outcome.
        var player = await _playerRepository.GetByEmailAsync(normalizedEmail, ct);

        if (player is null || player.EmailVerified)
        {
            // Either not found or already verified — silently succeed.
            return AuthResult.Ok();
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (JustSent(player.EmailVerificationTokenExpiresAt, VerificationTokenExpiry, now)) return AuthResult.Ok();
        if (!StillGood(player.EmailVerificationToken, player.EmailVerificationTokenExpiresAt, VerificationLinkKept, now))
        {
            player.EmailVerificationToken = TokenGenerator.Generate();
            player.EmailVerificationTokenExpiresAt = now.Add(VerificationTokenExpiry);
            await _playerRepository.UpdateAsync(player, ct);
        }
        var newToken = player.EmailVerificationToken!;

        var verifyUrl = $"{LinkBase(verifyUrlBase)}/verify-email?token={Uri.EscapeDataString(newToken)}";
        // Failure is logged by TrySendEmailAsync; the caller still gets Ok so the
        // response never reveals whether the address has an account.
        if (await TrySendEmailAsync(
                () => _emailSender.SendVerificationAsync(normalizedEmail, player.DisplayName, verifyUrl, ct),
                "verification (resend)", player.PlayerId))
        {
            _logger.LogInformation(
                "Verification email resent for player {PlayerId}.", player.PlayerId);
        }

        return AuthResult.Ok();
    }

    /// <inheritdoc />
    public async Task<AuthResult> ForgotPasswordAsync(
        string email,
        string resetUrlBase,
        CancellationToken ct = default)
    {
        var normalizedEmail = email?.Trim().ToLowerInvariant() ?? "";

        // Always return Ok — no enumeration regardless of outcome.
        var player = await _playerRepository.GetByEmailAsync(normalizedEmail, ct);

        if (player is null)
            return AuthResult.Ok();

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (JustSent(player.PasswordResetTokenExpiresAt, PasswordResetTokenExpiry, now)) return AuthResult.Ok();

        if (!StillGood(player.PasswordResetToken, player.PasswordResetTokenExpiresAt, ResetLinkKept, now))
        {
            player.PasswordResetToken = TokenGenerator.Generate();
            player.PasswordResetTokenExpiresAt = now.Add(PasswordResetTokenExpiry);
            await _playerRepository.UpdateAsync(player, ct);
        }
        var resetToken = player.PasswordResetToken!;

        var resetUrl = $"{LinkBase(resetUrlBase)}/reset-password?token={Uri.EscapeDataString(resetToken)}";
        // As with resend: a delivery failure is logged, and the caller still gets
        // Ok so the response never reveals whether the address has an account.
        if (await TrySendEmailAsync(
                () => _emailSender.SendPasswordResetAsync(normalizedEmail, player.DisplayName, resetUrl, ct),
                "password reset", player.PlayerId))
        {
            _logger.LogInformation(
                "Password reset email sent for player {PlayerId}.", player.PlayerId);
        }

        return AuthResult.Ok();
    }

    /// <summary>
    /// Finds a player by what they typed at sign-in: an email (contains '@',
    /// matched lower-cased) or a display name. A display name is matched
    /// exactly first; failing that, ignoring case when exactly one account
    /// matches — a phone keyboard capitalises the first letter, and a correct
    /// name typed that way used to fail and count toward the lockout.
    /// </summary>
    private async Task<Player?> FindByIdentifierAsync(string input, CancellationToken ct)
    {
        if (input.Contains('@'))
            return await _playerRepository.GetByEmailAsync(input.ToLowerInvariant(), ct);

        var exact = await _playerRepository.GetByDisplayNameAsync(input, ct);
        if (exact is not null) return exact;

        var loose = await _playerRepository.FindByDisplayNameIgnoreCaseAsync(input, ct);
        return loose.Count == 1 ? loose[0] : null;
    }

    /// <inheritdoc />
    public async Task<AuthResult> ChangePasswordAsync(
        Guid playerId,
        string currentPassword,
        string newPassword,
        CancellationToken ct = default)
    {
        var player = await _playerRepository.GetByIdAsync(playerId, ct);
        if (player is null)
            return AuthResult.Fail("Account not found.");

        if (await CheckCurrentPasswordAsync(player, currentPassword, "Password change", ct) is { } wrong)
            return AuthResult.Fail(wrong);

        var errors = PasswordValidator.Validate(newPassword);
        if (errors.Count > 0)
            return AuthResult.Fail(string.Join(" ", errors));

        if (newPassword == currentPassword)
            return AuthResult.Fail("The new password must be different from the current one.");

        SetPassword(player, newPassword);
        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogInformation("Player {PlayerId} changed their password.", playerId);
        await NotifyPasswordChangedAsync(player, ct);
        return AuthResult.Ok();
    }

    /// <summary>
    /// What to say when the current password is wrong or the account is locked,
    /// or null when it is right. The same lockout as sign-in: being signed in is
    /// not proof of knowing the password, and a borrowed or stolen session could
    /// otherwise guess it here without limit.
    /// </summary>
    private async Task<string?> CheckCurrentPasswordAsync(Player player, string? password, string what, CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (player.LockedOutUntil.HasValue && player.LockedOutUntil > now)
            return ChangeLockedOut;

        var verify = _passwordHasher.VerifyHashedPassword(player, player.PasswordHash, password ?? "");
        if (verify != PasswordVerificationResult.Failed) return null;

        player.FailedLoginAttempts++;
        var locked = player.FailedLoginAttempts >= MaxFailedAttempts;
        if (locked)
        {
            player.LockedOutUntil = now.Add(LockoutDuration);
            player.FailedLoginAttempts = 0;
        }
        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogWarning(
            "{What} refused for player {PlayerId}: current password wrong (locked: {Locked}).",
            what, player.PlayerId, locked);
        return locked ? ChangeLockedOut : "Your current password isn't right.";
    }

    /// <inheritdoc />
    public async Task<AuthResult> RequestEmailChangeAsync(
        Guid playerId,
        string newEmail,
        string currentPassword,
        string verifyUrlBase,
        CancellationToken ct = default)
    {
        var player = await _playerRepository.GetByIdAsync(playerId, ct);
        if (player is null || player.RetiredAt is not null)
            return AuthResult.Fail("Account not found.");

        if (!_options.CanSendEmail)
            return AuthResult.Fail("This site cannot send email, so an address cannot be changed here.");

        var address = newEmail?.Trim().ToLowerInvariant() ?? "";
        if (address.Length > 254 || !EmailAddresses.CanReceive(address))
            return AuthResult.Fail("Enter an email address that can receive mail.");

        if (await CheckCurrentPasswordAsync(player, currentPassword, "Email change", ct) is { } wrong)
            return AuthResult.Fail(wrong);

        if (string.Equals(address, player.EmailAddress, StringComparison.OrdinalIgnoreCase))
            return AuthResult.Fail("That is already your address.");

        // Somebody else's address looks the same from outside, on the page too: it
        // is stored as waiting, but with no token, so no link exists that could confirm it.
        var taken = await _playerRepository.EmailExistsAsync(address, ct);

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        player.PendingEmailAddress = address;
        player.PendingEmailToken = taken ? null : TokenGenerator.Generate();
        player.PendingEmailTokenExpiresAt = now.Add(VerificationTokenExpiry);
        await _playerRepository.UpdateAsync(player, ct);

        // The address they have now hears of it either way. Changing the password cancels the change.
        if (player.EmailVerified && EmailAddresses.CanReceive(player.EmailAddress))
        {
            await TrySendEmailAsync(
                () => _emailSender.SendNoticeAsync(
                    player.EmailAddress, player.DisplayName,
                    "A change to your NinetyNine email address was asked for",
                    "Somebody who knows your password asked to change the email address on your NinetyNine account. " +
                    "If that was you, use the link sent to the new address. If it was not, change your password now: " +
                    "that cancels the change.",
                    _options.PublicUrl is { Length: > 0 } root ? root.TrimEnd('/') + "/settings/password" : null,
                    "Change my password",
                    ct),
                "email change asked", player.PlayerId);
        }

        if (taken)
        {
            _logger.LogWarning("Email change for player {PlayerId} not started: the address is in use.", playerId);
            return AuthResult.Ok();
        }

        var url = $"{LinkBase(verifyUrlBase)}/verify-email?token={Uri.EscapeDataString(player.PendingEmailToken!)}";
        await TrySendEmailAsync(
            () => _emailSender.SendNoticeAsync(
                address, player.DisplayName,
                "Confirm your new NinetyNine email address",
                "Somebody asked to use this address for a NinetyNine account. If that was you, confirm it within a day " +
                "and it replaces the address you have now. If it was not, there is nothing to do: nothing changes.",
                url,
                "Use this address",
                ct),
            "email change", player.PlayerId);

        _logger.LogInformation("Player {PlayerId} asked to change their email address.", playerId);
        return AuthResult.Ok();
    }

    /// <summary>Finishes a change of address from the link sent to the new one.</summary>
    private async Task<AuthResult> ConfirmEmailChangeAsync(Player player, CancellationToken ct)
    {
        const string Refused = "Invalid or expired verification link.";
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var address = player.PendingEmailAddress;

        if (player.RetiredAt is not null || string.IsNullOrWhiteSpace(address)
            || player.PendingEmailTokenExpiresAt is not { } until || until < now
            || await _playerRepository.EmailExistsAsync(address, ct))
        {
            _logger.LogWarning("Email change failed for player {PlayerId}: the link is no longer good.", player.PlayerId);
            return AuthResult.Fail(Refused);
        }

        var old = player.EmailAddress;
        var tellOld = player.EmailVerified && EmailAddresses.CanReceive(old);

        player.EmailAddress = address;
        player.EmailVerified = true;
        player.PendingEmailAddress = null;
        player.PendingEmailToken = null;
        player.PendingEmailTokenExpiresAt = null;
        // Links sent to the old address stop working.
        player.EmailVerificationToken = null;
        player.EmailVerificationTokenExpiresAt = null;
        player.PasswordResetToken = null;
        player.PasswordResetTokenExpiresAt = null;
        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogInformation("Player {PlayerId} changed their email address.", player.PlayerId);

        // How the owner of the old address finds out, when it was not them.
        if (tellOld)
        {
            await TrySendEmailAsync(
                () => _emailSender.SendNoticeAsync(
                    old, player.DisplayName,
                    "Your NinetyNine email address was changed",
                    "The email address on your NinetyNine account was just changed, so email from the site no longer comes here. " +
                    "If that was you, there is nothing to do. If it was not, tell the site owner.",
                    null, null, ct),
                "email changed", player.PlayerId);
        }

        return AuthResult.Ok();
    }

    /// <inheritdoc />
    public async Task<AuthResult<string>> IssueTemporaryPasswordAsync(
        string emailOrDisplayName,
        CancellationToken ct = default)
    {
        var input = emailOrDisplayName?.Trim() ?? "";
        var player = input.Length > 0 ? await FindByIdentifierAsync(input, ct) : null;
        if (player is null)
            return AuthResult<string>.Fail($"No single account matches '{input}'.");

        var temporary = TemporaryPassword.Generate();
        SetPassword(player, temporary);
        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogWarning("A temporary password was issued for player {PlayerId}.", player.PlayerId);
        return AuthResult<string>.Ok(temporary);
    }

    /// <summary>Hashes and stores a new password and clears everything a stale one could leave behind.</summary>
    private void SetPassword(Player player, string password)
    {
        player.PasswordHash = _passwordHasher.HashPassword(player, password);
        player.PasswordChangedAt = _timeProvider.GetUtcNow().UtcDateTime;
        player.PasswordResetToken = null;
        player.PasswordResetTokenExpiresAt = null;
        // A change of address asked for with the old password does not outlive it.
        player.PendingEmailAddress = null;
        player.PendingEmailToken = null;
        player.PendingEmailTokenExpiresAt = null;
        player.FailedLoginAttempts = 0;
        player.LockedOutUntil = null;
    }

    /// <summary>
    /// Sends one transactional email, converting a delivery failure into a
    /// <c>false</c> result instead of an exception. Every caller has already
    /// written to the database by the time it sends, so an exception escaping
    /// here used to surface as an unhandled 500 after the write had committed
    /// (DEF-018). Cancellation still propagates.
    /// </summary>
    /// <summary>
    /// Tells the player, at their verified address, that their password was
    /// changed. It is how someone finds out when they were not the one who
    /// changed it. Never fails the change.
    /// </summary>
    private async Task NotifyPasswordChangedAsync(Player player, CancellationToken ct)
    {
        if (!player.EmailVerified || string.IsNullOrWhiteSpace(player.EmailAddress)) return;

        await TrySendEmailAsync(
            () => _emailSender.SendNoticeAsync(
                player.EmailAddress, player.DisplayName,
                "Your NinetyNine password was changed",
                "The password for your NinetyNine account was just changed. If that was you, there is nothing to do. " +
                "If it was not, reset your password now and tell the site owner.",
                _options.PublicUrl is { Length: > 0 } root ? root.TrimEnd('/') + "/forgot-password" : null,
                "Reset my password",
                ct),
            "password changed", player.PlayerId);
    }

    /// <summary>
    /// Where a link in an email points. The address the request came in on is
    /// the sender's to choose, so a site that knows its own address uses that:
    /// otherwise a forged one could put a real reset link on somebody else's site.
    /// </summary>
    private string LinkBase(string fromRequest) =>
        (_options.PublicUrl is { Length: > 0 } own ? own : fromRequest).TrimEnd('/');

    /// <summary>
    /// The last link went out less than <see cref="ResendAfter"/> ago. Sending
    /// another would only cancel the one on its way. The caller is told the
    /// same as ever.
    /// </summary>
    private static bool JustSent(DateTime? expiresAt, TimeSpan lasts, DateTime now) =>
        expiresAt is { } at && at - lasts > now - ResendAfter;

    /// <summary>
    /// Whether to send the link there is and not make another. A new one would
    /// cancel it, and then anybody could keep a player's link from ever working
    /// by asking again and again. It still runs out when it always would have.
    /// </summary>
    private static bool StillGood(string? token, DateTime? expiresAt, TimeSpan keep, DateTime now) =>
        token is { Length: > 0 } && expiresAt is { } at && at - now > keep;

    private async Task<bool> TrySendEmailAsync(Func<Task> send, string purpose, Guid playerId)
    {
        // A deployment with no mail provider: don't attempt a send that can
        // only fail and log an error for every registration.
        if (!_options.CanSendEmail)
        {
            _logger.LogInformation(
                "Skipped {Purpose} email for player {PlayerId}: this deployment cannot send email.",
                purpose, playerId);
            return false;
        }

        try
        {
            await send();
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex,
                "Could not send {Purpose} email for player {PlayerId}.", purpose, playerId);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<AuthResult> ResetPasswordAsync(
        string token,
        string newPassword,
        string confirmPassword,
        CancellationToken ct = default)
    {
        // Validate password rules before any DB lookup to fail fast on bad input.
        if (newPassword != confirmPassword)
            return AuthResult.Fail("Passwords do not match.");

        var passwordErrors = PasswordValidator.Validate(newPassword);
        if (passwordErrors.Count > 0)
        {
            var combined = string.Join(" ", passwordErrors);
            return AuthResult.Fail($"Password requirements: {combined}");
        }

        if (string.IsNullOrWhiteSpace(token))
            return AuthResult.Fail("Invalid or expired reset link.");

        var player = await _playerRepository.GetByPasswordResetTokenAsync(token, ct);
        if (player is null)
        {
            _logger.LogWarning("Password reset failed: token not found.");
            return AuthResult.Fail("Invalid or expired reset link.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (player.PasswordResetTokenExpiresAt < now)
        {
            _logger.LogWarning(
                "Password reset failed: token expired for player {PlayerId}.", player.PlayerId);
            return AuthResult.Fail("Invalid or expired reset link.");
        }

        SetPassword(player, newPassword);

        await _playerRepository.UpdateAsync(player, ct);

        _logger.LogInformation("Password reset completed for player {PlayerId}.", player.PlayerId);
        await NotifyPasswordChangedAsync(player, ct);
        return AuthResult.Ok();
    }
}
