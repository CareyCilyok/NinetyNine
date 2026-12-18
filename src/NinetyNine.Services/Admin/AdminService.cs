using Microsoft.Extensions.Options;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services.Admin;

/// <summary>Configuration for administrators (section <c>Admin</c>).</summary>
public sealed class AdminOptions
{
    /// <summary>
    /// The players who administer the site. Player ids, not display names,
    /// because a display name can be released and registered by someone else.
    /// Settable only through configuration: no page or endpoint grants it.
    /// </summary>
    public List<Guid> PlayerIds { get; set; } = [];

    /// <summary>
    /// The same list as one comma-separated string, for an environment
    /// variable (<c>Admin__Admins</c>). Anything that is not a player id is ignored.
    /// </summary>
    public string? Admins { get; set; }

    /// <summary>Development only: display names resolved to ids at startup.</summary>
    public List<string> DevAdminDisplayNames { get; set; } = [];

    /// <summary>Adds the ids in <see cref="Admins"/> to <see cref="PlayerIds"/>.</summary>
    public void Merge()
    {
        foreach (var part in (Admins ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(part, out var id) && id != Guid.Empty && !PlayerIds.Contains(id))
                PlayerIds.Add(id);
        }
    }
}

/// <summary>An account as an administrator sees it. It has no address, password or token in it.</summary>
public sealed record AdminAccount(
    Guid PlayerId,
    string DisplayName,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    EmailState Email,
    bool IsAdmin);

/// <summary>
/// What an administrator can see and do. Every method takes the caller and
/// decides for itself: anybody else gets <c>AdminNotFound</c>, the same as a
/// page that does not exist.
/// </summary>
public interface IAdminService
{
    bool IsAdmin(Guid playerId);

    /// <summary>Every account, newest first.</summary>
    Task<ServiceResult<IReadOnlyList<AdminAccount>>> ListAccountsAsync(Guid callerId, CancellationToken ct = default);

    /// <summary>
    /// Sends a player the link that verifies their address. Fails with
    /// <c>PlayerNotFound</c>, <c>AlreadyVerified</c> or <c>CannotReceive</c>.
    /// </summary>
    Task<ServiceResult> SendVerificationLinkAsync(
        Guid callerId, Guid playerId, string verifyUrlBase, CancellationToken ct = default);
}

public sealed class AdminService(
    IOptions<AdminOptions> options,
    IPlayerRepository players,
    IAuthService auth) : IAdminService
{
    private static ServiceResult<T> NotFound<T>() => ServiceResult<T>.Fail("AdminNotFound", "Not found.");

    public bool IsAdmin(Guid playerId) => playerId != Guid.Empty && options.Value.PlayerIds.Contains(playerId);

    public async Task<ServiceResult<IReadOnlyList<AdminAccount>>> ListAccountsAsync(
        Guid callerId, CancellationToken ct = default)
    {
        if (!IsAdmin(callerId)) return NotFound<IReadOnlyList<AdminAccount>>();

        var all = await players.ListAllAsync(ct);
        return ServiceResult<IReadOnlyList<AdminAccount>>.Ok(
        [
            .. all.OrderByDescending(p => p.CreatedAt).Select(p => new AdminAccount(
                p.PlayerId, p.DisplayName, p.CreatedAt, p.LastLoginAt, EmailAddresses.StateOf(p), IsAdmin(p.PlayerId))),
        ]);
    }

    public async Task<ServiceResult> SendVerificationLinkAsync(
        Guid callerId, Guid playerId, string verifyUrlBase, CancellationToken ct = default)
    {
        if (!IsAdmin(callerId)) return ServiceResult.Fail("AdminNotFound", "Not found.");

        var player = await players.GetByIdAsync(playerId, ct);
        if (player is null) return ServiceResult.Fail("PlayerNotFound", "No such player.");

        switch (EmailAddresses.StateOf(player))
        {
            case EmailState.Verified:
            case EmailState.VerifiedNowhere:
                return ServiceResult.Fail("AlreadyVerified", "That address is already marked verified.");
            case EmailState.Unreachable:
            case EmailState.Deleted:
                return ServiceResult.Fail("CannotReceive", "That account has no address a link can reach.");
        }

        // The same path as the Resend page, with its limits: at most one a minute.
        await auth.ResendVerificationAsync(player.EmailAddress, verifyUrlBase, ct);
        return ServiceResult.Ok();
    }
}
