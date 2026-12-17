using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Web.Auth;

/// <summary>
/// Ties a sign-in cookie to the password it was issued under.
///
/// <para>
/// Each cookie carries a stamp derived from <see cref="Player.PasswordChangedAt"/>.
/// When a password is changed, reset, or replaced by an owner-issued temporary
/// one, the stamp moves, and every cookie issued before that — a session on a
/// lost phone, a stolen cookie — stops validating. Without this a password
/// change left all existing sessions signed in for up to 30 days.
/// </para>
///
/// <para>
/// The current stamp is cached per player for <see cref="CacheFor"/>, so the
/// check costs one database read a minute per active player rather than one
/// per request. The session that makes the change is re-issued and the cache
/// entry dropped, so on this server other sessions end at their next request.
/// </para>
/// </summary>
public static class PasswordStamp
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);

    /// <summary>The stamp for a player's current password. "0" until it is first changed.</summary>
    public static string For(Player player) =>
        (player.PasswordChangedAt?.Ticks ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string CacheKey(Guid playerId) => $"pwd-stamp:{playerId:N}";

    /// <summary>Forget the cached stamp so the next request re-reads it.</summary>
    public static void Forget(IMemoryCache cache, Guid playerId) => cache.Remove(CacheKey(playerId));

    /// <summary>
    /// <see cref="CookieAuthenticationEvents.OnValidatePrincipal"/> handler:
    /// rejects a cookie whose stamp no longer matches the player's, and a
    /// cookie for a player who no longer exists or has deleted their account.
    /// </summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var claim = context.Principal?.FindFirst(ClaimNames.PlayerId)?.Value;
        if (!Guid.TryParse(claim, out var playerId))
            return; // not a player cookie (e.g. the temporary registration cookie)

        // A cookie issued before stamps existed has none; that is the same as
        // "issued under the original password".
        var presented = context.Principal!.FindFirst(ClaimNames.PasswordStamp)?.Value ?? "0";

        var services = context.HttpContext.RequestServices;
        var cache = services.GetRequiredService<IMemoryCache>();

        var current = await cache.GetOrCreateAsync(CacheKey(playerId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var players = services.GetRequiredService<IPlayerRepository>();
            var player = await players.GetByIdAsync(playerId, context.HttpContext.RequestAborted);
            return player is null or { RetiredAt: not null } ? null : For(player);
        });

        if (current is not null && string.Equals(current, presented, StringComparison.Ordinal))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
