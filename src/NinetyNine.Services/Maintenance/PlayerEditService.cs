using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services.Maintenance;

/// <summary>What the owner wants changed on one account.</summary>
/// <param name="Player">Its display name now, exactly as shown.</param>
/// <param name="NewDisplayName">A new display name, or null to leave it.</param>
/// <param name="ClearFargo">Blank the Fargo rating.</param>
/// <param name="NewEmail">
/// A new email address, or null to leave it. It is stored as not verified: the
/// player proves it is theirs with the link from the sign-in page. For an
/// account whose address cannot receive mail, which the player cannot verify
/// or change once sign-in requires a verified address.
/// </param>
public sealed record PlayerEdit(string Player, string? NewDisplayName, bool ClearFargo, string? NewEmail = null);

/// <summary>Corrections to one account, made by the owner from the host.</summary>
public sealed class PlayerEditService(IPlayerRepository players, IPlayerService playerService)
{
    /// <summary>
    /// Works out the changes and, with <paramref name="apply"/>, makes them.
    /// Returns a line for each. Refuses a name that is taken or not allowed.
    /// </summary>
    public async Task<ServiceResult<IReadOnlyList<string>>> EditAsync(
        PlayerEdit edit, bool apply, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (await players.GetByDisplayNameAsync(edit.Player, ct) is not { } player)
            return ServiceResult<IReadOnlyList<string>>.Fail(
                "PlayerNotFound", $"No player is called '{edit.Player}'. Names are case-sensitive.");

        var changes = new List<string>();
        if (edit.NewDisplayName is { } name && name != player.DisplayName)
        {
            if (!await playerService.IsDisplayNameAvailableAsync(name, ct))
                return ServiceResult<IReadOnlyList<string>>.Fail(
                    "NameNotAvailable", $"'{name}' is taken or is not an allowed name.");
            changes.Add($"display name: {player.DisplayName} -> {name}");
            player.DisplayName = name;
        }

        if (edit.ClearFargo && player.FargoRating is { } fargo)
        {
            changes.Add($"Fargo: {fargo} -> blank");
            player.FargoRating = null;
        }

        if (edit.NewEmail?.Trim().ToLowerInvariant() is { } address
            && !string.Equals(address, player.EmailAddress, StringComparison.OrdinalIgnoreCase))
        {
            if (player.RetiredAt is not null)
                return ServiceResult<IReadOnlyList<string>>.Fail("AccountDeleted", "That account was deleted.");
            if (address.Length > 254 || !EmailAddresses.CanReceive(address))
                return ServiceResult<IReadOnlyList<string>>.Fail(
                    "EmailCannotReceive", "That is not an address that can receive mail.");
            if (await players.EmailExistsAsync(address, ct))
                return ServiceResult<IReadOnlyList<string>>.Fail(
                    "EmailNotAvailable", "Another account has that address.");

            // The address itself is never printed: this goes to a terminal and its history.
            changes.Add($"email: {EmailText(EmailAddresses.StateOf(player))} -> the new address, not verified");
            player.EmailAddress = address;
            player.EmailVerified = false;
            // Links sent to the old address stop working, and so does a change the player had asked for.
            player.EmailVerificationToken = null;
            player.EmailVerificationTokenExpiresAt = null;
            player.PasswordResetToken = null;
            player.PasswordResetTokenExpiresAt = null;
            player.PendingEmailAddress = null;
            player.PendingEmailToken = null;
            player.PendingEmailTokenExpiresAt = null;
        }

        if (apply && changes.Count > 0) await players.UpdateAsync(player, ct);
        return ServiceResult<IReadOnlyList<string>>.Ok(changes);
    }

    private static string EmailText(EmailState state) => state switch
    {
        EmailState.Verified => "a verified address",
        EmailState.NotVerified => "an address that is not verified",
        EmailState.VerifiedNowhere => "an address marked verified that cannot receive mail",
        _ => "an address that cannot receive mail",
    };
}
