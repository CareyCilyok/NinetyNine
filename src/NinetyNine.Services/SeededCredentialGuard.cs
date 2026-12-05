using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services;

/// <summary>
/// Closes the published development password on any database that is not a dev
/// database. Runs at startup in every seed mode except
/// <see cref="SeedMode.Development"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every seeded account — the seven beta testers and the mock roster — was
/// created with <see cref="DataSeeder.DevPassword"/>, which is in this public
/// repository. On production that made all of them sign-in-able by anyone.
/// Switching the seed mode alone stops the password being re-applied but leaves
/// the existing hashes in place, so this guard replaces them.
/// </para>
/// <para>
/// Only seeded accounts are touched: those whose email is in
/// <see cref="SeededEmailDomain"/>, which registration can't produce because the
/// domain can't receive a verification email. For each one:
/// </para>
/// <list type="bullet">
///   <item>A beta tester listed in the configured passwords gets that password,
///   which is <b>authoritative</b> — re-applied whenever the stored hash doesn't
///   match it. That makes adding a tester or rotating a password a secret edit plus
///   a redeploy. It is safe only while production has no self-service password
///   change (reset is email-only, and seeded addresses can't receive email); once
///   it does, stop listing testers who have set their own.</item>
///   <item>Any other seeded account still on the dev password is locked: its hash
///   is replaced with the hash of a random secret that is never stored or logged.
///   Sign-in fails normally (a real PBKDF2 hash, so no exception), and the account's
///   data — games, matches, profile — is untouched.</item>
///   <item>Everything else is left alone.</item>
/// </list>
/// </remarks>
public sealed class SeededCredentialGuard(
    IPlayerRepository playerRepository,
    IPasswordHasher<Player> passwordHasher,
    ILogger<SeededCredentialGuard> logger)
{
    /// <summary>Email domain of every seeded account; see <c>DataSeeder.CreateTestPlayer</c>.</summary>
    public const string SeededEmailDomain = "@example.local";

    /// <summary>What a <see cref="SecureAsync"/> run changed.</summary>
    /// <param name="PasswordsSet">Beta testers given their configured password.</param>
    /// <param name="Locked">Seeded accounts moved off the dev password with no replacement.</param>
    /// <param name="UnknownTesters">Configured names that matched no seeded beta tester.</param>
    public sealed record Outcome(int PasswordsSet, int Locked, IReadOnlyList<string> UnknownTesters);

    /// <summary>
    /// Applies configured beta-tester passwords and locks every other seeded account
    /// still on the dev password. Idempotent: a second run with the same input
    /// changes nothing.
    /// </summary>
    /// <param name="betaTesterPasswords">
    /// Display name → password, already validated by
    /// <see cref="ParseBetaTesterPasswords"/>. Names outside
    /// <see cref="IDataSeeder.TestPlayerDisplayNames"/> are ignored, so the setting
    /// can never be used to take over an arbitrary account.
    /// </param>
    public async Task<Outcome> SecureAsync(
        IReadOnlyDictionary<string, string> betaTesterPasswords, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(betaTesterPasswords);

        var testers = new HashSet<string>(IDataSeeder.TestPlayerDisplayNames, StringComparer.OrdinalIgnoreCase);
        var unknown = betaTesterPasswords.Keys.Where(k => !testers.Contains(k)).ToList();
        foreach (var name in unknown)
            logger.LogWarning("Ignoring configured password for '{DisplayName}': not a seeded beta tester.", name);

        var players = await playerRepository.ListAllAsync(ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int set = 0, locked = 0;

        foreach (var player in players)
        {
            if (player.EmailAddress is null
                || !player.EmailAddress.EndsWith(SeededEmailDomain, StringComparison.OrdinalIgnoreCase))
                continue;

            if (testers.Contains(player.DisplayName)
                && betaTesterPasswords.TryGetValue(player.DisplayName, out var configured))
            {
                seen.Add(player.DisplayName);
                if (Verifies(player, configured))
                    continue;

                player.PasswordHash = passwordHasher.HashPassword(player, configured);
                player.FailedLoginAttempts = 0;
                player.LockedOutUntil = null;
                await playerRepository.UpdateAsync(player, ct);
                set++;
                logger.LogInformation("Applied configured password for beta tester {DisplayName}.", player.DisplayName);
                continue;
            }

            if (!Verifies(player, DataSeeder.DevPassword))
                continue;

            player.PasswordHash = passwordHasher.HashPassword(player, NewUnknowableSecret());
            await playerRepository.UpdateAsync(player, ct);
            locked++;
            logger.LogInformation(
                "Locked seeded account {DisplayName}: it was on the published dev password and has no configured replacement.",
                player.DisplayName);
        }

        foreach (var name in betaTesterPasswords.Keys.Where(k => testers.Contains(k) && !seen.Contains(k)))
            logger.LogWarning("Configured beta tester '{DisplayName}' has no seeded account here.", name);

        logger.LogInformation(
            "Seeded credential guard: {Set} beta password(s) applied, {Locked} account(s) locked.", set, locked);
        return new Outcome(set, locked, unknown);
    }

    /// <summary>
    /// Decodes the <c>Seed:BetaTesterPasswordsBase64</c> setting: base64 of a JSON
    /// object mapping display name to password, e.g. <c>{"george":"…"}</c>.
    /// </summary>
    /// <remarks>
    /// Base64 because the deploy writes the value into a Compose <c>.env</c> file,
    /// where an unquoted <c>$</c> is interpolated and <c> #</c> starts a comment —
    /// either would silently corrupt a password.
    /// <para>
    /// Fails safe, never throws: a missing or malformed setting yields an empty map,
    /// which locks every seeded account. A password that is the dev password or
    /// fails <see cref="PasswordValidator"/> is dropped, locking that tester.
    /// Passwords are never logged — only display names.
    /// </para>
    /// </remarks>
    public static IReadOnlyDictionary<string, string> ParseBetaTesterPasswords(string? base64, ILogger logger)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(base64))
        {
            logger.LogWarning(
                "Seed:BetaTesterPasswordsBase64 is not set. Every seeded account on the published dev password will be locked, beta testers included.");
            return result;
        }

        Dictionary<string, string>? parsed;
        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim()));
            parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            // The exception text can quote the input; log only its type.
            logger.LogError(
                "Seed:BetaTesterPasswordsBase64 is not base64 of a JSON object ({Error}). Treating it as empty: all seeded accounts will be locked.",
                ex.GetType().Name);
            return result;
        }

        foreach (var (name, password) in parsed ?? [])
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;

            if (password == DataSeeder.DevPassword)
            {
                logger.LogError("Configured password for '{DisplayName}' is the published dev password; ignoring it.", name);
                continue;
            }

            var problems = PasswordValidator.Validate(password ?? "");
            if (problems.Count > 0)
            {
                logger.LogError(
                    "Configured password for '{DisplayName}' fails the password policy ({Problems}); ignoring it.",
                    name, string.Join(" ", problems));
                continue;
            }

            result[name] = password!;
        }

        return result;
    }

    private bool Verifies(Player player, string password) =>
        !string.IsNullOrEmpty(player.PasswordHash)
        && passwordHasher.VerifyHashedPassword(player, player.PasswordHash, password)
            != PasswordVerificationResult.Failed;

    /// <summary>256 random bits, hashed then dropped — no one can ever know it.</summary>
    private static string NewUnknowableSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
}
